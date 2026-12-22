using HarmonyLib;

namespace HydraMenu.modules.host
{
	internal class DisableGameEnd : Module
	{
		public DisableGameEnd() : base("DisableGameEnd") { }

		private static DisableGameEnd Instance
		{
			get { return ModuleManager.disableGameEnd; }
		}

		[HarmonyPatch(typeof(GameManager), nameof(GameManager.RpcEndGame))]
		class OnEndGame
		{
			static bool Prefix()
			{
				return !Instance.Enabled;
			}
		}

		// After an ejection the game skips fading back in when that ejection should end the game, because it expects
		// the end screen next. With the end blocked that never comes and the screen stays black, so say it isn't over.
		[HarmonyPatch(typeof(LogicGameFlowNormal), nameof(LogicGameFlowNormal.IsGameOverDueToDeath))]
		class NormalGameOverCheck
		{
			static void Postfix(ref bool __result)
			{
				if(Instance.Enabled) __result = false;
			}
		}

		[HarmonyPatch(typeof(LogicGameFlowHnS), nameof(LogicGameFlowHnS.IsGameOverDueToDeath))]
		class HideAndSeekGameOverCheck
		{
			static void Postfix(ref bool __result)
			{
				if(Instance.Enabled) __result = false;
			}
		}
	}
}