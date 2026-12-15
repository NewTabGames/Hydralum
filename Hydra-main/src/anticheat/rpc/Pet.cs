using Hazel;
using System;

namespace HydraMenu.anticheat.rpc
{
	// The pet button only exists when you have a pet, so petting with no pet equipped is a modified client.
	internal class Pet : RpcCheck
	{
		private const string NoPet = "pet_EmptyPet";

		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			if(player == null || player.Data == null || player.AmOwner) return true;

			// The host's dummies have no client of their own (see EnterVent).
			if(!AmongUsClient.Instance.AmHost && player.OwnerId == (int)network.Constants.OwnerIds.Host && AmongUsClient.Instance.GetClientFromCharacter(player) == null)
			{
				return true;
			}

			// A shapeshifter wears someone else's outfit, so only flag when neither their own outfit nor the
			// one they're currently wearing has a pet.
			if(IsNoPet(player.Data.DefaultOutfit?.PetId) && IsNoPet(player.CurrentOutfit?.PetId))
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} petted with no pet equipped.");
				return false;
			}

			return true;
		}

		// Only the explicit "no pet" id counts. An empty/unknown id (outfit not loaded yet) is not flagged.
		private static bool IsNoPet(string petId)
		{
			return petId == NoPet;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.Pet;
		}

		public override Type GetExpectedNetObject()
		{
			return typeof(PlayerPhysics);
		}
	}
}
