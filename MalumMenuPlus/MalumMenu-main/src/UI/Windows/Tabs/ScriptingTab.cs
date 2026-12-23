using UnityEngine;

namespace MalumMenu;

// Only listed when the optional HydralumScripting.dll add-on is installed (see ScriptingAddon / MenuUI).
public class ScriptingTab : ITab
{
    public string name => "Scripting";

    public void Draw()
    {
        bool show = GUILayout.Toggle(CheatToggles.showScriptingConsole, " Enable Scripting Console");
        if (show != CheatToggles.showScriptingConsole)
        {
            CheatToggles.showScriptingConsole = show;
            ScriptingAddon.OpenedByKey = false; // opened from here: follows the menu like the other pop-ups
        }

        GUILayout.Space(8);
        GUILayout.Label("Settings", GUIStylePreset.TabSubtitle);

        // Scale and opacity of the console window (saved in MalumMenu's config, like the menu's own).
        float scale = MalumMenu.scriptingScale.Value;
        GUILayout.Label($"Scale: {scale:F2}x");
        float newScale = Mathf.Round(GUILayout.HorizontalSlider(scale, 0.5f, 2f) * 20f) / 20f;
        if (Mathf.Abs(newScale - scale) > 0.001f) MalumMenu.scriptingScale.Value = newScale;

        float opacity = MalumMenu.scriptingOpacity.Value;
        GUILayout.Label($"Opacity: {opacity * 100f:F0}%");
        float newOpacity = Mathf.Round(GUILayout.HorizontalSlider(opacity, 0.2f, 1f) * 100f) / 100f;
        if (Mathf.Abs(newOpacity - opacity) > 0.001f) MalumMenu.scriptingOpacity.Value = newOpacity;

        GUILayout.Space(4);
        ScriptingAddon.DrawKeybindButton();
    }
}

// Finds the optional HydralumScripting.dll add-on by reflection, so MalumMenu needs no reference to it and works
// unchanged without it. The add-on's contract is the static class HydralumScripting.ScriptingBridge.
public static class ScriptingAddon
{
    private static System.Type _bridge;
    private static System.Reflection.FieldInfo _visibleField, _syncFrameField, _rectField, _scaleField, _opacityField;
    private static System.Reflection.MethodInfo _panicMethod;
    private static float _nextSearch;

