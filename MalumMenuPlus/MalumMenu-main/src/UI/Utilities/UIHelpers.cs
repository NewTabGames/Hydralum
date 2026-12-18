using UnityEngine;

namespace MalumMenu;

public static class UIHelpers
{
    public static void ApplyUIColor(float offset = 0f)
    {
        GUI.backgroundColor = GetGradientColor(offset);
    }

    // Pop-up windows are drawn with GUIUtility.ScaleAroundPivot using their top-left as the pivot, so
    // on screen they cover width*scale by height*scale from that corner. Mouse-over / click-through
    // checks must test against this scaled area, not the raw window rect.
    public static Rect ScaledWindowRect(Rect r, float scale)
    {
        return new Rect(r.x, r.y, r.width * scale, r.height * scale);
    }

    public static Color GetGradientColor(float spatialOffset = 0f, float speed = 2.2f, float frequency = 0.02f)
    {
        // RGB mode cycles the full hue spectrum in a continuous wave
        if (CheatToggles.rgbMode)
        {
            float hue = Mathf.Repeat((Time.time * 0.35f) + (spatialOffset * 0.004f), 1f);
            return Color.HSVToRGB(hue, 1f, 1f);
        }

        var configHtmlColor = MalumMenu.menuHtmlColor?.Value;
        if (string.IsNullOrEmpty(configHtmlColor))
        {
            return Color.white; // Default untinted IMGUI color
        }

        // Gradient theme: "grad:#AAAAAA,#BBBBBB[,#CCCCCC...]" — smooth continuous traveling wave
        if (TryParseGradient(configHtmlColor, out var stops))
        {
            // Smooth traveling wave: (sin(time * speed + spatialOffset * frequency) + 1) / 2
            float wave = (Mathf.Sin((Time.time * speed) + (spatialOffset * frequency)) + 1f) * 0.5f;
            return SampleGradient(stops, wave);
        }

        // Solid theme / custom color (html code, with or without a leading '#')
        if (ColorUtility.TryParseHtmlString(configHtmlColor, out var uiColor))
        {
            return uiColor;
        }
        if (!configHtmlColor.StartsWith("#") && ColorUtility.TryParseHtmlString("#" + configHtmlColor, out uiColor))
        {
            return uiColor;
        }

        return Color.white; // Default untinted IMGUI color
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
