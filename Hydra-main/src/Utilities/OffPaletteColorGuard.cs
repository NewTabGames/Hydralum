using HarmonyLib;

namespace HydraMenu
{
	// Fortegreen is colour id 18, one past the end of the game's 18-colour palette. When the lobby host has it, the
	// game's own HostInfoPanel.SetUp (called from its Update, so every frame) indexes Palette.PlayerColors with it
	// and throws IndexOutOfRangeException - an endless error spam in the log. Skip that refresh while the host's
	// colour is off-palette; the panel just keeps its last state. Purely local.
	[HarmonyPatch(typeof(HostInfoPanel), nameof(HostInfoPanel.SetUp))]
	internal static class OffPaletteColorGuard
	{
		public static bool Prefix()
		{
			try
			{
				var host = GameData.Instance != null ? GameData.Instance.GetHost() : null;
				if(host == null || host.DefaultOutfit == null) return true;
				int colorId = host.DefaultOutfit.ColorId;
				return colorId >= 0 && colorId < Palette.PlayerColors.Length;
			}
			catch { return true; }
		}
	}
}
