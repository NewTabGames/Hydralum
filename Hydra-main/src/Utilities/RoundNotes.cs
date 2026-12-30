using System;
using System.Collections.Generic;
using System.Linq;
using HydraMenu.modules;
using HydraMenu.routines;
using UnityEngine;

namespace HydraMenu
{
	// What the AI is told about the round, so it can give an excuse that fits where you really were. Players are only
	// ever called by their color, never by their name.
	public static class RoundNotes
	{
		private const float LookEvery = 0.5f;
		private const float Sight = 5f;             // about how far a crewmate sees
		private const float Together = 1.5f;        // seconds: somebody seen this short before a vent or kill was there for it
		private const int MaxRooms = 4, MaxNear = 4, MaxKills = 4, MaxTasks = 3;
		private const int MaxLength = 700;          // AI_MAX_ROUND in worker.js

		private class Stay { public SystemTypes Room; public float From, To; }
		private class Kill { public byte Killer, Victim; public SystemTypes Room; public float Time; public string SeenBy; }

		private static readonly List<Stay> stays = new List<Stay>();
		private static readonly Dictionary<byte, (SystemTypes room, float time)> near = new Dictionary<byte, (SystemTypes, float)>();
		private static readonly List<Kill> kills = new List<Kill>();      // since the last meeting
		private static (SystemTypes room, float time, string seenBy)? vented;
		private static bool wasInVent, listening;
		private static float nextLook, meetingAt = -1f;
		private static IntPtr ship;

		private static float Now => Time.realtimeSinceStartup;
		private static bool InMeeting => MeetingHud.Instance != null || ExileController.Instance != null;

		// Called every frame
		public static void Update()
		{
			if(Now < nextLook) return;
			nextLook = Now + LookEvery;
			try { Look(); }
			catch { }      // the round is being loaded or closed
		}

		private static void Look()
		{
			if(!listening)
			{
				listening = true;
				EventCoordinator.OnPlayerMurder += OnMurder;
			}

			ShipStatus now = ShipStatus.Instance;
			PlayerControl me = PlayerControl.LocalPlayer;
			IntPtr id = now != null ? now.Pointer : IntPtr.Zero;
			if(id != ship)
			{
				ship = id;
				meetingAt = -1f;
				Forget();
			}
			if(now == null || me == null || me.Data == null) return;

			if(InMeeting)
			{
				if(meetingAt < 0f) meetingAt = Now;
				return;
			}
			if(meetingAt >= 0f)
			{
				meetingAt = -1f;
				Forget();
			}
			if(IntroCutscene.Instance != null) return;

			Vector2 at = me.GetTruePosition();
			SystemTypes room = RoomAt(at);
			Stay last = stays.Count > 0 ? stays[stays.Count - 1] : null;
			if(last != null && last.Room == room) last.To = Now;
			else
			{
				stays.Add(new Stay { Room = room, From = Now, To = Now });
				if(stays.Count > 20) stays.RemoveAt(0);
			}

			foreach(PlayerControl other in PlayerControl.AllPlayerControls)
			{
				if(other == null || other == me || other.Data == null || other.Data.IsDead || other.Data.Disconnected || other.inVent) continue;
				Vector2 there = other.GetTruePosition();
				if((there - at).sqrMagnitude > Sight * Sight || PhysicsHelpers.AnythingBetween(at, there, Constants.ShipOnlyMask, false)) continue;
				near[other.PlayerId] = (RoomAt(there), Now);
			}

			bool inVent = me.inVent;
			if(inVent && !wasInVent) vented = (room, Now, JustSeen(byte.MaxValue));
			wasInVent = inVent;
		}

		private static void Forget()
		{
			stays.Clear();
			near.Clear();
			kills.Clear();
			vented = null;
			wasInVent = false;
		}

