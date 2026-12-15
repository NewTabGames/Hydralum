using AmongUs.GameOptions;
using Hazel;

namespace HydraMenu.anticheat.rpc
{
	// A Guardian Angel protect request sent to the host. Only Guardian Angels (who are always dead) can send
	// one. Target state and range are left to the game's own host check (they can race with lag).
	internal class CheckProtect : RpcCheck
	{
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			// Protect requests are only sent to the host.
			if(!AmongUsClient.Instance.AmHost || player == null || player.Data == null || player.AmOwner) return true;

			string name = player.Data.PlayerName;

			if(player.Data.RoleType != RoleTypes.GuardianAngel)
			{
				Anticheat.Flag(player, $"{name} sent a protect request while being a {player.Data.RoleType}.");
				return false;
			}

			if(!player.Data.IsDead)
			{
				Anticheat.Flag(player, $"{name} sent a protect request while alive.");
				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.CheckProtect;
		}
	}
}
