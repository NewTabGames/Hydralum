using HarmonyLib;
using HydraMenu.anticheat;
using InnerNet;
using System.Collections.Generic;

namespace HydraMenu.modules.host
{
	internal class BlockLowLevels : Module
	{
		public BlockLowLevels() : base("BlockLowLevels") { }

		public uint MinLevel { get; set; } = 20;

		// Only kick once this many players are in the lobby, us included, so an empty one can still fill up. 0 = always
		public uint AfterPlayers { get; set; } = 0;

		// Low levels who got in while there was room stay: everyone sends their level again when they come back after a game
		private static readonly HashSet<string> letIn = new HashSet<string>();
		private static int letInLobby;

		private static BlockLowLevels Instance
		{
			get { return ModuleManager.blockLowLevels; }
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.SetLevel))]
		class OnSetLevel
		{
			static void Prefix(PlayerControl __instance, uint level)
			{
				if(!Instance.Enabled || !AmongUsClient.Instance.AmHost || __instance.AmOwner || !TooLow(level)) return;
				if(Whitelist.IsWhitelisted(__instance) || LetIn(__instance)) return;

				KickPlayer(__instance, level);
			}
		}

		// The game keeps a level as one less than what it shows, and as uint.MaxValue while it isn't known yet
		private static bool TooLow(uint level)
		{
			return level != uint.MaxValue && level + 1 < Instance.MinLevel;
		}

		private static bool LetIn(PlayerControl player)
		{
			if(Instance.AfterPlayers == 0) return false;

			string who = Who(player);
			if(letIn.Contains(who)) return true;
			if(OthersInLobby(player.OwnerId) >= Instance.AfterPlayers) return false;
			letIn.Add(who);
			return true;
		}

		private static string Who(PlayerControl player)
		{
			AmongUsClient game = AmongUsClient.Instance;
			if(game.GameId != letInLobby)
			{
				letInLobby = game.GameId;
				letIn.Clear();
			}

			string puid = game.GetClient(player.OwnerId)?.ProductUserId;
			return string.IsNullOrEmpty(puid) ? player.OwnerId.ToString() : puid;
		}

		// Real players only: dummies have no client, and someone still loading in has no character yet
		private static int OthersInLobby(int joining)
		{
			int count = 0;
			foreach(ClientData client in AmongUsClient.Instance.allClients)
			{
				if(client != null && client.Id != joining && client.Character != null) count++;
			}
			return count;
		}

		private static void KickPlayer(PlayerControl player, uint level)
		{
			Hydra.notifications.Send("Block Low Levels", $"{player.Data.PlayerName} is level {level + 1}, which is below the level threshold. They will be kicked from the game.");
			AmongUsClient.Instance.KickPlayer(player.OwnerId, false);
		}

		protected override void OnEnable()
		{
			if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				// AmOwner also covers our dummies: they share our client, so kicking one would kick us
				if(player.AmOwner || player.Data == null || player.Data.Disconnected || !TooLow(player.Data.PlayerLevel)) continue;
				if(Whitelist.IsWhitelisted(player)) continue;

				// Waiting for more players: whoever is already here stays
				if(AfterPlayers > 0)
				{
					letIn.Add(Who(player));
					continue;
				}

				KickPlayer(player, player.Data.PlayerLevel);
			}
		}
	}
}