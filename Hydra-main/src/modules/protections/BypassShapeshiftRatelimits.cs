using AmongUs.GameOptions;
using InnerNet;

namespace HydraMenu.modules.protections
{
	internal class BypassShapeshiftRatelimits : Module
	{
		// Shapeshifting and reverting shapeshifts have strict ratelimits for the host, which can impact the Mass Shapeshift feature in Host options
		// We can bypass these ratelimits by sending a game options update and setting the shapeshift cooldown to zero seconds
		public BypassShapeshiftRatelimits() : base("BypassShapeshiftRatelimits")
		{
			base.Enabled = true;
		}

		private void OnGameStart()
		{
			if(!AmongUsClient.Instance.AmHost) return;

			SendBypassOptions();
		}

		internal static bool IsHostMidGame
		{
			get { return AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started; }
		}

		// Also used one-off by the Host tab's shapeshift controls when this toggle is off
		internal static void SendBypassOptions()
		{
			PlayerControl player = Utilities.GetRandomPlayer();
			if(player == null) return;

			IGameOptions options = GameOptions.CreateCloneOptions((GameManager.Instance == null || GameManager.Instance.LogicOptions == null ? null : GameManager.Instance.LogicOptions.currentGameOptions));
			options.SetFloat(FloatOptionNames.ShapeshifterCooldown, 0.0f);

			// Send the settings update to a random player, we don't want to mess up our saved lobby settings
			GameOptions.SendGameOptionsToClient(options, player.OwnerId);
		}

		protected override void OnEnable()
		{
			EventCoordinator.OnGameStart += OnGameStart;

			if(IsHostMidGame) SendBypassOptions();
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnGameStart -= OnGameStart;

			// Resend the real game options to undo the bypass
			if(IsHostMidGame && GameManager.Instance != null && GameManager.Instance.LogicOptions != null) GameManager.Instance.LogicOptions.SetDirty();
		}
	}
}