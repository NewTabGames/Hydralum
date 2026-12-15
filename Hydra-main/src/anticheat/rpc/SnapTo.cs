using Hazel;
using System;

namespace HydraMenu.anticheat.rpc
{
	internal class SnapTo : RpcCheck
	{
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			// Vector2 position = NetHelpers.ReadVector2(reader);
			// ushort seqId = reader.ReadUInt16();

			// The host's dummies (extra bodies of a player, owned by the host with no client of their own, see
			// modules/host/DummySpawner.cs) teleport with SnapTo. That isn't the copied player doing it.
			// Only for non-hosts: the host is the only one allowed to send it, and never receives its own
			if(!AmongUsClient.Instance.AmHost && player.OwnerId == (int)network.Constants.OwnerIds.Host && AmongUsClient.Instance.GetClientFromCharacter(player) == null)
			{
				return true;
			}

			if(LobbyBehaviour.Instance != null)
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} sent the SnapTo RPC while inside the lobby.");

				// We are not able to send SnapTo RPCs with other player's NetTransform net ids on Vanilla servers
				if(AmongUsClient.Instance.AmHost && !Utilities.IsAnticheatPresent())
				{
					player.NetTransform.RpcSnapTo(player.transform.position);
				}

				return false;
			}

			return true;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.SnapTo;
		}

		public override Type GetExpectedNetObject()
		{
			return typeof(CustomNetworkTransform);
		}
	}
}