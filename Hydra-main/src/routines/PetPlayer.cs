using Hazel;
using HydraMenu.modules;
using InnerNet;
using UnityEngine;

namespace HydraMenu.routines
{

	public class PetPlayerRoutine : Routine
	{
		public PetPlayerRoutine() : base("PetPlayer") { }

		// This can not be too low, otherwise the petting animation will snap and look unpleasant
		public readonly float PET_DELAY = 0.60f;

		public PlayerControl target;
		private float timeElapsed = 0.0f;
		private bool _frozeMovement = false;

		public override void Run()
		{
			if(PlayerControl.LocalPlayer == null || target == null) return;

			// The target can change while this stays enabled, so keep the movement lock in step with it
			UpdateMovementLock();

			timeElapsed += Time.deltaTime;
			if(timeElapsed < PET_DELAY) return;
			timeElapsed = 0.0f;

			Vector2 petPosition = target.transform.position;
			petPosition.y -= PlayerControl.LocalPlayer.cosmetics.currentPet.yOffset * 2;

			// The PlayerPhysics::CoPet function calls the PlayerPhysics::CancelPet function
			// which sets PlayerControl::moveable to true, allowing the player to move again
			// So we just reimplement the necessary parts to get our petting hand to show, and to send the Pet RPC
			PlayerControl.LocalPlayer.cosmetics.CurrentPet.SetGettingPet(true, petPosition);
			PlayerControl.LocalPlayer.cosmetics.PettingHand.StartPet(PlayerControl.LocalPlayer.cosmetics.currentPet);

			MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(
				PlayerControl.LocalPlayer.MyPhysics.NetId,
				(byte)RpcCalls.Pet,
				SendOption.Reliable,
				-1
			);

			NetHelpers.WriteVector2(PlayerControl.LocalPlayer.GetTruePosition(), writer);
			NetHelpers.WriteVector2(petPosition, writer);

			AmongUsClient.Instance.FinishRpcImmediately(writer);
		}

		// Moving while petting someone else drags our petting hand along, so we freeze our player then.
		// Petting ourselves is unaffected by our own movement, so we can keep walking.
		private void UpdateMovementLock()
		{
			bool shouldFreeze = target != null && target != PlayerControl.LocalPlayer;
			if(shouldFreeze == _frozeMovement) return;
			_frozeMovement = shouldFreeze;

			PlayerControl.LocalPlayer.moveable = !shouldFreeze;
			if(shouldFreeze) PlayerControl.LocalPlayer.NetTransform.body.velocity = Vector2.zero;
		}

		private void OnDisconnect()
		{
			Hydra.notifications.Send("Pet Player", "Pet Player was disabled as you left the game.", 10);
			Enabled = false;
		}

		private void OnPlayerDisconnect(ClientData client, DisconnectReasons reason)
		{
			if(client.Character != target) return;

			Hydra.notifications.Send("Pet Player", "Pet Player was disabled as the player you were petting left the game");
			Enabled = false;
		}

		protected override void OnEnable()
		{
			if(PlayerControl.LocalPlayer == null)
			{
				_enabled = false;
				return;
			}

			_frozeMovement = false;
			UpdateMovementLock();

			EventCoordinator.OnDisconnect += OnDisconnect;
			EventCoordinator.OnPlayerDisconnect += OnPlayerDisconnect;
		}

		protected override void OnDisable()
		{
			target = null;

			_frozeMovement = false;

			if(PlayerControl.LocalPlayer != null)
			{
				PlayerControl.LocalPlayer.moveable = true;
				PlayerControl.LocalPlayer.MyPhysics.RpcCancelPet();
			}

			EventCoordinator.OnDisconnect -= OnDisconnect;
			EventCoordinator.OnPlayerDisconnect -= OnPlayerDisconnect;
		}
	}
}