using System.Collections.Generic;
using InnerNet;
using UnityEngine;

namespace HydraMenu.modules.troll
{
	// Reports every new body as the picked player
	internal class AutoReportBodies : Module
	{
		public AutoReportBodies() : base("AutoReportBodies") { }

		private const float CheckInterval = 0.1f;
		// The game turns a body on once the kill animation ends. Past this long, report it even if that didn't happen.
		private const float MaxAnimationWait = 3f;
		private const float GiveUpAfter = 6f;

		private class Kill
		{
			public byte victimId;
			public string message;
			public float time;
		}

		// Who reports the bodies
		public PlayerControl target;

		private readonly List<Kill> kills = new List<Kill>();
		private float nextCheck;

		public void SetTarget(PlayerControl player)
		{
			if(player != null && !CanReportAs(player))
			{
				Hydra.notifications.Send("Auto Report Bodies", "You must be the host of the lobby to make another player report bodies.");
				return;
			}

			target = player;
			Enabled = player != null;
		}

		private static bool CanReportAs(PlayerControl player)
		{
			return player == PlayerControl.LocalPlayer || !Utilities.IsAnticheatPresent() || (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost);
		}

		private static bool CanStartMeeting()
		{
			AmongUsClient client = AmongUsClient.Instance;
			if(client == null || ShipStatus.Instance == null || GameManager.Instance == null || GameManager.Instance.IsHideAndSeek()) return false;
			if(client.NetworkMode != NetworkModes.FreePlay && client.GameState != InnerNetClient.GameStates.Started) return false;

			return MeetingHud.Instance == null && ExileController.Instance == null;
		}

		// This runs before the victim dies and before their body exists, so the kill is only noted down here
		private void OnPlayerMurder(PlayerControl murderer, PlayerControl victim, MurderResultFlags flags)
		{
			if(!flags.HasFlag(MurderResultFlags.Succeeded) || murderer == null || murderer.Data == null || victim == null || victim.Data == null) return;
			if(!CanStartMeeting()) return;

			kills.Add(new Kill
			{
				victimId = victim.PlayerId,
				message = $"{victim.Data.PlayerName} was killed by {murderer.Data.PlayerName} ({Utilities.GetPlayerColor(murderer.Data)})",
				time = Time.time
			});
		}

		// Called every frame by ModuleManager
		public void Tick()
		{
			if(!Enabled) return;

			if(target == null)
			{
				Enabled = false;
				Hydra.notifications.Send("Auto Report Bodies", "Auto Report Bodies was disabled as the game ended or the player left.");
				return;
			}

			if(kills.Count == 0 || Time.time < nextCheck) return;
			nextCheck = Time.time + CheckInterval;

			// A meeting clears every body, so there is nothing left to report
			if(!CanStartMeeting())
			{
				kills.Clear();
				return;
			}

			kills.RemoveAll(kill => Time.time - kill.time > GiveUpAfter);

			foreach(DeadBody body in Object.FindObjectsOfType<DeadBody>())
			{
				if(body == null || body.Reported) continue;

				Kill kill = kills.Find(k => k.victimId == body.ParentId);
				if(kill == null || (!body.enabled && Time.time - kill.time < MaxAnimationWait)) continue;

				NetworkedPlayerInfo victim = GameData.Instance != null ? GameData.Instance.GetPlayerById(kill.victimId) : null;
				if(victim == null || !victim.IsDead) continue;

				kills.Clear();
				Report(victim, kill);
				return;
			}
		}

		private void Report(NetworkedPlayerInfo victim, Kill kill)
		{
			if(target.Data == null) return;

			// The game ignores reports from dead players
			if(target.Data.IsDead)
			{
				Hydra.notifications.Send("Auto Report Bodies", $"{kill.message}, but {target.Data.PlayerName} is dead and can't report the body.");
				return;
			}

			// We may have stopped being the host since the player was picked
			if(!CanReportAs(target))
			{
				Enabled = false;
				Hydra.notifications.Send("Auto Report Bodies", "Auto Report Bodies was disabled as you are no longer the host.");
				return;
			}

			if(AmongUsClient.Instance.AmHost && ModuleManager.disableMeetings.Enabled) return;

			Hydra.notifications.Send("Auto Report Bodies", $"{kill.message}, and the body was reported as {target.Data.PlayerName}.");
			// As the host this starts the meeting right away, after the game's own checks (game over, meeting already open)
			target.CmdReportDeadBody(victim);
		}

		protected override void OnEnable()
		{
			// The picked player isn't saved in the config, so there is nobody to report as after a restart
			if(target == null)
			{
				_enabled = false;
				return;
			}

			EventCoordinator.OnPlayerMurder += OnPlayerMurder;
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnPlayerMurder -= OnPlayerMurder;
			target = null;
			kills.Clear();
		}
	}
}
