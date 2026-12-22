using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Unity.IL2CPP.Utils;
using HarmonyLib;
using InnerNet;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MalumMenu;

public static class VotekickHandler
{
	[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
	public static class VotekickReset_OnJoin
	{
		public static void Postfix(string gameIdString)
		{
			bool isSameLobby = !string.IsNullOrEmpty(gameIdString) && gameIdString == LastGameCode;
			if (!string.IsNullOrEmpty(gameIdString))
			{
				LastGameCode = gameIdString;
			}

			// Fresh connection: reset votes cast in this session so you can vote once per target again
			VotedThisSession.Clear();

			// Names remembered from the previous lobby don't belong here.
			if (!isSameLobby) KnownNames.Clear();

			// When rejoining a brand new lobby, reset cumulative vote tracking
			if (!isSameLobby && !_isRejoining && !IsVotekickRejoinLoopRunning && !ForceHost.ForceHostRunning)
			{
				VotekickRejoinStatus = "";
				UniqueVoters.Clear();
				VotesSentByUs.Clear();
			}

			if (_isRejoining && !IsVotekickRejoinLoopRunning)
			{
				RejoinCount++;
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#88ff88>Rejoined lobby</color>"); } catch { }
			}
			_isRejoining = false;
		}
	}

	[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.ExitGame))]
	public static class VotekickReset_OnExitGame
	{
		public static void Postfix()
		{
			KnownNames.Clear(); // leaving the lobby: forget its players' names
			if (!IsVotekickRejoinLoopRunning && !_isRejoining && !ForceHost.ForceHostRunning)
			{
				VotekickRejoinStatus = "";
				UniqueVoters.Clear();
				VotesSentByUs.Clear();
				VotedThisSession.Clear();
				LastGameCode = "";
				SelectedTargetId = -1;
			}
		}
	}

	[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnDisconnected))]
	public static class AutoRejoin_OnDisconnect
	{
		public static void Postfix()
		{
			VotedThisSession.Clear();
			KnownNames.Clear(); // disconnected from the lobby: forget its players' names

			// Do not interfere if the automated Votekick & Rejoin loop or Force Host is running
			if (IsVotekickRejoinLoopRunning || ForceHost.ForceHostRunning)
			{
				return;
			}

			if (!_isRejoining)
			{
				VotekickRejoinStatus = "";
				SelectedTargetId = -1;
			}
			if (!AutoRejoinEnabled || _isRejoining || AmongUsClient.Instance == null)
			{
				return;
			}
			int gameId = AmongUsClient.Instance.GameId;
			string text = (gameId != 0) ? GameCode.IntToGameName(gameId) : LastGameCode;
			if (!string.IsNullOrEmpty(text))
			{
				LastGameCode = text;
				_isRejoining = true;
				if (MalumMenu.menuUI != null)
				{
					MalumMenu.menuUI.StartCoroutine(RejoinCoroutine(text));
				}
			}
		}
	}

	[HarmonyPatch(typeof(VoteBanSystem), nameof(VoteBanSystem.AddVote))]
	public static class VotekickInfo_Patch
	{
		[HarmonyPostfix]
		public static void Postfix(int srcClient, int clientId)
		{
			if (_isProcessingVote || AmongUsClient.Instance == null)
			{
				return;
			}
			_isProcessingVote = true;
			try
			{
				if (!UniqueVoters.ContainsKey(clientId))
				{
					UniqueVoters[clientId] = new HashSet<int>();
				}
				UniqueVoters[clientId].Add(srcClient);

				if (srcClient == AmongUsClient.Instance.ClientId)
				{
					VotedThisSession.Add(clientId);
					return;
				}

				ShowInfo(ResolveClientName(srcClient), ResolveClientName(clientId));
			}
			catch { }
			finally
			{
				_isProcessingVote = false;
			}
		}
	}

	// Loop State
	public static bool IsVotekickRejoinLoopRunning = false;
	public static int VotekickRejoinCycle = 0;
	public static string VotekickRejoinStatus = "";
	private static Coroutine _votekickRejoinCoroutine = null;

	// Preferences & Settings
	public static bool IgnoreOwnVotekicks = false;
	public static bool NotifyVotekickInfo = true;
	public static bool AutoRejoinEnabled = false;
	public static int SelectedTargetId = -1;
	public static int RejoinCount = 0;
	public static string LastGameCode = "";

	public static readonly Dictionary<int, HashSet<int>> UniqueVoters = new();
	public static readonly Dictionary<int, int> VotesSentByUs = new();
	public static readonly HashSet<int> VotedThisSession = new();

	private static bool _isRejoining = false;
	private static bool _isProcessingVote = false;

	// ==================== RPC pacing ====================
	// Voting every player in one frame fires a burst of CmdAddVote RPCs, which the server treats as spam and kicks
	// us ("disconnected"). So we space the sends out, and only when there's more than one other player in the room
	// (a single vote can't burst). The wait sums real delta time, so a lag spike can never flush several on one frame.

	// Minimum seconds between vote RPCs when pacing is active.
	public static float VoteSendInterval = 0.25f;

	// Everyone in the lobby except the local player.
	public static int OtherPlayerCount()
	{
		int count = 0;
		try
		{
			var all = PlayerControl.AllPlayerControls;
			if (all != null)
			{
				foreach (PlayerControl pc in all)
				{
					if (pc != null && !pc.AmOwner) count++;
				}
			}
		}
		catch { }
		return count;
	}

	// Waits at least `seconds` of real elapsed time by summing Time.deltaTime. Unlike WaitForSeconds, after a hitch
	// (one large deltaTime) it satisfies a single interval, not several, so it never sends twice on the same frame.
	// seconds <= 0 returns immediately.
	public static IEnumerator WaitRealSeconds(float seconds)
	{
		if (seconds <= 0f) yield break;
		float elapsed = 0f;
		while (elapsed < seconds)
		{
			elapsed += Time.deltaTime;
			yield return null;
		}
	}

	// ==================== Lobby-request throttle ====================
	// The matchmaker rate-limits how often we may request to join a lobby ("Too many lobby requests. Please wait a
	// few minutes"). Every rejoin path waits for a slot first, so join requests stay at least this far apart.

	// Minimum real seconds between lobby join requests.
	public static float LobbyRequestCooldown = 5f;
	private static float _lastLobbyRequestTime = -999f;

	// Count "now" as a lobby request (e.g. the join that put us in the current lobby) so the next rejoin waits.
	public static void MarkLobbyRequestNow()
	{
		_lastLobbyRequestTime = Time.realtimeSinceStartup;
	}

	// Waits, checking the real clock each frame so lag can't shorten it, until LobbyRequestCooldown has passed since
	// the last request, then stamps "now". yield return this right before every CoJoinOnlineGameFromCode.
	public static IEnumerator WaitForLobbyRequestSlot()
	{
		while (Time.realtimeSinceStartup - _lastLobbyRequestTime < LobbyRequestCooldown)
		{
			yield return null;
		}
		_lastLobbyRequestTime = Time.realtimeSinceStartup;
	}

	public static bool HasVotedThisSession(int clientId)
	{
		if (VotedThisSession.Contains(clientId))
		{
			return true;
		}
		if (VoteBanSystem.Instance != null)
		{
			try
			{
				return VoteBanSystem.Instance.HasMyVote(clientId);
			}
			catch { }
		}
		return false;
	}

	public static int GetVoteCount(int clientId)
	{
		int count = 0;
		if (UniqueVoters.TryGetValue(clientId, out var voters) && voters != null)
		{
			count = Math.Max(count, voters.Count);
		}
		if (VotesSentByUs.TryGetValue(clientId, out int sent))
		{
			count = Math.Max(count, sent);
		}
		return count;
	}

	// Authoritative count of votes currently against a client, read straight from the game's VoteBanSystem
	// (counts non-zero voter entries in the Il2CppStructArray<int>, NOT its fixed length of 3).
	public static int GetAuthoritativeVoteCount(int clientId)
	{
		try
		{
			var system = VoteBanSystem.Instance;
			if (system == null) return 0;
			if (!system.Votes.TryGetValue(clientId, out var votes) || votes == null) return 0;

			int count = 0;
			foreach (int voter in votes)
			{
				if (voter != 0) count++;
			}
			return count;
		}
		catch { }
		return 0;
	}

	// How many votes are currently on the local player (how close you are to being kicked).
	public static int GetVotesAgainstMe()
	{
		try
		{
			if (PlayerControl.LocalPlayer == null) return 0;
			return GetAuthoritativeVoteCount(PlayerControl.LocalPlayer.OwnerId);
		}
		catch { }
		return 0;
	}

	public static void RecordVoteSent(int clientId, int count)
	{
		VotedThisSession.Add(clientId);

		if (!VotesSentByUs.ContainsKey(clientId))
		{
			VotesSentByUs[clientId] = 0;
		}
		VotesSentByUs[clientId] = Math.Min(3, VotesSentByUs[clientId] + count);

		if (AmongUsClient.Instance != null)
		{
			if (!UniqueVoters.ContainsKey(clientId))
			{
				UniqueVoters[clientId] = new HashSet<int>();
			}
			UniqueVoters[clientId].Add(AmongUsClient.Instance.ClientId);
		}
	}

	public static void StartVotekickRejoinLoop()
	{
		if (IsVotekickRejoinLoopRunning)
		{
			StopVotekickRejoinLoop();
			return;
		}

		if (ForceHost.ForceHostRunning)
		{
			ForceHost.StopForceHost();
		}

		if (MalumMenu.menuUI != null)
		{
			_votekickRejoinCoroutine = MalumMenu.menuUI.StartCoroutine(VotekickAndRejoinLoop());
		}
	}

	public static void StopVotekickRejoinLoop()
	{
		IsVotekickRejoinLoopRunning = false;
		VotekickRejoinCycle = 0;
		VotekickRejoinStatus = "Stopped by user.";
		_isRejoining = false;

		if (_votekickRejoinCoroutine != null && MalumMenu.menuUI != null)
		{
			try { MalumMenu.menuUI.StopCoroutine(_votekickRejoinCoroutine); } catch { }
			_votekickRejoinCoroutine = null;
		}

		try { HudManager.Instance?.Notifier?.AddDisconnectMessage("Votekick & Rejoin stopped."); } catch { }
	}

	public static IEnumerator VotekickAndRejoinLoop()
	{
		if (AmongUsClient.Instance == null || VoteBanSystem.Instance == null)
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ff4444>Must be in a lobby!</color>"); } catch { }
			yield break;
		}

		int gameId = AmongUsClient.Instance.GameId;
		string code = (gameId != 0) ? GameCode.IntToGameName(gameId) : LastGameCode;
		if (string.IsNullOrEmpty(code))
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ff4444>No lobby code found!</color>"); } catch { }
			yield break;
		}
		LastGameCode = code;

		int codeInt = 0;
		try { codeInt = GameCode.GameNameToIntV2(code); } catch { codeInt = 0; }
		if (codeInt == 0)
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ff4444>Invalid lobby code!</color>"); } catch { }
			yield break;
		}

		IsVotekickRejoinLoopRunning = true;
		MarkLobbyRequestNow(); // the join that got us here counts, so the first rejoin still waits out the cooldown

		// ==========================================
		// PASS 1: Votekick all players (1st vote)
		// ==========================================
		VotekickRejoinCycle = 1;
		VotekickRejoinStatus = "Pass 1/2: Votekicking all players...";
		try { HudManager.Instance?.Notifier?.AddDisconnectMessage("Pass 1/2: Votekicking all players..."); } catch { }

		yield return VotekickAllSpaced(1);
		yield return new WaitForSeconds(0.4f);

		// Rejoin 1
		VotekickRejoinStatus = "Pass 1/2: Rejoining lobby...";
		_isRejoining = true;
		AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
		yield return new WaitForSeconds(0.6f);

		VotekickRejoinStatus = "Pass 1/2: Waiting out lobby cooldown...";
		yield return WaitForLobbyRequestSlot();
		var joinRoutine1 = AmongUsClient.Instance.CoJoinOnlineGameFromCode(codeInt);
		if (joinRoutine1 != null)
		{
			AmongUsClient.Instance.StartCoroutine(joinRoutine1);
		}

		float timer = 0f;
		while (_isRejoining && timer < 15f)
		{
			yield return null;
			timer += Time.deltaTime;
		}
		_isRejoining = false;

		// Wait for lobby to settle
		yield return new WaitForSeconds(0.8f);

		if (!IsVotekickRejoinLoopRunning)
		{
			VotekickRejoinStatus = "Cancelled.";
			yield break;
		}

		// ==========================================
		// PASS 2: Votekick all players (2nd vote)
		// ==========================================
		VotekickRejoinCycle = 2;
		VotekickRejoinStatus = "Pass 2/2: Votekicking all players...";
		try { HudManager.Instance?.Notifier?.AddDisconnectMessage("Pass 2/2: Votekicking all players..."); } catch { }

		yield return VotekickAllSpaced(1);
		yield return new WaitForSeconds(0.4f);

		// Rejoin 2
		VotekickRejoinStatus = "Pass 2/2: Final rejoin...";
		_isRejoining = true;
		AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
		yield return new WaitForSeconds(0.6f);

		VotekickRejoinStatus = "Pass 2/2: Waiting out lobby cooldown...";
		yield return WaitForLobbyRequestSlot();
		var joinRoutine2 = AmongUsClient.Instance.CoJoinOnlineGameFromCode(codeInt);
		if (joinRoutine2 != null)
		{
			AmongUsClient.Instance.StartCoroutine(joinRoutine2);
		}

		timer = 0f;
		while (_isRejoining && timer < 15f)
		{
			yield return null;
			timer += Time.deltaTime;
		}
		_isRejoining = false;

		yield return new WaitForSeconds(0.8f);

		// ==========================================
		// COMPLETE: Everyone at 2 votes!
		// ==========================================
		IsVotekickRejoinLoopRunning = false;
		VotekickRejoinCycle = 0;
		VotekickRejoinStatus = "Ready! Everyone is at 2 votes. Click Votekick to kick anyone!";
		try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#00ff88>Ready! All players at 2 votes. Click Votekick on any player to kick them!</color>"); } catch { }
		_votekickRejoinCoroutine = null;
	}

	// Votekicks every other player, spacing the CmdAddVote RPCs out (see RPC pacing above) so a full lobby doesn't
	// fire a burst and get us kicked. Paces only when more than one other player is present; reports the number of
	// players voted via onComplete.
	public static IEnumerator VotekickAllSpaced(int votesPerPlayer = 1, Action<int> onComplete = null)
	{
		if (VoteBanSystem.Instance == null || PlayerControl.AllPlayerControls == null)
		{
			onComplete?.Invoke(0);
			yield break;
		}

		// Snapshot the targets first: the player list (and "voted this session") can change while we pace the sends.
		var targets = new List<int>();
		try
		{
			foreach (PlayerControl current in PlayerControl.AllPlayerControls)
			{
				if (current == null || current.AmOwner || current.Data == null) continue;
				int clientId = current.Data.ClientId;
				if (HasVotedThisSession(clientId)) continue;
				if (!targets.Contains(clientId)) targets.Add(clientId);
			}
		}
		catch { }

		// One vote can't burst; several across a populated room can. Only pace when it matters.
		float interval = OtherPlayerCount() > 1 ? VoteSendInterval : 0f;

		int votedCount = 0;
		bool first = true;
		foreach (int clientId in targets)
		{
			for (int i = 0; i < votesPerPlayer; i++)
			{
				if (!first) yield return WaitRealSeconds(interval);
				first = false;

				if (VoteBanSystem.Instance == null)
				{
					onComplete?.Invoke(votedCount);
					yield break;
				}
				try { VoteBanSystem.Instance.CmdAddVote(clientId); } catch { }
			}
			RecordVoteSent(clientId, votesPerPlayer);
			votedCount++;
		}

		onComplete?.Invoke(votedCount);
	}

	public static void VotekickAllNow()
	{
		if (VoteBanSystem.Instance == null)
		{
			return;
		}

		MonoBehaviour runner = MalumMenu.menuUI != null ? (MonoBehaviour)MalumMenu.menuUI : AmongUsClient.Instance;
		if (runner == null)
		{
			return;
		}

		runner.StartCoroutine(VotekickAllSpaced(1, count =>
		{
			if (count > 0)
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage($"Votekicked {count} player(s) (1 vote)."); } catch { }
			}
			else
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ffaa00>Already voted all players this session! Rejoin to vote again.</color>"); } catch { }
			}
		}));
	}

	public static void VotekickPlayer(PlayerControl player)
	{
		if (player == null || player.Data == null || VoteBanSystem.Instance == null)
		{
			return;
		}
		try
		{
			int clientId = player.Data.ClientId;
			if (HasVotedThisSession(clientId))
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ffaa00>Already voted this session! Rejoin to vote again.</color>"); } catch { }
				return;
			}

			string src = PlayerControl.LocalPlayer?.Data?.DefaultOutfit?.PlayerName ?? "Me";
			string tgt = player.Data.DefaultOutfit?.PlayerName ?? $"Client {clientId}";

			VoteBanSystem.Instance.CmdAddVote(clientId);
			RecordVoteSent(clientId, 1);

			int currentVotes = GetVoteCount(clientId);
			if (currentVotes < 3)
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage($"Voted to kick {tgt} ({currentVotes}/3)"); } catch { }
			}
		}
		catch { }
	}

	public static void VotekickTarget()
	{
		if (SelectedTargetId == -1 || VoteBanSystem.Instance == null)
		{
			return;
		}
		try
		{
			if (HasVotedThisSession(SelectedTargetId))
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ffaa00>Already voted this session! Rejoin to vote again.</color>"); } catch { }
				return;
			}

			string src = PlayerControl.LocalPlayer?.Data?.DefaultOutfit?.PlayerName ?? "Me";
			ClientData client = AmongUsClient.Instance?.GetClient(SelectedTargetId);
			string text = (client != null && !string.IsNullOrEmpty(client.PlayerName)) ? client.PlayerName : $"Client {SelectedTargetId}";

			VoteBanSystem.Instance.CmdAddVote(SelectedTargetId);
			RecordVoteSent(SelectedTargetId, 1);

			int currentVotes = GetVoteCount(SelectedTargetId);
			if (currentVotes < 3)
			{
				try { HudManager.Instance?.Notifier?.AddDisconnectMessage($"Voted to kick {text} ({currentVotes}/3)"); } catch { }
			}
		}
		catch { }
	}

	public static void RejoinGame()
	{
		if (_isRejoining || AmongUsClient.Instance == null || MalumMenu.menuUI == null)
		{
			return;
		}
		int gameId = AmongUsClient.Instance.GameId;
		string text = LastGameCode;
		if (gameId != 0)
		{
			try
			{
				text = GameCode.IntToGameName(gameId);
			}
			catch { }
		}
		if (string.IsNullOrEmpty(text))
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ff4444>No game code available</color>"); } catch { }
		}
		else
		{
			LastGameCode = text;
			_isRejoining = true;
			MalumMenu.menuUI.StartCoroutine(RejoinCoroutine(text));
		}
	}

	private static IEnumerator RejoinCoroutine(string code)
	{
		if (AmongUsClient.Instance == null || string.IsNullOrEmpty(code))
		{
			_isRejoining = false;
			yield break;
		}

		try { HudManager.Instance?.Notifier?.AddDisconnectMessage($"Rejoining {code}..."); } catch { }

		if (IsInGameOrLobby())
		{
			AmongUsClient.Instance.ExitGame(DisconnectReasons.ExitGame);
			yield return new WaitForSeconds(0.6f);
		}
		else
		{
			yield return null;
		}

		int gameId = 0;
		try { gameId = GameCode.GameNameToIntV2(code); } catch { gameId = 0; }
		if (gameId == 0)
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage("<color=#ff4444>Invalid code - cannot rejoin</color>"); } catch { }
			_isRejoining = false;
			yield break;
		}

		yield return WaitForLobbyRequestSlot();
		var joinRoutine = AmongUsClient.Instance.CoJoinOnlineGameFromCode(gameId);
		if (joinRoutine != null)
		{
			AmongUsClient.Instance.StartCoroutine(joinRoutine);
		}

		float timer = 0f;
		while (_isRejoining && timer < 15f)
		{
			yield return null;
			timer += Time.deltaTime;
		}

		_isRejoining = false;
	}

	public static void ResetTracking()
	{
		UniqueVoters.Clear();
		VotesSentByUs.Clear();
		VotedThisSession.Clear();
		SelectedTargetId = -1;
		VotekickRejoinStatus = "";
		try { HudManager.Instance?.Notifier?.AddDisconnectMessage("Vote tracking reset."); } catch { }
	}

	// Names of clients seen in the CURRENT lobby, kept after they leave it. Vote-kicks often arrive for a player who
	// was already kicked or left, when their player data is gone - without this they showed as "Client <id>".
	// Flushed when we leave or disconnect, and when we join a different lobby.
	private static readonly Dictionary<int, string> KnownNames = new Dictionary<int, string>();

	private static void RememberName(int clientId, string name)
	{
		if (string.IsNullOrEmpty(name)) return;
		if (KnownNames.Count > 1000) KnownNames.Clear(); // bounded; client ids aren't reused within a session
		KnownNames[clientId] = name;
	}

	// Save a leaving client's name before the game drops their data.
	[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
	public static class RememberLeavingName_Patch
	{
		[HarmonyPrefix]
		public static void Prefix(ClientData data)
		{
			try
			{
				if (data == null) return;
				string n = null;
				var info = data.Character != null ? data.Character.Data : null;
				if (info != null)
					n = (info.DefaultOutfit != null && !string.IsNullOrEmpty(info.DefaultOutfit.PlayerName)) ? info.DefaultOutfit.PlayerName : info.PlayerName;
				if (string.IsNullOrEmpty(n)) n = data.PlayerName;
				RememberName(data.Id, n);
			}
			catch { }
		}
	}

	// Resolves a client id to a display name. The player object (NetworkedPlayerInfo) is the reliable source -
	// a client's ClientData.PlayerName can be empty/stale. Then ClientData, then names remembered from players
	// who already left, then "Client <id> (left)" / "Client <id>".
	internal static string ResolveClientName(int clientId)
	{
		try
		{
			var data = Utils.GetPlayerDataFromClientId(clientId);
			if (data != null)
			{
				string n = (data.DefaultOutfit != null && !string.IsNullOrEmpty(data.DefaultOutfit.PlayerName))
					? data.DefaultOutfit.PlayerName : data.PlayerName;
				if (!string.IsNullOrEmpty(n)) { RememberName(clientId, n); return n; }
			}
		}
		catch { }
		ClientData cd = null;
		try
		{
			cd = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClient(clientId) : null;
			if (cd != null && !string.IsNullOrEmpty(cd.PlayerName)) { RememberName(clientId, cd.PlayerName); return cd.PlayerName; }
		}
		catch { }
		if (KnownNames.TryGetValue(clientId, out var known)) return known;
		return cd == null ? $"Client {clientId} (left)" : $"Client {clientId}";
	}

	private static void ShowInfo(string src, string tgt)
	{
		if (NotifyVotekickInfo)
		{
			try { HudManager.Instance?.Notifier?.AddDisconnectMessage($"{src} voted to kick {tgt}"); } catch { }
		}
	}

	private static bool IsInGameOrLobby()
	{
		try
		{
			if (AmongUsClient.Instance == null)
			{
				return false;
			}
			if ((int)AmongUsClient.Instance.GameState == 0)
			{
				Scene activeScene = SceneManager.GetActiveScene();
				string name = activeScene.name;
				return name != "MainMenu" && name != "MatchMaking";
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static void Tick()
	{
		// Tick hook for any per-frame background logic if needed
	}
}