    // Plugins load one after another, so the add-on may appear after MalumMenu starts: keep looking (cheaply,
    // every few seconds) until it's found.
    public static bool Available
    {
        get
        {
            if (_bridge != null) return true;
            if (Time.realtimeSinceStartup < _nextSearch) return false;
            _nextSearch = Time.realtimeSinceStartup + 5f;

            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != "HydralumScripting") continue;
                var type = asm.GetType("HydralumScripting.ScriptingBridge");
                if (type == null) continue;
                _bridge = type;
                var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
                _visibleField = type.GetField("ConsoleVisible", flags);
                _syncFrameField = type.GetField("LastSyncFrame", flags);
                _rectField = type.GetField("ConsoleRect", flags);
                _scaleField = type.GetField("Scale", flags);
                _opacityField = type.GetField("Opacity", flags);
                _panicMethod = type.GetMethod("Panic", flags);

                // The console's window and buttons use Malum's theme (solid, gradient or RGB), read live.
                try
                {
                    type.GetField("ThemeColor", flags)?.SetValue(null,
                        new System.Func<float, Color>(offset => UIHelpers.GetGradientColor(offset)));
                }
                catch { }
                return true;
            }
            return false;
        }
    }

    public static string Version
    {
        get
        {
            try { return _bridge?.GetProperty("Version")?.GetValue(null) as string ?? "?"; }
            catch { return "?"; }
        }
    }

    // True while the console was opened with its keybind: then it stays up even with the menu closed, until the
    // key is pressed again (or Enable Scripting Console is switched off).
    public static bool OpenedByKey;

    // Called every frame from MenuUI.Update: the console window follows the same show rules as Malum's other
    // pop-up windows (toggle on, and the menu open or Keep Subwindows Open, and not panicked) - or its keybind.
    public static void Sync()
    {
        KeyCaptureWatchdog();
        if (!Available || _visibleField == null) return;
        if (!CheatToggles.showScriptingConsole) OpenedByKey = false;
        try
        {
            _visibleField.SetValue(null, IsShown);
            _syncFrameField?.SetValue(null, Time.frameCount); // the console hides itself if this stops arriving
            _scaleField?.SetValue(null, Mathf.Clamp(MalumMenu.scriptingScale?.Value ?? 1f, 0.5f, 2f));
            _opacityField?.SetValue(null, Mathf.Clamp(MalumMenu.scriptingOpacity?.Value ?? 1f, 0.2f, 1f));
        }
        catch { }
    }

    private static bool IsShown
    {
        get
        {
            bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
            return CheatToggles.showScriptingConsole && !MalumMenu.isPanicked && (MenuUI.isGUIActive || keepOpen || OpenedByKey);
        }
    }

    // ---- Open/close keybind (Scripting tab > Settings). It only shows/hides the window, never runs code. ----

    private static bool _capturing;
    private static int _captureDrawnFrame;
    private static float _ignoreKeyUntil;
    private static string _keyError;
    private static float _keyErrorUntil;

    private static KeyCode ConsoleKey
    {
        get
        {
            var name = MalumMenu.scriptingKeybind?.Value;
            if (string.IsNullOrEmpty(name) || name == "None") return KeyCode.None;
            return System.Enum.TryParse(name, true, out KeyCode k) ? k : KeyCode.None;
        }
    }

    private static void SetCapturing(bool on)
    {
        _capturing = on;
        if (on) _captureDrawnFrame = Time.frameCount;
        // Same flag Malum's Menu Keybind button uses: both menus' keys and every hotkey stay quiet meanwhile.
        MenuUI.SetMenuKeyCapture(MenuUI.MalumKeyCaptureDataKey, on);
    }

    // The tab stopped drawing (menu closed, other tab) while waiting for a key: stop waiting.
    private static void KeyCaptureWatchdog()
    {
        if (_capturing && Time.frameCount - _captureDrawnFrame > 3) SetCapturing(false);
    }

    public static void DrawKeybindButton()
    {
        GUILayout.Label("Open / Close Keybind:");
        var key = ConsoleKey;
        string text = _capturing ? "<color=yellow>Press any key... (Esc to cancel)</color>" : $"Key: <b>{(key == KeyCode.None ? "None" : key.ToString())}</b>";

        GUILayout.BeginHorizontal();
        if (GUILayout.Button(text, GUIStylePreset.NormalButton, GUILayout.Height(24))) SetCapturing(!_capturing);
        GUI.enabled = key != KeyCode.None && !_capturing;
        if (GUILayout.Button("Clear", GUIStylePreset.NormalButton, GUILayout.Width(60f), GUILayout.Height(24)))
            MalumMenu.scriptingKeybind.Value = "None";
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        if (_capturing)
        {
            _captureDrawnFrame = Time.frameCount;
            var e = Event.current;
            if (e.isKey && e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                string malumKey = string.IsNullOrEmpty(MalumMenu.menuKeybind.Value) ? "Delete" : MalumMenu.menuKeybind.Value;
                if (e.keyCode == KeyCode.Escape)
                {
                    SetCapturing(false);
                }
                else if (string.Equals(e.keyCode.ToString(), malumKey, System.StringComparison.OrdinalIgnoreCase)
                         || string.Equals(e.keyCode.ToString(), MenuUI.HydraKeyName, System.StringComparison.OrdinalIgnoreCase))
                {
                    _keyError = $"{e.keyCode} already opens a menu - pick another";
                    _keyErrorUntil = Time.realtimeSinceStartup + 4f;
                    SetCapturing(false);
                }
                else
                {
                    MalumMenu.scriptingKeybind.Value = e.keyCode.ToString();
                    _ignoreKeyUntil = Time.realtimeSinceStartup + 0.4f; // the press that set it isn't a toggle
                    SetCapturing(false);
                }
                e.Use();
            }
        }

        if (!string.IsNullOrEmpty(_keyError) && Time.realtimeSinceStartup < _keyErrorUntil)
            GUILayout.Label($"<color=#ff6666>{_keyError}</color>", GUIStylePreset.Hint);
    }

    // Called from KeybindListener.Update, after its checks (not while a keybind button waits for a key, not while
    // typing in the code editor or the chat, not after panic).
    public static void HandleKeybind()
    {
        if (_capturing || Time.realtimeSinceStartup < _ignoreKeyUntil || !Available) return;
        var key = ConsoleKey;
        if (key == KeyCode.None || !Input.GetKeyDown(key) || MenuUI.IsBeingTyped(key)) return;

        if (IsShown)
        {
            CheatToggles.showScriptingConsole = false;
            OpenedByKey = false;
        }
        else
        {
            CheatToggles.showScriptingConsole = true;
            OpenedByKey = true;
        }
    }

    // Panic: hide the console and stop every running script right away (MalumMenu's menu, which calls Sync, is
    // about to be destroyed).
    public static void Panic()
    {
        if (_bridge == null) return;
        try
        {
            if (_panicMethod != null) _panicMethod.Invoke(null, null);
            else _visibleField?.SetValue(null, false);
        }
        catch { }
    }

    // Whether a screen point (GUI coordinates) is over the open console window, so world clicks there are ignored.
    public static bool ConsoleContains(Vector2 guiPoint)
    {
        if (_bridge == null || _rectField == null) return false;
        try { return _rectField.GetValue(null) is Rect r && r.width > 0f && r.Contains(guiPoint); }
        catch { return false; }
    }
}
