using HydraMenu.modules;
using HydraMenu.modules.host;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.routines
{
	// Shapeshift Spam: the players picked in the Host tab's "Who" (you, if nobody is picked) keep shapeshifting
	// into different random players, with no animation. Host only: asking the host this fast as a non-host
	// Shapeshifter gets you kicked.
	public class ShapeshiftSpam : Routine
	{
		public ShapeshiftSpam() : base("ShapeshiftSpam") { }

		private const float DELAY = 0.1f;
		// 30 messages a second. Spamming 3 players at ~90 a second got the host kicked for "Hacking" after a couple of
		// seconds; 30 a second (one player with the role swap) ran fine for as long as it was left on.
		private const int MaxMessagesPerTick = 3;
		private float timeElapsed = 0f;
		private int nextIndex = 0;                     // round-robin start, when there are more players than fit in one message
		private bool turnedOnBypass = false;           // we switched the shapeshift ratelimit bypass on, so switch it off after
		private readonly HashSet<byte> touched = new HashSet<byte>();   // who we shapeshifted, to turn them back after

		public override void Run()
		{
			timeElapsed += Time.deltaTime;
			if(timeElapsed < DELAY) return;
			timeElapsed = 0f;

			if(PlayerControl.LocalPlayer == null || AmongUsClient.Instance == null || ShipStatus.Instance == null) return;
			if(!AmongUsClient.Instance.AmHost)
			{
				Enabled = false;
				return;
			}
			// The game turns everyone back for meetings anyway
			if(MeetingHud.Instance != null || ExileController.Instance != null) return;

			List<PlayerControl> victims = ShapeshiftControls.GetWho();
			if(victims.Count == 0) return;

			// The server kicks a host that sends too many shapeshifts too fast, so each tick only spends
			// MaxMessagesPerTick messages: a player costs 3 (the Shapeshifter role swap), or 1 if they really are a
			// Shapeshifter. With more players picked than that covers, they take turns.
			if(nextIndex >= victims.Count) nextIndex = 0;

			var sender = new ShapeshiftControls.Sender();
			int budget = MaxMessagesPerTick;
			int count = 0;
			while(count < victims.Count)
			{
				PlayerControl victim = victims[(nextIndex + count) % victims.Count];
				int cost = ShapeshiftControls.Sender.Cost(victim);
				if(count > 0 && cost > budget) break;   // always at least one player a tick
				budget -= cost;
				count++;
				if(victim.inVent) continue;

				// Never the same look twice in a row. If they and one other player are the only ones left, they go
				// back and forth between that player and themselves.
				int current = victim.shapeshiftTargetPlayerId;
				PlayerControl target = ShapeshiftControls.RandomPlayer(victim, current);
				if(target == null)
				{
					if(current == -1) continue;
					target = victim;
				}

				sender.Add(victim, target, false);
				touched.Add(victim.PlayerId);
			}
			sender.Finish();
			nextIndex = (nextIndex + count) % victims.Count;
		}

		private void OnDisconnect()
		{
			touched.Clear();
			Hydra.notifications.Send("Shapeshift Spam", "Shapeshift Spam was disabled as you left the game.", 10);
			Enabled = false;
		}

		protected override void OnEnable()
		{
			if(PlayerControl.LocalPlayer == null || AmongUsClient.Instance == null || ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Shapeshift Spam", "Shapeshift Spam can only be used once the game has started.", 10);
				Enabled = false;
				return;
			}

			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Shapeshift Spam", "Shapeshift Spam only works when you are the host.", 10);
				Enabled = false;
				return;
			}

			if(!ShapeshiftControls.CanUse("Shapeshift Spam"))
			{
				Enabled = false;
				return;
			}

			// The server enforces the Shapeshifter cooldown, even on the host: shapeshifting again soon after turning
			// back gets you kicked for "Hacking". The ratelimit bypass (Protections tab) makes the server see a 0s
			// cooldown, so switch it on while this runs, and put it back how it was afterwards.
			if(!ModuleManager.bypassShapeshiftRatelimits.Enabled)
			{
				ModuleManager.bypassShapeshiftRatelimits.Enabled = true;
				turnedOnBypass = true;
			}

			timeElapsed = DELAY;   // first shapeshift right away
			nextIndex = 0;
			touched.Clear();
			EventCoordinator.OnDisconnect += OnDisconnect;
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnDisconnect -= OnDisconnect;

			// Turn everyone it shapeshifted back into themselves, however it got switched off
			try { RevertTouched(); }
			catch { }
			touched.Clear();

			// After turning them back, so those shapeshifts still get the bypass
			if(turnedOnBypass)
			{
				turnedOnBypass = false;
				ModuleManager.bypassShapeshiftRatelimits.Enabled = false;
			}
		}

		private void RevertTouched()
		{
			if(touched.Count == 0 || PlayerControl.AllPlayerControls == null) return;
			if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost || ShipStatus.Instance == null) return;

			var sender = new ShapeshiftControls.Sender();
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected) continue;
				if(!touched.Contains(player.PlayerId) || player.shapeshiftTargetPlayerId == -1) continue;
				sender.Add(player, player, false);
			}
			sender.Finish();
		}
	}
}
