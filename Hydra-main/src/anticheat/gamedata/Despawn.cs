using AmongUs.InnerNet.GameDataMessages;
using Hazel;
using HydraMenu.network;
using InnerNet;
using static HydraMenu.network.Constants;

namespace HydraMenu.anticheat.gamedata
{
	internal class Despawn : GameDataCheck
	{
		public override bool Validate(MessageReader reader)
		{
			uint netId = reader.ReadPackedUInt32();
			InnerNetObject netObject = AmongUsClient.Instance.FindObjectByNetId<InnerNetObject>(netId);
			if(netObject == null || netObject.SpawnId == (uint)SpawnType.NetworkedPlayerInfo) return true;

			// Only the host should be despawning net objects
			if(AmongUsClient.Instance.AmHost)
			{
				Anticheat.Flag($"Received despawn for net object {(SpawnType)netObject.SpawnId} (net id: {netObject.NetId}) while host.");
				return false;
			}

			// Host-spawned dummies (Hydra's Spawn Dummy) are an extra body linked to an existing player's info, owned by
			// the host placeholder (-2), and they are not any client's character. The host removing one is expected, so
			// let it through instead of leaving a ghost dummy on our screen. Real characters are owned by their own
			// client (never -2) and our own is AmOwner, so neither can slip through here.
			PlayerControl dummy = netObject.GetComponent<PlayerControl>();
			if(dummy != null && !netObject.AmOwner && netObject.OwnerId == (int)OwnerIds.Host && dummy != PlayerControl.LocalPlayer
				&& AmongUsClient.Instance.GetClientFromCharacter(dummy) == null) return true;

			// Nobody should be despawning net objects we own (our PlayerControl, PlayerPhysics, or CustomNetworkTransform)
			bool isVanilla = Utilities.IsAnticheatPresent();
			if(isVanilla && netObject.AmOwner)
			{
				Anticheat.Flag($"Received despawn for net object {(SpawnType)netObject.SpawnId} (net id: {netObject.NetId}) which we own.");
				return false;
			}

			// The only time a net object is despawned in vanilla lobbies is when the host despawns the LobbyBehavior when the game starts
			if(isVanilla && netObject.SpawnId != (uint)SpawnType.LobbyBehavior)
			{
				Anticheat.Flag($"Received despawn for unexpected net object {(SpawnType)netObject.SpawnId} (net id: {netObject.NetId}).");
				return false;
			}

			return true;
		}

		public override GameDataTypes GetId()
		{
			return GameDataTypes.DespawnFlag;
		}
	}
}
