using System;
using System.Collections.Generic;

namespace HydraMenu.modules.self
{
	// "Blocked You" (Self tab): the players who have blocked you. Innersloth's friends service already sends this list
	// to every client (FriendsListManager.BlockedByPlayers, each with a friend code and PUID); we only read it.
	// Once per launch, as soon as you're logged in, we ask the game to reload the friends data (the same request it
	// makes when you open the friends list) so the list is fresh.
	internal static class BlockedBy
	{
		public class Entry
		{
			public string FriendCode;
			public string Puid;
		}

		public enum State { NotLoaded, Unavailable, Loaded }

		private static bool refreshStarted;
		private static bool refreshDone;
		private static DateTime refreshStartedUtc;
		// If the game never calls back (a failed request), stop waiting and show whatever it has after this long
		private const double RefreshTimeoutSeconds = 15;

		/// <summary>Called every frame (MainUI.Update). Starts the one-time refresh once you're logged in.</summary>
		public static void Update()
		{
			if(refreshStarted) return;
			try
			{
				// InstanceExists first: reading .Instance of a DestroyableSingleton that doesn't exist makes a blank one
				if(!EOSManager.InstanceExists || !FriendsListManager.InstanceExists) return;
				EOSManager eos = EOSManager.Instance;
				if(!eos.HasFinishedLoginFlow() || string.IsNullOrEmpty(eos.ProductUserId)) return;
				if(!eos.IsFriendsListAllowed()) return;

				refreshStarted = true;
				refreshStartedUtc = DateTime.UtcNow;
				FriendsListManager friends = FriendsListManager.Instance;
				friends.StartCoroutine(friends.RefreshFriendsList((Il2CppSystem.Action)(() => refreshDone = true), true));
			}
			catch(Exception ex)
			{
				refreshStarted = true;   // don't retry every frame
				Hydra.Log.LogWarning($"[BlockedBy] Couldn't refresh the friends list: {ex.Message}");
			}
		}

		/// <summary>The players who blocked you, and whether the list can be trusted yet.</summary>
		public static State Get(List<Entry> into)
		{
			into.Clear();
			try
			{
				if(!EOSManager.InstanceExists || !FriendsListManager.InstanceExists) return State.NotLoaded;
				if(!EOSManager.Instance.IsFriendsListAllowed()) return State.Unavailable;

				var list = FriendsListManager.Instance.BlockedByPlayers;
				if(list != null)
				{
					foreach(var blocked in list)
					{
						if(blocked == null) continue;
						into.Add(new Entry { FriendCode = blocked.FriendCode ?? "", Puid = blocked.SenderId ?? "" });
					}
				}

				// Anything in the list is real. An empty list only means "nobody" once our refresh has come back
				// (or has had plenty of time to).
				bool settled = refreshDone || (refreshStarted && (DateTime.UtcNow - refreshStartedUtc).TotalSeconds > RefreshTimeoutSeconds);
				return into.Count > 0 || (settled && list != null) ? State.Loaded : State.NotLoaded;
			}
			catch
			{
				into.Clear();
				return State.NotLoaded;
			}
		}

		/// <summary>The name of the player in your current lobby with this PUID or friend code, or null.</summary>
		public static string NameInLobby(Entry entry)
		{
			try
			{
				if(PlayerControl.AllPlayerControls == null || AmongUsClient.Instance == null) return null;
				foreach(PlayerControl player in PlayerControl.AllPlayerControls)
				{
					if(player == null || player.Data == null || player.AmOwner) continue;
					var client = AmongUsClient.Instance.GetClientFromCharacter(player);
					string puid = client != null ? client.ProductUserId : null;
					string code = !string.IsNullOrEmpty(player.Data.FriendCode) ? player.Data.FriendCode : client?.FriendCode;

					bool samePuid = !string.IsNullOrEmpty(entry.Puid) && string.Equals(puid, entry.Puid, StringComparison.OrdinalIgnoreCase);
					bool sameCode = !string.IsNullOrEmpty(entry.FriendCode) && string.Equals(code, entry.FriendCode, StringComparison.OrdinalIgnoreCase);
					if(samePuid || sameCode) return player.Data.PlayerName;
				}
			}
			catch { }
			return null;
		}
	}
}
