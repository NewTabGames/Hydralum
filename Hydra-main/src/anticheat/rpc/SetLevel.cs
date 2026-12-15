using HarmonyLib;
using Hazel;
using System.Collections.Generic;

namespace HydraMenu.anticheat.rpc
{
	internal class SetLevel : RpcCheck
	{
		public readonly uint MAX_PLAYER_LEVEL = 10000;

		// A cheater who sets a huge level often spams the RPC, which used to put one notification on screen per
		// message. Each player is flagged once per lobby for each problem; repeats are still blocked, just quietly.
		private static readonly HashSet<int> alreadyFlagged = new HashSet<int>();
		private const int TooHigh = 0;
		private const int MidGame = 1;

		private static bool FirstTime(PlayerControl player, int problem)
		{
			return alreadyFlagged.Add((player.PlayerId << 1) | problem);
		}

		// We should not block SetLevel RPCs
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			uint level = reader.ReadPackedUInt32();

			// The vanilla Among Us anticheat bans players if they send a SetLevel RPC with a lever greater than 100k
			// This is rather generous, we just check if the requested player level is greater than 10k
			if(level > MAX_PLAYER_LEVEL)
			{
				// Shown as level + 1 in game, like everywhere else
				if(FirstTime(player, TooHigh)) Anticheat.Flag(player, $"{player.Data.PlayerName} set an impossible level ({(ulong)level + 1}).");
				player.SetLevel(MAX_PLAYER_LEVEL);
				return false;
			}

			// The SetLevel RPC should only be sent when a player joins the game in the lobby
			if(ShipStatus.Instance)
			{
				if(FirstTime(player, MidGame)) Anticheat.Flag(player, $"{player.Data.PlayerName} sent SetLevel RPC when the game has already started.");
				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.SetLevel;
		}

		// A new lobby: everyone can be flagged (once) again
		[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
		private static class ResetOnJoin
		{
			private static void Postfix() => alreadyFlagged.Clear();
		}
	}
}