		// Runs before the victim dies
		private static void OnMurder(PlayerControl killer, PlayerControl victim, MurderResultFlags flags)
		{
			try
			{
				if(!flags.HasFlag(MurderResultFlags.Succeeded) || killer == null || victim == null || victim.Data == null || victim.Data.IsDead || InMeeting) return;
				kills.Add(new Kill
				{
					Killer = killer.PlayerId, Victim = victim.PlayerId, Room = RoomAt(victim.GetTruePosition()), Time = Now,
					SeenBy = killer == PlayerControl.LocalPlayer ? JustSeen(victim.PlayerId) : ""
				});
			}
			catch { }
		}

		private static SystemTypes RoomAt(Vector2 position)
		{
			var rooms = ShipStatus.Instance != null ? ShipStatus.Instance.AllRooms : null;
			if(rooms == null) return SystemTypes.Hallway;
			foreach(PlainShipRoom room in rooms)
			{
				if(room != null && room.roomArea != null && room.RoomId != SystemTypes.Hallway && room.roomArea.OverlapPoint(position)) return room.RoomId;
			}
			return SystemTypes.Hallway;
		}

		// Who could see you a moment ago
		private static string JustSeen(byte except) =>
			string.Join(", ", near.Where(n => n.Key != except && Now - n.Value.time <= Together).Select(n => ColorOf(n.Key)).Where(c => c.Length > 0));

		private static string ColorOf(byte id)
		{
			NetworkedPlayerInfo player = GameData.Instance != null ? GameData.Instance.GetPlayerById(id) : null;
			return player != null && player.DefaultOutfit != null ? Utilities.GetPlayerColor(player) : "";
		}

		private static string RoomName(SystemTypes room) => room == SystemTypes.Hallway ? "a hallway" : RoomLockRoutine.RoomName(room);

		/// <summary>The round in a few short sentences, or empty outside of one. Call from the main thread.</summary>
		public static string Describe()
		{
			try
			{
				string text = Write();
				return text.Length > MaxLength ? text.Substring(0, MaxLength) : text;
			}
			catch(Exception e)
			{
				Hydra.Log.LogWarning($"AI round notes: {e.Message}");
				return "";
			}
		}

