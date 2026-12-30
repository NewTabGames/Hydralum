using System;
using System.Collections.Generic;
using HydraMenu.network;
using UnityEngine;

namespace HydraMenu
{
	// Ejects players on everyone's screen, one after another. The other players only know about a meeting that was spawned
	// for them, so without one going on it makes one first. The game takes one ejection per meeting.
	public static class Ejector
	{
		private const float Gap = 2f;      // after an ejection, so it's over for everyone else too

		private static readonly List<byte> waiting = new List<byte>();
		private static byte current = byte.MaxValue;      // who is being ejected right now
		private static float nextStart;

		public static void Eject(IEnumerable<PlayerControl> players)
		{
			if(!Allowed)
			{
				Hydra.notifications.Send("Eject Player", "You must be the host of the lobby in order to use this feature.");
				return;
			}
			if(ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Eject Player", "The game must have started in order for this feature to work.");
				return;
			}

			foreach(PlayerControl player in players)
			{
				if(player == null || player.Data == null) continue;
				byte id = player.PlayerId;
				if(id != current && !waiting.Contains(id)) waiting.Add(id);
			}
			Update();
		}

		private static bool Allowed => AmongUsClient.Instance != null && (AmongUsClient.Instance.AmHost || !Utilities.IsAnticheatPresent());

		// An ejection is playing, or a meeting already has its result
		private static bool Busy => ExileController.Instance != null || IntroCutscene.Instance != null
			|| (MeetingHud.Instance != null && MeetingHud.Instance.state >= MeetingHud.MeetingStates.Results);

		// Called every frame
		public static void Update()
		{
			if(waiting.Count == 0 && current == byte.MaxValue) return;
			if(ShipStatus.Instance == null || !Allowed)
			{
				waiting.Clear();
				current = byte.MaxValue;
				return;
			}

			if(Busy)
			{
				nextStart = Time.unscaledTime + Gap;
				return;
			}
			if(Time.unscaledTime < nextStart) return;

			current = byte.MaxValue;
			if(waiting.Count == 0) return;
			byte next = waiting[0];
			waiting.RemoveAt(0);

			NetworkedPlayerInfo target = GameData.Instance.GetPlayerById(next);
			if(target == null || target.Disconnected) return;

			current = next;
			nextStart = Time.unscaledTime + Gap;
			Start(target);
		}

		private static void Start(NetworkedPlayerInfo target)
		{
			BatchedMessage batch = new BatchedMessage();

			if(MeetingHud.Instance == null)
			{
				MeetingHud hud = UnityEngine.Object.Instantiate<MeetingHud>(HudManager.Instance.MeetingPrefab);
				MeetingHud.Instance = hud;
				hud.ServerStart(PlayerControl.LocalPlayer.PlayerId);
				batch.QueueSpawn(hud);
			}

			batch.QueueVotingComplete(Array.Empty<MeetingHud.VoterState>(), target, false, false, 0);
			batch.QueueCloseMeeting();
			batch.FinishBatch();
		}
	}
}
