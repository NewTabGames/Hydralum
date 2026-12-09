using System;
using UnityEngine;

namespace HydralumScripting;

// The contract MalumMenu uses (by reflection, so MalumMenu works without this DLL). Keep these names stable:
// MalumMenu looks up the type "HydralumScripting.ScriptingBridge" and these public static members.
public static class ScriptingBridge
{
    // Set by MalumMenu every frame: its Enable Scripting Console toggle, combined with its "show sub-windows"
    // rules (menu open or Keep Subwindows Open, not panicked).
    public static bool ConsoleVisible;

    // Set by MalumMenu (Time.frameCount) each time it writes ConsoleVisible. If MalumMenu stops updating it (its
    // menu was destroyed by panic, or its Update threw), the console hides itself instead of staying on screen.
    public static int LastSyncFrame = -1000;

    // The console window's screen rect (GUI coordinates) while it is shown, zero size while hidden. MalumMenu
    // treats clicks inside it like clicks on its own windows (no vent hops, teleports or zooming through it).
    public static Rect ConsoleRect;

    // Set by MalumMenu every frame from its Scripting tab > Settings.
    public static float Scale = 1f;    // 0.5 - 2.0
    public static float Opacity = 1f;  // 0.2 - 1.0

    internal static float SafeScale => float.IsNaN(Scale) ? 1f : Mathf.Clamp(Scale, 0.5f, 2f);
    internal static float SafeOpacity => float.IsNaN(Opacity) ? 1f : Mathf.Clamp(Opacity, 0.2f, 1f);

    public static string Version => ScriptingPlugin.Version;

    // Set once by MalumMenu: its theme colour at a horizontal offset (Malum's UIHelpers.GetGradientColor). Read on
    // every draw, so gradient and RGB themes animate here exactly like in Malum. Null = plain (untinted) look.
    public static Func<float, Color> ThemeColor;

    internal static Color Theme(float offset)
    {
        var f = ThemeColor;
        if (f == null) return Color.white;
        try { return f(offset); } catch { return Color.white; }
    }

    // Colour for headings: the theme colour, lifted if it's too dark to read; the default blue with no theme.
    internal static Color Accent
    {
        get
        {
            Color c = Theme(0f);
            if (c.r > 0.97f && c.g > 0.97f && c.b > 0.97f) return new Color(0.50f, 0.82f, 1f); // Malum's default theme
            float lum = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
            if (lum < 0.55f) c = Color.Lerp(c, Color.white, (0.55f - lum) / 0.55f * 0.7f);
            c.a = 1f;
            return c;
        }
    }

    // MalumMenu's panic: hide the console, stop every running script and stop typing, right away.
    public static void Panic()
    {
        ConsoleVisible = false;
        LastSyncFrame = -1000;
        ConsoleRect = default;
        try { ScriptingConsoleUI.OnPanic(); } catch { }
        try { ScriptEngine.StopAll(); } catch { }
    }

    // Visible only while MalumMenu keeps confirming it (allows for Update order between the two plugins).
    internal static bool ShouldShow => ConsoleVisible && Time.frameCount - LastSyncFrame <= 2;
}
