using Hazel;
using System;

namespace HydraMenu.anticheat.rpc
{
	internal class ExitVent : RpcCheck
	{
		// Sending ExitVent RPCs can be used to make the player teleport to areas without having to send SnapTo RPCs
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			// The host's dummies (extra bodies of a player, owned by the host with no client of their own, see
			// modules/host/DummySpawner.cs) vent with the host's Vent button. That isn't the copied player doing it.
			if(!AmongUsClient.Instance.AmHost && player.OwnerId == (int)network.Constants.OwnerIds.Host && AmongUsClient.Instance.GetClientFromCharacter(player) == null)
			{
				return true;
			}

			if(ShipStatus.Instance == null)
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} tried to exit a vent when there is no instance of ShipStatus.");
				return false;
			}

			if(!player.Data.IsDead && !player.Data.Role.CanVent)
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} tried to exit a vent when their role ({player.Data.RoleType}) does not support venting.");
				return false;
			}

			if(GameManager.Instance.IsHideAndSeek() && RoleManager.IsImpostorRole(player.Data.RoleType))
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} tried to exit a vent while being the seeker.");
				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.ExitVent;
		}

		public override Type GetExpectedNetObject()
		{
			return typeof(PlayerPhysics);
		}
	}
}