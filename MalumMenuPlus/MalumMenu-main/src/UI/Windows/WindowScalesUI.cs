using UnityEngine;

namespace MalumMenu;

// Submenu (opened from Config > Menu > "Pop-up Window Scales") that lets you scale every pop-up
// window individually. Scales are stored in CheatToggles.WindowScales and saved to the profile.
public class WindowScalesUI : MonoBehaviour
{
    public static int windowHeight = 430;
    public static int windowWidth = 360;
    public static Rect windowRect;

    private Vector2 _scroll = Vector2.zero;

    // Display order + labels for the per-window scale sliders (keys match CheatToggles.WindowScales).
    private static readonly (string key, string label)[] Windows =
    {
        ("Console", "Console"),
        ("RPCConsole", "RPC Console"),
        ("Doors", "Doors"),
        ("Tasks", "Tasks"),
        ("Protect", "Protect Players"),
        ("ChatLog", "Chat Log"),
        ("Wardrobe", "Wardrobe Overlay"),
        ("WindowScales", "Pop-up Window Scales"),
        ("Keybinds", "Keybind Settings"),
        ("HostSettings", "Host Lobby Settings"),
        ("GameButtons", "Game Button Text"),
        ("MainMenu", "Main Menu"),
    };

    private void Start()
    {
        windowRect = new(
            Screen.width / 2f - windowWidth / 2f,
            Screen.height / 2f - windowHeight / 2f,
            windowWidth,
            windowHeight
        );
    }

    private void OnGUI()
    {
        // Malum's own skin copy: font sizes never leak to/from HydraMenu (see GUIStylePreset.UseMenuSkin).
        GUIStylePreset.UseMenuSkin();

        bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
        if (!CheatToggles.showWindowScales || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked) return;

        UIHelpers.ApplyUIColor();

        // This window can scale itself too (its own "Pop-up Window Scales" slider), same as every other pop-up.
        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("WindowScales");
        GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), windowRect.position);
        // Menu Opacity (Config tab) applies to the pop-up windows too.
        var prevOpacityColor = GUI.color;
        GUI.color = new Color(prevOpacityColor.r, prevOpacityColor.g, prevOpacityColor.b, prevOpacityColor.a * MenuUI.uiOpacity);
        // Solid backdrop (like the main menu): Unity's own window texture is see-through, so without it 100%
        // opacity still showed the game behind the window.
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = Color.white;
        GUI.Box(windowRect, GUIContent.none, MenuUI.MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;
        windowRect = GUI.Window((int)WindowId.WindowScalesUI, windowRect, (GUI.WindowFunction)DrawWindow, "Pop-up Window Scales");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void DrawWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showWindowScales = false;

            _scroll = GUILayout.BeginScrollView(_scroll, false, true);

            GUILayout.Label("Window Scale", GUIStylePreset.TabSubtitle);

            foreach (var (key, label) in Windows)
            {
                float cur = CheatToggles.GetWindowScale(key);
                GUILayout.Label($"{label}: {cur:F2}x");
                CheatToggles.WindowScales[key] = (float)System.Math.Round(
                    GUILayout.HorizontalSlider(cur, CheatToggles.MinWindowScale, CheatToggles.MaxWindowScale), 2);
            }

            GUILayout.Space(8);
            GUILayout.Label("Radar", GUIStylePreset.TabSubtitle);
            GUILayout.Label($"Size: {CheatToggles.radarSize}%");
            CheatToggles.radarSize = Mathf.RoundToInt(GUILayout.HorizontalSlider(CheatToggles.radarSize, 60f, 180f));
            GUILayout.Label($"Opacity: {CheatToggles.radarOpacity}%");
            CheatToggles.radarOpacity = Mathf.RoundToInt(GUILayout.HorizontalSlider(CheatToggles.radarOpacity, 30f, 100f));

            GUILayout.Space(8);
            GUILayout.Label("Replay Console", GUIStylePreset.TabSubtitle);
            GUILayout.Label($"Size: {CheatToggles.replaySize}%");
            CheatToggles.replaySize = Mathf.RoundToInt(GUILayout.HorizontalSlider(CheatToggles.replaySize, 60f, 180f));
            GUILayout.Label($"Opacity: {CheatToggles.replayOpacity}%");
            CheatToggles.replayOpacity = Mathf.RoundToInt(GUILayout.HorizontalSlider(CheatToggles.replayOpacity, 30f, 100f));

            GUILayout.Space(10);
            if (GUILayout.Button("Reset All to Default", GUIStylePreset.NormalButton))
            {
                foreach (var (key, _) in Windows) CheatToggles.WindowScales[key] = 1f;
                CheatToggles.radarSize = 100;
                CheatToggles.radarOpacity = 93;
                CheatToggles.replaySize = 100;
                CheatToggles.replayOpacity = 95;
            }

            GUILayout.EndScrollView();
        }
        catch { }

        GUI.DragWindow();
    }
}
