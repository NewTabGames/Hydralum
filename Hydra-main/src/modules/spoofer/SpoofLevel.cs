using AmongUs.Data;
using HarmonyLib;

namespace HydraMenu.modules.spoofer
{
	internal class SpoofLevel : Module
	{
		public SpoofLevel() : base("SpoofLevel") { }

		public uint SpoofedLevel { get; set; } = 200;

		private static SpoofLevel Instance
		{
			get { return ModuleManager.spoofLevel; }
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetLevel))]
		class SetLevel
		{
			static void Prefix(PlayerControl __instance, ref uint level)
			{
				if(!Instance.Enabled || !__instance.AmOwner) return;

				level = Utilities.ClampLevel(Instance.SpoofedLevel) - 1;
			}
		}

		protected override void OnEnable()
		{
			uint level = Utilities.ClampLevel(SpoofedLevel) - 1;
			if(PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null && PlayerControl.LocalPlayer.Data.PlayerLevel != level)
			{
				PlayerControl.LocalPlayer.RpcSetLevel(level);
			}
		}

		protected override void OnDisable()
		{
			uint trueLevel = DataManager.Player.Stats.Level;
			if(PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null && PlayerControl.LocalPlayer.Data.PlayerLevel != trueLevel)
			{
				PlayerControl.LocalPlayer.RpcSetLevel(trueLevel);
			}
		}
	}
}
