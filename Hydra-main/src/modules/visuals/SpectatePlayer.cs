using InnerNet;
using UnityEngine;

namespace HydraMenu.modules.visuals
{
	internal class SpectatePlayer : Module
	{
		public SpectatePlayer() : base("SpectatePlayer") { }

		public PlayerControl target;

		private void OnPlayerDisconnect(ClientData client, DisconnectReasons reason)
		{
			if(client.Character != target) return;

			Hydra.notifications.Send("Spectate Player", "Spectate Player was disabled as the player you were spectating left the game.");
			Enabled = false;
		}

		// Picking a different player while spectating keeps this enabled, so OnEnable does not run again.
		// The menu calls this after the selection so the camera actually moves to the new player.
		public void RefreshCameraTarget()
		{
			if(!Enabled || target == null || Camera.main == null) return;

			FollowerCamera camera = Camera.main.GetComponent<FollowerCamera>();
			if(camera != null && camera.Target != target) camera.SetTarget(target);
		}

		protected override void OnEnable()
		{
			// In case this module was enabled as part of the config
			if(target == null)
			{
				_enabled = false;
				return;
			}

			RefreshCameraTarget();

			HudManager.Instance.ShadowQuad.gameObject.SetActive(false);

			EventCoordinator.OnPlayerDisconnect += OnPlayerDisconnect;
		}

		protected override void OnDisable()
		{
			// Clear the spectate target so a later enable (e.g. from loading a new config) can't resume
			// spectating a stale player instead of properly turning the feature off.
			target = null;

			if(PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null)
			{
				FollowerCamera camera = Camera.main.GetComponent<FollowerCamera>();
				camera.SetTarget(PlayerControl.LocalPlayer);

				bool shouldBeEnabled = !RoleManager.IsGhostRole(PlayerControl.LocalPlayer.Data.RoleType);
				HudManager.Instance.ShadowQuad.gameObject.SetActive(shouldBeEnabled);
			}

			EventCoordinator.OnPlayerDisconnect -= OnPlayerDisconnect;
		}
	}
}