		private static string Write()
		{
			PlayerControl me = PlayerControl.LocalPlayer;
			if(me == null || me.Data == null || me.Data.DefaultOutfit == null) return "";
			string mine = Utilities.GetPlayerColor(me.Data);
			if(ShipStatus.Instance == null) return LobbyBehaviour.Instance != null ? $"In the lobby, the game hasn't started. The player is {mine}." : "";
			if(me.Data.Role == null) return "";

			var parts = new List<string>();
			MapNames map = Utilities.GetCurrentMap();
			bool meeting = InMeeting, dead = me.Data.IsDead, impostor = RoleManager.IsImpostorRole(me.Data.RoleType);
			float then = meeting && meetingAt >= 0f ? meetingAt : Now;
			// Written out each time: with only "2s", the AI took it for 2 seconds into the game
			string Ago(float time)
			{
				int seconds = Mathf.Max(0, Mathf.RoundToInt(then - time));
				return seconds == 0 ? (meeting ? "right before the meeting" : "just now") : $"{seconds}s {(meeting ? "before the meeting" : "ago")}";
			}

			// The most useful first, because a long one is cut off at the end
			string role = me.Data.RoleType switch
			{
				AmongUs.GameOptions.RoleTypes.CrewmateGhost => "Crewmate",
				AmongUs.GameOptions.RoleTypes.ImpostorGhost => "Impostor",
				var r => r.ToString()
			};
			string kind = role == "Crewmate" || role == "Impostor" ? role : $"{role} ({(impostor ? "impostor" : "crewmate")} team)";
			parts.Add($"The player is {mine}, {kind}, {(dead ? "dead" : "alive")}. Map: {(map == MapNames.Dleks ? "Skeld, mirrored" : map.ToString())}.");

			if(meeting)
			{
				string caller = MeetingHud.Instance != null ? ColorOf(MeetingHud.Instance.reporterId) : "";
				parts.Add($"A meeting is on{(caller.Length > 0 ? $", called by {caller}" : "")}.");
			}
			else parts.Add("No meeting right now.");

			if(vented is (SystemTypes ventRoom, float ventTime, string ventSeen))
				parts.Add($"The player vented in {RoomName(ventRoom)} {Ago(ventTime)}{(ventSeen.Length > 0 ? $", in sight of {ventSeen}" : ", nobody around")}.");
			foreach(Kill kill in Enumerable.Reverse(kills).OrderByDescending(k => k.Killer == me.PlayerId).Take(MaxKills))
			{
				bool byMe = kill.Killer == me.PlayerId;
				string seen = !byMe ? "" : kill.SeenBy.Length > 0 ? $", in sight of {kill.SeenBy}" : ", nobody around";
				parts.Add($"{(byMe ? "The player" : ColorOf(kill.Killer))} killed {ColorOf(kill.Victim)} in {RoomName(kill.Room)} {Ago(kill.Time)}{seen}.");
			}

			// Lists say it once, to stay short
			string Seconds(float time) => $"{Mathf.Max(0, Mathf.RoundToInt(then - time))}s";
			string unit = meeting ? "with seconds before the meeting" : "with seconds ago";

			// Walking through a doorway isn't being there
			var rooms = Enumerable.Reverse(stays).Where(s => s.Room != SystemTypes.Hallway && (s.To - s.From >= 1f || s == stays[stays.Count - 1])).Take(MaxRooms)
				.Select(s => $"{RoomName(s.Room)} {Seconds(s.To)}").ToList();
			if(rooms.Count > 0) parts.Add($"Rooms the player was in, newest first, {unit}: {string.Join(", ", rooms)}.");
			var seenNear = near.OrderByDescending(n => n.Value.time).Take(MaxNear).Select(n => $"{ColorOf(n.Key)} in {RoomName(n.Value.room)} {Seconds(n.Value.time)}").ToList();
			if(seenNear.Count > 0) parts.Add($"Seen near the player, {unit}: {string.Join(", ", seenNear)}.");

			var alive = new List<string>();
			var gone = new List<string>();
			var impostors = new List<string>();
			foreach(NetworkedPlayerInfo player in GameData.Instance.AllPlayers)
			{
				if(player == null || player.Disconnected || player.DefaultOutfit == null || player.PlayerId == me.PlayerId) continue;
				string color = Utilities.GetPlayerColor(player);
				(player.IsDead ? gone : alive).Add(color);
				if(player.Role != null && RoleManager.IsImpostorRole(player.RoleType)) impostors.Add(player.IsDead ? $"{color} (dead)" : color);
			}
			parts.Add($"{(impostor ? "Other impostors" : "Impostors")}: {(impostors.Count > 0 ? string.Join(", ", impostors) : "none")}.");
			parts.Add($"Others alive: {(alive.Count > 0 ? string.Join(", ", alive) : "none")}.");
			if(gone.Count > 0) parts.Add($"Dead: {string.Join(", ", gone)}.");

			var tasks = new List<string>();
			string sabotage = "";
			foreach(PlayerTask task in me.myTasks)
			{
				if(task == null || task.IsComplete) continue;
				if(task.TryCast<SabotageTask>() != null) sabotage = TranslationController.Instance.GetString(task.TaskType);
				else if(tasks.Count < MaxTasks && task.TryCast<NormalPlayerTask>() != null)
					tasks.Add($"{TranslationController.Instance.GetString(task.TaskType)} in {RoomName(task.StartAt)}");
			}
			if(sabotage.Length > 0) parts.Add($"Sabotage on: {sabotage}.");
			if(tasks.Count > 0) parts.Add($"{(impostor ? "Tasks they can fake" : "Tasks left")}: {string.Join(", ", tasks)}.");
			if(impostor && !dead && !meeting) parts.Add(me.killTimer > 0f ? $"Can kill in {Mathf.CeilToInt(me.killTimer)}s." : "Can kill now.");
			return string.Join(" ", parts);
		}
	}
}
