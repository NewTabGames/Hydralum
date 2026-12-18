using UnityEngine;

namespace HydraMenu.ui
{
	public static class UIHelpers
	{
		public static void ApplyUIColor(float offset = 0f)
		{
			GUI.backgroundColor = GetGradientColor(offset);
		}

		public static Color GetGradientColor(float spatialOffset = 0f, float speed = 2.2f, float frequency = 0.02f)
		{
			if (Hydra.mainUI.GetConfigData()?.RgbMode ?? false)
			{
				float hue = Mathf.Repeat((Time.time * 0.35f) + (spatialOffset * 0.004f), 1f);
				return Color.HSVToRGB(hue, 1f, 1f);
			}

			var configHtmlColor = Hydra.mainUI.GetConfigData()?.ThemeColor;
			if (string.IsNullOrEmpty(configHtmlColor))
			{
				// Fallback to legacy primary color enum if empty
				return Styles.ColorValues.ContainsKey(Styles.primaryColor) ? Styles.ColorValues[Styles.primaryColor] : new Color(0.0f, 0.50f, 1f);
			}

			if (TryParseGradient(configHtmlColor, out var stops))
			{
				float wave = (Mathf.Sin((Time.time * speed) + (spatialOffset * frequency)) + 1f) * 0.5f;
				return SampleGradient(stops, wave);
			}

			if (ColorUtility.TryParseHtmlString(configHtmlColor, out var uiColor))
			{
				return uiColor;
			}
			if (!configHtmlColor.StartsWith("#") && ColorUtility.TryParseHtmlString("#" + configHtmlColor, out uiColor))
			{
				return uiColor;
			}

			return new Color(0.0f, 0.50f, 1f);
		}

		// Gradient values are parsed once and reused: GetGradientColor runs for every control, every frame.
		private static string _gradCacheKey;
		private static Color[] _gradCacheStops;

		/// <summary>Parses "grad:#a,#b[,#c...]" (two or more colors). False for anything else.</summary>
		public static bool TryParseGradient(string value, out Color[] stops)
		{
			stops = null;
			if (string.IsNullOrEmpty(value) || !value.StartsWith("grad:")) return false;
			if (value == _gradCacheKey) { stops = _gradCacheStops; return stops != null; }

			Color[] parsed = ParseGradientStops(value);
			_gradCacheKey = value;
			_gradCacheStops = parsed;
			stops = parsed;
			return parsed != null;
		}

		/// <summary>The colors of "grad:#a,#b[,#c...]", or null if it isn't a valid gradient. Not cached.</summary>
		public static Color[] ParseGradientStops(string value)
		{
			if (string.IsNullOrEmpty(value) || !value.StartsWith("grad:")) return null;
			var parts = value.Substring(5).Split(',');
			if (parts.Length < 2) return null;
			var stops = new Color[parts.Length];
			for (int i = 0; i < parts.Length; i++)
			{
				if (!ColorUtility.TryParseHtmlString(parts[i].Trim(), out stops[i])) return null;
			}
			return stops;
		}

		/// <summary>The color at t (0..1) along the stops, blending evenly between neighbours.</summary>
		public static Color SampleGradient(Color[] stops, float t)
		{
			if (stops == null || stops.Length == 0) return Color.white;
			if (stops.Length == 1) return stops[0];
			float scaled = Mathf.Clamp01(t) * (stops.Length - 1);
			int i = Mathf.Min((int)scaled, stops.Length - 2);
			return Color.Lerp(stops[i], stops[i + 1], scaled - i);
		}
	}
}
