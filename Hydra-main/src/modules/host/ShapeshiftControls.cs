using AmongUs.GameOptions;
using HydraMenu.modules.protections;
using HydraMenu.network;
using InnerNet;
using System;
using System.Collections.Generic;

namespace HydraMenu.modules.host
{
	// The Host tab's Shapeshift Controls: pick who shapeshifts and into whom, then Shapeshift / Revert, or
	// Shapeshift Spam (routines/ShapeshiftSpam.cs) for the same players.
	internal static class ShapeshiftControls
	{
		// "Into" choices besides a player id
		public const int IntoRandom = -1;    // everyone picked becomes the same random player
		public const int IntoShuffle = -2;   // each one becomes a different random player

		// Who shapeshifts. Nobody picked means just you.
		public static readonly HashSet<byte> who = new HashSet<byte>();
		public static bool everyone = false;
		public static int into = IntoRandom;
		public static bool skipAnimation = false;

		private static readonly Random rnd = new Random();

		static ShapeshiftControls()
		{
			// Player ids mean nothing in the next lobby
			EventCoordinator.OnDisconnect += () =>
			{
				who.Clear();
				if(into >= 0) into = IntoRandom;
			};
		}

		/// <summary>The living players picked in "Who" (you, if nobody is picked).</summary>
		public static List<PlayerControl> GetWho()
		{
			var list = new List<PlayerControl>();
			if(PlayerControl.AllPlayerControls == null) return list;
			PlayerControl me = PlayerControl.LocalPlayer;

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected || player.Data.IsDead) continue;
				bool picked = everyone || (who.Count == 0 ? player == me : who.Contains(player.PlayerId));
				if(picked) list.Add(player);
			}
			return list;
		}

		public static PlayerControl FindPlayer(int id)
		{
			if(id < 0 || PlayerControl.AllPlayerControls == null) return null;
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player != null && player.Data != null && !player.Data.Disconnected && player.PlayerId == id) return player;
			}
			return null;
		}

		/// <summary>A random living player other than `not` (and other than `avoid`, a player id). Null if none.</summary>
		public static PlayerControl RandomPlayer(PlayerControl not, int avoid = -1)
		{
			var candidates = new List<PlayerControl>();
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player == not || player.Data == null || player.Data.Disconnected || player.Data.IsDead) continue;
				if(player.PlayerId == avoid) continue;
				candidates.Add(player);
			}
			return candidates.Count == 0 ? null : candidates[rnd.Next(candidates.Count)];
		}

		// Same rules as the old Shapeshift Everyone buttons. Notifies and returns false if it can't be used.
		public static bool CanUse(string title)
		{
			if(AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null)
			{
				Hydra.notifications.Send(title, "The game must have started for this option to work.");
				return false;
			}

			bool hasAnticheat = Utilities.IsAnticheatPresent();
			if(hasAnticheat && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send(title, "You must be the host of the lobby in order to use this feature.");
				return false;
			}

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send(title, "The game must have started for this option to work.");
				return false;
			}

			if(hasAnticheat && ModuleManager.npiShim.Enabled)
			{
				Hydra.notifications.Send(title, "This feature is unavailable while an NPI Hijack is in use.");
				return false;
			}

			return true;
		}

		// The server enforces the Shapeshifter cooldown, even on the host (shapeshifting again soon after turning
		// back gets you kicked). If the Protections tab bypass is off, send its 0s-cooldown options once.
		public static void EnsureNoCooldown()
		{
			if(!ModuleManager.bypassShapeshiftRatelimits.Enabled && BypassShapeshiftRatelimits.IsHostMidGame)
				BypassShapeshiftRatelimits.SendBypassOptions();
		}

		/// <summary>The Shapeshift button: everyone in "Who" becomes whoever "Into" says.</summary>
		public static void ShapeshiftWho()
		{
			if(!CanUse("Shapeshift")) return;

			PlayerControl fixedTarget = null;
			if(into == IntoRandom) fixedTarget = RandomPlayer(null);
			else if(into >= 0) fixedTarget = FindPlayer(into);
			if(into != IntoShuffle && fixedTarget == null)
			{
				Hydra.notifications.Send("Shapeshift", "That player isn't in the game anymore. Pick someone else.");
				return;
			}

			EnsureNoCooldown();
			var sender = new Sender();
			foreach(PlayerControl victim in GetWho())
			{
				PlayerControl target = into == IntoShuffle ? RandomPlayer(victim, victim.shapeshiftTargetPlayerId) : fixedTarget;
				if(target == null || LooksLike(victim, target)) continue;
				sender.Add(victim, target, !skipAnimation);
			}
			sender.Finish();
		}

		/// <summary>The Revert button: everyone in "Who" who is shapeshifted turns back.</summary>
		public static void RevertWho()
		{
			if(!CanUse("Shapeshift")) return;

			EnsureNoCooldown();
			var sender = new Sender();
			foreach(PlayerControl victim in GetWho())
			{
				if(victim.shapeshiftTargetPlayerId != -1) sender.Add(victim, victim, !skipAnimation);
			}
			sender.Finish();
		}

		// Already shapeshifted into them (or is them and not shapeshifted)
		private static bool LooksLike(PlayerControl victim, PlayerControl target)
		{
			return victim == target ? victim.shapeshiftTargetPlayerId == -1 : victim.shapeshiftTargetPlayerId == target.PlayerId;
		}

		// Sends shapeshifts in as few messages as the packing limit allows. The server kicks for "Hacking" when
		// someone who isn't a Shapeshifter shapeshifts, so they're made Shapeshifter for just that message.
		public sealed class Sender
		{
			private readonly int limit = Math.Max(3, AmongUsClient.Instance.GetMaxMessagePackingLimit());
			private readonly bool hasAnticheat = Utilities.IsAnticheatPresent();
			private BatchedMessage batch = new BatchedMessage();

			public int Count { get; private set; }

			/// <summary>How many messages a shapeshift for this player takes: 3 with the role swap, else 1.</summary>
			public static int Cost(PlayerControl victim)
			{
				return Utilities.IsAnticheatPresent() && victim.Data.RoleType != RoleTypes.Shapeshifter ? 3 : 1;
			}

			public void Add(PlayerControl victim, PlayerControl target, bool animate)
			{
				RoleTypes role = victim.Data.RoleType;
				bool bypass = hasAnticheat && role != RoleTypes.Shapeshifter;

				if(batch.msgCount + (bypass ? 3 : 1) > limit)
				{
					batch.FinishBatch();
					batch = new BatchedMessage();
				}

				if(bypass) batch.QueueSetRole(victim, RoleTypes.Shapeshifter, true);
				batch.QueueShapeshift(victim, target, animate);
				if(bypass) batch.QueueSetRole(victim, role, true);
				Count++;
			}

			// Always called: an empty batch isn't sent, but its writer still has to be recycled
			public void Finish()
			{
				batch.FinishBatch();
			}
		}
	}
}
