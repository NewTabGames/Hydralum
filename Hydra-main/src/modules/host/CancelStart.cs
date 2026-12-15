using HarmonyLib;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Cancel Start (always on, host only): while the game's 5-second start countdown runs, the Start button stays on
	// screen as "Cancel: N", and clicking it stops the countdown. Vanilla hides the button for the countdown, so a
	// start can't be taken back. (BetterAmongUs has the same feature.)
	//
	// The cancel is the game's own GameStartManager.ResetStartState: it puts the lobby back to "not starting" and,
	// as host, sends RpcSetStartCounter(-1), which stops the countdown on everyone else's screen too.
	internal static class CancelStart
	{
		// Whether the Start button's text is ours ("Cancel: N") and needs putting back
		private static bool showingCancel = false;

		private static bool Counting(GameStartManager manager)
		{
			return manager != null && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost
				&& manager.startState == GameStartManager.StartingStates.Countdown;
		}

		// Clicking Start runs BeginGame; during the countdown, that click means cancel
		[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.BeginGame))]
		private static class CancelOnClick
		{
			private static bool Prefix(GameStartManager __instance)
			{
				if(!Counting(__instance)) return true;

				try
				{
					if(__instance.gameStartSound != null && SoundManager.Instance != null) SoundManager.Instance.StopSound(__instance.gameStartSound);
					__instance.ResetStartState();
				}
				catch(System.Exception e)
				{
					Hydra.Log.LogError($"[Cancel Start] {e}");
				}
				return false;
			}
		}

		[HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
		private static class ShowCancelButton
		{
			private static void Postfix(GameStartManager __instance)
			{
				try
				{
					if(__instance == null || __instance.StartButton == null) return;

					if(Counting(__instance))
					{
						// The button instead of the "starting in" text, counting down
						if(__instance.GameStartTextParent != null) __instance.GameStartTextParent.SetActive(false);
						if(!__instance.StartButton.gameObject.activeSelf) __instance.StartButton.gameObject.SetActive(true);
						int seconds = Mathf.Max(0, (int)__instance.countDownTimer) + 1;
						SetText(__instance, $"Cancel: {seconds}");
						showingCancel = true;
					}
					else if(showingCancel)
					{
						showingCancel = false;
						SetText(__instance, TranslationController.Instance != null ? TranslationController.Instance.GetString(StringNames.StartLabel) : "Start");
					}
				}
				catch(System.Exception e)
				{
					showingCancel = false;
					Hydra.Log.LogError($"[Cancel Start] {e}");
				}
			}

			private static void SetText(GameStartManager manager, string text)
			{
				var label = manager.StartButton.buttonText;
				if(label != null && label.text != text) label.text = text;
			}
		}
	}
}
