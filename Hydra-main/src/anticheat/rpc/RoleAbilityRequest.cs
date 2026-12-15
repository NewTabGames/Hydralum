using AmongUs.GameOptions;
using Hazel;

namespace HydraMenu.anticheat.rpc
{
	// Role ability requests sent to the host (CheckShapeshift, CheckVanish, CheckAppear). Only a player who
	// has that role can send them. The host assigns roles, so its view of the sender's role is authoritative.
	internal sealed class RoleAbilityRequest : RpcCheck
	{
		private readonly RpcCalls id;
		private readonly RoleTypes requiredRole;

		public RoleAbilityRequest(RpcCalls id, RoleTypes requiredRole)
		{
			this.id = id;
			this.requiredRole = requiredRole;
		}

		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			// Ability requests are only sent to the host.
			if(!AmongUsClient.Instance.AmHost || player == null || player.Data == null || player.AmOwner) return true;

			if(player.Data.RoleType != requiredRole)
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} sent a {requiredRole}-only request ({id}) while being a {player.Data.RoleType}.");
				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return id;
		}
	}
}
