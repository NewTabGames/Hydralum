using Hazel;
using InnerNet;

namespace HydraMenu.anticheat.rpc
{
	// A kill request sent to the host. Only the conditions that can never happen for a vanilla client are
	// flagged. Things that can race with lag (target just died / entered a vent / left the game, kill
	// range) are left to the game's own host check, which simply rejects the kill.
	internal class CheckMurder : RpcCheck
	{
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			// Kill requests are only sent to the host.
			if(!AmongUsClient.Instance.AmHost || player == null || player.Data == null || player.AmOwner) return true;

			PlayerControl target = MessageExtensions.ReadNetObject<PlayerControl>(reader);
			if(target == null) return true;

			string name = player.Data.PlayerName;

			if(target == player)
			{
				Anticheat.Flag(player, $"{name} sent a kill request targeting themselves.");
				return false;
			}

			RoleBehaviour role = player.Data.Role;
			if(role == null) return true;

			if(!role.IsImpostor)
			{
				Anticheat.Flag(player, $"{name} sent a kill request while not being an impostor ({player.Data.RoleType}).");
				return false;
			}

			if(player.Data.IsDead)
			{
				Anticheat.Flag(player, $"{name} sent a kill request while dead.");
				return false;
			}

			RoleBehaviour targetRole = target.Data?.Role;
			if(targetRole != null && targetRole.IsImpostor)
			{
				Anticheat.Flag(player, $"{name} sent a kill request on {target.Data.PlayerName}, who is an impostor.");
				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.CheckMurder;
		}
	}
}
