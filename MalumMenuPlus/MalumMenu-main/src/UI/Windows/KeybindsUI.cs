using UnityEngine;

namespace MalumMenu;

// Submenu (opened from Config > Menu > "Keybind Settings") for assigning hotkeys to specific
// features. Keys are stored in CheatToggles.Keybinds (applied by KeybindListener) and are saved to
// the profile alongside their toggles, so they persist with the config like everything else.
public class KeybindsUI : MonoBehaviour
{
    public static int windowHeight = 430;
    public static int windowWidth = 460;
    public static Rect windowRect;

    // The toggle field currently listening for a key press (null = not binding).
    private static string _listeningFor;

    // True while waiting for the user to press a key to bind — KeybindListener pauses hotkeys then.
    public static bool IsCapturing => _listeningFor != null;

    // Feature -> label. The field name must match a bool in CheatToggles (KeybindListener toggles it).
    private static readonly (string field, string label)[] Binds =
    {
        ("replay", "Replay Console"),
        ("showConsole", "Console"),
        ("showDoorsMenu", "Doors Menu"),
        ("showTasksMenu", "Task Menu"),
        ("sabotageAllNoDoors", "Sabotage All"),
        ("fixSabotage", "Fix Sabotages"),
        ("switchMenu", "Switch Menu"),
        ("streamerMode", "Streamer Mode"),
        ("openHydraPlayers", "Hydra: Players Tab"),
        ("openHydraHost", "Hydra: Host Tab"),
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

    // Also called by PopupWindows while the window is closed
    public static void StopListening() => _listeningFor = null;

    private void OnGUI()
    {
        // Malum's own skin copy: font sizes never leak to/from HydraMenu (see GUIStylePreset.UseMenuSkin).
        GUIStylePreset.UseMenuSkin();

        bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
        if (!CheatToggles.showKeybindSettings || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked)
        {
            // Window hidden mid-capture: stop listening, or IsCapturing stays true and every hotkey stays dead.
            StopListening();
            return;
        }

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("Keybinds");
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
        windowRect = GUI.Window((int)WindowId.KeybindsUI, windowRect, (GUI.WindowFunction)DrawWindow, "Keybind Settings");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void DrawWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showKeybindSettings = false;

            // Capture the next key press for the row being rebound. Escape cancels; a bare modifier keeps
            // listening so combos like Ctrl+F are recorded when the real key finally lands.
            if (_listeningFor != null && Event.current.isKey && Event.current.type == EventType.KeyDown && Event.current.keyCode != KeyCode.None)
            {
                var kc = Event.current.keyCode;
                if (kc == KeyCode.Escape)
                {
                    _listeningFor = null;
                }
                else if (!IsModifierKey(kc))
                {
                    var mods = CheatToggles.KeyModifier.None;
                    if (Event.current.control || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) mods |= CheatToggles.KeyModifier.Ctrl;
                    if (Event.current.alt || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) mods |= CheatToggles.KeyModifier.Alt;
                    if (Event.current.shift || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) mods |= CheatToggles.KeyModifier.Shift;

                    CheatToggles.Keybinds[_listeningFor] = kc;
                    CheatToggles.KeybindMods[_listeningFor] = mods;
                    KeybindListener.IgnoreKeyUntilRelease(kc);
                    _listeningFor = null;
                }
                // else: only a modifier is held so far — wait for the actual key
            }

            GUILayout.Label("Feature Hotkeys", GUIStylePreset.TabSubtitle);
            GUILayout.Label("Hold Ctrl / Alt / Shift while pressing a key to bind a combo.", GUIStylePreset.Hint);
            GUILayout.Space(4);

            foreach (var (field, label) in Binds)
            {
                CheatToggles.Keybinds.TryGetValue(field, out var key);
                CheatToggles.KeybindMods.TryGetValue(field, out var mods);

                GUILayout.BeginHorizontal();

                GUILayout.Label(label, GUILayout.Width(225f));

                bool listening = _listeningFor == field;
                string btnText = listening ? "<color=yellow>Press keys...</color>" : $"<b>{FormatBind(key, mods)}</b>";
                if (GUILayout.Button(btnText, GUIStylePreset.NormalButton, GUILayout.Width(140f), GUILayout.Height(22f)))
                {
                    _listeningFor = listening ? null : field;
                }

                GUI.enabled = key != KeyCode.None;
                if (GUILayout.Button("Clear", GUIStylePreset.NormalButton, GUILayout.Width(55f), GUILayout.Height(22f)))
                {
                    CheatToggles.Keybinds[field] = KeyCode.None;
                    CheatToggles.KeybindMods[field] = CheatToggles.KeyModifier.None;
                    if (_listeningFor == field) _listeningFor = null;
                }
                GUI.enabled = true;

                GUILayout.EndHorizontal();
            }
        }
        catch { }

        GUI.DragWindow();
    }

    // "None", "F", or a combo like "Ctrl+Shift+F" for display on the bind button.
    private static string FormatBind(KeyCode key, CheatToggles.KeyModifier mods)
    {
        if (key == KeyCode.None) return "None";
        return CheatToggles.ModifierPrefix(mods) + key;
    }

    // Modifier keys are never bound as the main key; holding one just adds to the combo.
    private static bool IsModifierKey(KeyCode k) =>
        k is KeyCode.LeftControl or KeyCode.RightControl
          or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.AltGr
          or KeyCode.LeftShift or KeyCode.RightShift
          or KeyCode.LeftCommand or KeyCode.RightCommand
          or KeyCode.LeftWindows or KeyCode.RightWindows;
}
