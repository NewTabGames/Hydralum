using HydraMenu.modules;
using UnityEngine;

namespace HydraMenu.routines
{
	// Airship only, host only: keeps snapping the moving platform between its two sides. The platform is a ship
	// system the host syncs to everyone, and a side change with nobody riding it makes every client jump it straight
	// to that side, so nobody can get on it.
	public class PlatformTroller : Routine
	{
		public PlatformTroller() : base("PlatformTroller") { }

		public float FlipDelay { get; set; } = 0.5f;
		private float timeElapsed = 0f;

		public override void Run()
		{
			timeElapsed += Time.deltaTime;
			if(timeElapsed < FlipDelay) return;
			timeElapsed = 0f;

			if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Platform Troller", "Platform Troller was disabled as you are no longer the host.", 10);
				Enabled = false;
				return;
			}

			MovingPlatformBehaviour platform = GetPlatform();
			if(platform == null) return;

			// The game resets the platform for meetings, and moving it under someone riding it would strand them
			if(MeetingHud.Instance != null || ExileController.Instance != null) return;
			if(platform.Target != null) return;

			// Marks the platform dirty, so the host's next ship update sends the new side to everyone
			platform.SetSide(!platform.IsLeft);
		}

		public static bool IsAirship()
		{
			return ShipStatus.Instance != null && ShipStatus.Instance.TryCast<AirshipStatus>() != null;
		}

		private static MovingPlatformBehaviour GetPlatform()
		{
			if(ShipStatus.Instance == null) return null;

			AirshipStatus airship = ShipStatus.Instance.TryCast<AirshipStatus>();
			if(airship == null || airship.GapPlatform == null) return null;

			return airship.GapPlatform;
		}

		private void OnDisconnect()
		{
			Hydra.notifications.Send("Platform Troller", "Platform Troller was disabled as you left the game.", 10);
			Enabled = false;
		}

		protected override void OnEnable()
		{
			if(PlayerControl.LocalPlayer == null || AmongUsClient.Instance == null || GetPlatform() == null)
			{
				Hydra.notifications.Send("Platform Troller", "Platform Troller only works once a game on the Airship has started.", 10);
				Enabled = false;
				return;
			}

			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Platform Troller", "Platform Troller only works if you are the host.", 10);
				Enabled = false;
				return;
			}

			if(GameManager.Instance != null && GameManager.Instance.IsHideAndSeek())
			{
				Hydra.notifications.Send("Platform Troller", "The platform is out of order in Hide and Seek.", 10);
				Enabled = false;
				return;
			}

			timeElapsed = 0f;
			EventCoordinator.OnDisconnect += OnDisconnect;
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnDisconnect -= OnDisconnect;
		}
	}
}
