using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AmongUs.GameOptions;
using BepInEx;
using InnerNet;
using UnityEngine;

namespace MalumMenu;

// Host Lobby Settings: every lobby setting in one window, with no limits on the values. Edits wait until
// Apply, then go out the same way the game's own settings menu sends them (set the options, then
// LogicOptions.SyncOptions). Out-of-range values need No Options Limits, which is toggled at the top of the window.
// During a match only the settings update itself is sent (see SendOptions), and the map can't change.
// Settings can be saved by name and loaded back (loading fills in the edits; Apply sends them).
//
// The settings are read from the game into a row list at most every 3 seconds (and right after Apply/Load),
// never per frame: reading ~90 options through IL2CPP on every OnGUI pass made the game stutter.
public class HostSettingsUI : MonoBehaviour
{
    public static int windowHeight = 500;
    public static int windowWidth = 540;
    public static Rect windowRect;

    private Vector2 _scrollPosition = Vector2.zero;

    // ---- Rows -----------------------------------------------------------------------------------------------

    private enum Kind { Number, Bool, Map }

    private sealed class Row
    {
        public string Key;          // "F:<FloatOptionNames>", "I:<Int32OptionNames>", "B:<BoolOptionNames>", "M:MapId", "RC:<RoleTypes>", "RP:<RoleTypes>"
        public string Label;
        public Kind Kind;
        public bool IsInt;
        public float Step;
        public float Min = float.MinValue;
        public float Max = float.MaxValue;
        public float Current;
        public bool CurrentBool;
        public bool RoleSection;
    }

    private static readonly List<Row> _rows = new();
    private static readonly Dictionary<string, Row> _rowsByKey = new();
    private static float _nextRefresh;
    private static bool _hasOptions;
    private static bool _hideNSeek;
    private static bool _hasRoles;

    // Edits waiting for Apply
    private static readonly Dictionary<string, float> _pendingNumbers = new();
    private static readonly Dictionary<string, bool> _pendingBools = new();

    // Click-to-type (GUILayout.TextField crashes under IL2CPP, so keys are captured by hand)
    private static string _typingKey;          // a number row
    private static string _typingInput = "";
    private static bool _typingName;           // the preset name
    private static string _nameInput = "";

    private static string _status = "";
    private static float _statusUntil;

    // Saved presets (disk listing refreshed at most once a second)
    private static string PresetDir => Path.Combine(ConfigFolders.Malum, "LobbySettings");
    private static List<string> _presets = new();
    private static float _presetsUntil;

    private static float _lastErrorLog;

    // Delete needs a second click on the same ✕ within this many seconds
    private const float DeleteConfirmSeconds = 2f;
    private static string _deleteArmed;
    private static float _deleteArmedUntil;

    /// <summary>True while a value or the preset name is being typed, so the game's keyboard controls pause.</summary>
    public static bool IsTyping
    {
        get
        {
            if (_typingKey == null && !_typingName) return false;
            bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
            return CheatToggles.showHostSettings && (MenuUI.isGUIActive || keepOpen) && !MalumMenu.isPanicked;
        }
    }

    // Settings that aren't really lobby settings, or that break the lobby if changed here
    private static readonly HashSet<string> Hidden = new()
    {
        "Invalid", "IsDefaults", "Roles", "MaxImpostors", "MinPlayers", "MaxPlayers", "Tag",
        "ImpostorPlayerID", "RulePreset", "Keywords", "MapId",
    };

    // Role-specific settings go under Roles instead of Game
    private static readonly HashSet<string> RoleOptionNames = new()
    {
        "ShapeshifterCooldown", "ShapeshifterDuration", "ShapeshifterLeaveSkin", "ProtectionDurationSeconds",
        "GuardianAngelCooldown", "ImpostorsCanSeeProtect", "ScientistCooldown", "ScientistBatteryCharge",
        "EngineerCooldown", "EngineerInVentMaxTime", "PhantomCooldown", "PhantomDuration", "TrackerCooldown",
        "TrackerDuration", "TrackerDelay", "NoisemakerAlertDuration", "NoisemakerImpostorAlert",
        "ViperDissolveTime", "DetectiveSuspectLimit", "JudgeTaskRequirementPercentage", "SpiritGuideCooldownSeconds",
    };

    private static readonly Dictionary<string, string> Labels = new()
    {
        { "KillCooldown", "Kill Cooldown" },
        { "PlayerSpeedMod", "Player Speed" },
        { "ImpostorLightMod", "Impostor Vision" },
        { "CrewLightMod", "Crewmate Vision" },
        { "NumImpostors", "Impostors" },
        { "KillDistance", "Kill Distance (0-2)" },
        { "NumEmergencyMeetings", "Emergency Meetings" },
        { "EmergencyCooldown", "Emergency Cooldown" },
        { "NumCommonTasks", "Common Tasks" },
        { "NumShortTasks", "Short Tasks" },
        { "NumLongTasks", "Long Tasks" },
        { "TaskBarMode", "Task Bar Updates (0-2)" },
        { "ConfirmImpostor", "Confirm Ejects" },
        { "ProtectionDurationSeconds", "Protect Duration" },
        { "EngineerInVentMaxTime", "Engineer Max Time In Vent" },
        { "JudgeTaskRequirementPercentage", "Judge Task Requirement %" },
        { "SpiritGuideCooldownSeconds", "Spirit Guide Cooldown" },
    };

    private static readonly RoleTypes[] Roles =
    {
        RoleTypes.Engineer, RoleTypes.Scientist, RoleTypes.Noisemaker, RoleTypes.Tracker, RoleTypes.Detective,
        RoleTypes.GuardianAngel, RoleTypes.Judge, RoleTypes.SpiritGuide, RoleTypes.Shapeshifter, RoleTypes.Phantom,
        RoleTypes.Viper,
    };

    // The maps the lobby can pick. dlekS ehT (id 3) isn't one: the game only shows it as Skeld flipped for April Fools.
    private static readonly int[] MapIds = { 0, 1, 2, 4, 5 };
    private static string MapName(int id) => id switch
    {
        0 => "The Skeld",
        1 => "MIRA HQ",
        2 => "Polus",
        3 => "dlekS ehT",
        4 => "Airship",
        5 => "The Fungle",
        _ => $"Map {id}",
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
    public static void StopTyping()
    {
        _typingKey = null;
        _typingName = false;
    }

    private void OnGUI()
    {
        // Malum's own skin copy: font sizes never leak to/from HydraMenu (see GUIStylePreset.UseMenuSkin).
        GUIStylePreset.UseMenuSkin();

        bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
        if (!CheatToggles.showHostSettings || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked)
        {
            StopTyping();
            return;
        }

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("HostSettings");
        GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), windowRect.position);
        // Menu Opacity (Config tab) applies to the pop-up windows too.
        var prevOpacityColor = GUI.color;
        GUI.color = new Color(prevOpacityColor.r, prevOpacityColor.g, prevOpacityColor.b, prevOpacityColor.a * MenuUI.uiOpacity);
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = Color.white;
        GUI.Box(windowRect, GUIContent.none, MenuUI.MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;
        windowRect = GUI.Window((int)WindowId.HostSettingsUI, windowRect, (GUI.WindowFunction)HostSettingsWindow, "Host Lobby Settings");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void HostSettingsWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showHostSettings = false;

            if (_typingKey != null) CaptureNumber();
            else if (_typingName) CaptureName();

            // Rows only change on Layout, so a click never adds or removes controls part-way through an event
            if (Event.current.type == EventType.Layout && (Time.unscaledTime >= _nextRefresh || _rows.Count == 0))
                Refresh();

            if (!_hasOptions)
            {
                GUILayout.Label("Join or host a lobby to see its settings.");
                GUI.DragWindow();
                return;
            }

            bool canApply = Utils.isHost || Utils.isFreePlay;
            int changes = _pendingNumbers.Count + _pendingBools.Count;

            GUILayout.Label(canApply
                ? "<color=#888888>Apply \"No Options Limits\" to use odd values.</color>"
                : "<color=#ffcc55>You must be the host to change lobby settings.</color>", GUIStylePreset.Hint);

            CheatToggles.noOptionsLimits = GUILayout.Toggle(CheatToggles.noOptionsLimits, " No Options Limits");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(changes > 0 ? $"Apply ({changes} change{(changes == 1 ? "" : "s")})" : "Apply", GUIStylePreset.NormalButton, GUILayout.Height(24f)))
                Apply(canApply);
            if (GUILayout.Button("Discard", GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(24f)))
            {
                _pendingNumbers.Clear();
                _pendingBools.Clear();
                _typingKey = null;
            }
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_status) && Time.unscaledTime < _statusUntil)
                GUILayout.Label($"<size=11>{_status}</size>");

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, false, true);

            DrawPresets();

            GUILayout.Space(8f);
            GUILayout.Label("Game", GUIStylePreset.TabSubtitle);
            foreach (var row in _rows)
                if (!row.RoleSection) DrawRow(row);

            if (_hasRoles)
            {
                GUILayout.Space(8f);
                GUILayout.Label("Roles", GUIStylePreset.TabSubtitle);
                foreach (var row in _rows)
                    if (row.RoleSection) DrawRow(row);
            }

            GUILayout.EndScrollView();
        }
        catch (Exception e)
        {
            // Logged at most every 5 seconds so a broken frame can't flood the log
            if (Time.unscaledTime - _lastErrorLog > 5f)
            {
                _lastErrorLog = Time.unscaledTime;
                MalumMenu.Log?.LogWarning($"Host Lobby Settings: {e}");
            }
        }

        GUI.DragWindow();
    }

    // ---- Reading the settings -------------------------------------------------------------------------------

    private static void Refresh()
    {
        _nextRefresh = Time.unscaledTime + 3f;
        _rows.Clear();
        _rowsByKey.Clear();

        IGameOptions options = GameOptionsManager.Instance != null ? GameOptionsManager.Instance.CurrentGameOptions : null;
        _hasOptions = options != null && AmongUsClient.Instance != null && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.NotJoined;
        if (!_hasOptions)
        {
            _pendingNumbers.Clear();
            _pendingBools.Clear();
            _typingKey = null;
            return;
        }

        _hideNSeek = options.GameMode == GameModes.HideNSeek;

        AddRow(new Row { Key = MapKey, Label = "Map", Kind = Kind.Map, IsInt = true, Step = 1f, Current = options.MapId });
        AddOptionRows(options, roleOptions: false);

        _hasRoles = false;
        if (!_hideNSeek && options.RoleOptions != null)
        {
            foreach (var role in Roles)
            {
                int count, chance;
                try
                {
                    count = options.RoleOptions.GetNumPerGame(role);
                    chance = options.RoleOptions.GetChancePerGame(role);
                }
                catch { continue; }

                string roleName = Utils.GetRoleDisplayName(role);
                AddRow(new Row { Key = "RC:" + role, Label = $"{roleName} Count", Kind = Kind.Number, IsInt = true, Step = 1f, Current = count, RoleSection = true });
                AddRow(new Row { Key = "RP:" + role, Label = $"{roleName} Chance %", Kind = Kind.Number, IsInt = true, Step = 10f, Current = chance, RoleSection = true });
                _hasRoles = true;
            }
            AddOptionRows(options, roleOptions: true);
        }

        // Drop edits for settings this mode doesn't have
        foreach (var key in new List<string>(_pendingNumbers.Keys)) if (!_rowsByKey.ContainsKey(key)) _pendingNumbers.Remove(key);
        foreach (var key in new List<string>(_pendingBools.Keys)) if (!_rowsByKey.ContainsKey(key)) _pendingBools.Remove(key);
    }

    // Every setting the current mode has (TryGet* only succeeds for those)
    private static void AddOptionRows(IGameOptions options, bool roleOptions)
    {
        foreach (FloatOptionNames name in Enum.GetValues(typeof(FloatOptionNames)))
        {
            string n = name.ToString();
            if (Hidden.Contains(n) || RoleOptionNames.Contains(n) != roleOptions) continue;
            if (!options.TryGetFloat(name, out float current)) continue;

            var row = new Row { Key = "F:" + n, Label = Label(n), Kind = Kind.Number, Step = FloatStep(n), Current = current, RoleSection = roleOptions };
            // Kept in the normal range outside Hide and Seek, like No Options Limits does
            if (!_hideNSeek && name == FloatOptionNames.PlayerSpeedMod) { row.Min = 0.5f; row.Max = 3f; }
            AddRow(row);
        }

        foreach (Int32OptionNames name in Enum.GetValues(typeof(Int32OptionNames)))
        {
            string n = name.ToString();
            if (Hidden.Contains(n) || RoleOptionNames.Contains(n) != roleOptions) continue;
            if (!options.TryGetInt(name, out int current)) continue;

            var row = new Row { Key = "I:" + n, Label = Label(n), Kind = Kind.Number, IsInt = true, Step = IntStep(n), Current = current, RoleSection = roleOptions };
            if (!_hideNSeek && name == Int32OptionNames.NumImpostors) { row.Min = 1f; row.Max = 3f; }
            AddRow(row);
        }

        foreach (BoolOptionNames name in Enum.GetValues(typeof(BoolOptionNames)))
        {
            string n = name.ToString();
            if (Hidden.Contains(n) || RoleOptionNames.Contains(n) != roleOptions) continue;
            if (!options.TryGetBool(name, out bool current)) continue;

            AddRow(new Row { Key = "B:" + n, Label = Label(n), Kind = Kind.Bool, CurrentBool = current, RoleSection = roleOptions });
        }
    }

    private static void AddRow(Row row)
    {
        if (row.Min > float.MinValue || row.Max < float.MaxValue)
            row.Label += $" <size=10><color=#888888>({Format(row.Min, row.IsInt)}-{Format(row.Max, row.IsInt)})</color></size>";
        _rows.Add(row);
        _rowsByKey[row.Key] = row;
    }

    // ---- Drawing --------------------------------------------------------------------------------------------

    private static void DrawRow(Row row)
    {
        switch (row.Kind)
        {
            case Kind.Map: DrawMapRow(row); break;
            case Kind.Bool: DrawBoolRow(row); break;
            default: DrawNumberRow(row); break;
        }
    }

    private static void DrawMapRow(Row row)
    {
        int current = (int)row.Current;
        bool changed = _pendingNumbers.TryGetValue(row.Key, out float pending);
        int value = changed ? (int)pending : current;

        GUILayout.BeginHorizontal();
        GUILayout.Label(changed ? "<color=yellow>Map</color>" : "Map", GUILayout.Width(250f));
        if (GUILayout.Button("<", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(22f)))
            SetNumber(row, StepMap(value, -1));
        GUILayout.Label(MapName(value), GUILayout.Width(110f));
        if (GUILayout.Button(">", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(22f)))
            SetNumber(row, StepMap(value, 1));
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    private static int StepMap(int value, int direction)
    {
        int index = Array.IndexOf(MapIds, value);
        if (index < 0) return MapIds[0];
        return MapIds[(index + direction + MapIds.Length) % MapIds.Length];
    }

    private static void DrawNumberRow(Row row)
    {
        bool changed = _pendingNumbers.TryGetValue(row.Key, out float pending);
        float value = changed ? pending : row.Current;

        GUILayout.BeginHorizontal();
        GUILayout.Label(changed ? $"<color=yellow>{row.Label}</color>" : row.Label, GUILayout.Width(250f));

        if (GUILayout.Button("-", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(22f)))
            SetNumber(row, value - row.Step);

        string shown = _typingKey == row.Key ? $"<color=yellow>{_typingInput}_</color>" : Format(value, row.IsInt);
        if (GUILayout.Button(shown, GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(22f)))
        {
            bool wasThis = _typingKey == row.Key;
            CommitNumber();
            _typingName = false;
            if (!wasThis)
            {
                _typingKey = row.Key;
                _typingInput = "";
            }
        }

        if (GUILayout.Button("+", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(22f)))
            SetNumber(row, value + row.Step);

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    private static void DrawBoolRow(Row row)
    {
        bool changed = _pendingBools.TryGetValue(row.Key, out bool pending);
        bool value = changed ? pending : row.CurrentBool;
        bool now = GUILayout.Toggle(value, changed ? $" <color=yellow>{row.Label}</color>" : $" {row.Label}");
        if (now != value) SetBool(row, now);
    }

    private static void SetNumber(Row row, float value)
    {
        if (row.IsInt) value = Mathf.Round(value);
        value = Mathf.Clamp(value, row.Min, row.Max);
        value = (float)Math.Round(value, 4);   // keeps repeated +/- steps from drifting

        if (Mathf.Approximately(value, row.Current)) _pendingNumbers.Remove(row.Key);
        else _pendingNumbers[row.Key] = value;
    }

    private static void SetBool(Row row, bool value)
    {
        if (value == row.CurrentBool) _pendingBools.Remove(row.Key);
        else _pendingBools[row.Key] = value;
    }

    // ---- Presets --------------------------------------------------------------------------------------------

    private static void DrawPresets()
    {
        GUILayout.Label("Saved Settings", GUIStylePreset.TabSubtitle);

        GUILayout.BeginHorizontal();
        string nameLabel = _typingName
            ? $"<color=yellow>{(_nameInput.Length == 0 ? "Name..." : _nameInput)}_</color>"
            : (_nameInput.Length == 0 ? "Name: <i>click to type</i>" : $"Name: <b>{_nameInput}</b>");
        if (GUILayout.Button(nameLabel, GUIStylePreset.NormalButton, GUILayout.Height(22f)))
        {
            CommitNumber();
            _typingName = !_typingName;
        }
        if (GUILayout.Button("Save", GUIStylePreset.NormalButton, GUILayout.Width(70f), GUILayout.Height(22f)))
            SavePreset();
        GUILayout.EndHorizontal();
        GUILayout.Label("Saves:");

        if (Time.unscaledTime >= _presetsUntil && Event.current.type == EventType.Layout) RefreshPresets();
        if (_presets.Count == 0)
        {
            GUILayout.Label("<size=11><color=#888888>None saved yet.</color></size>");
            return;
        }

        foreach (var preset in _presets)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Load \"{preset}\"", GUIStylePreset.NormalButton, GUILayout.Height(22f)))
                LoadPreset(preset);
            bool armed = _deleteArmed == preset && Time.unscaledTime < _deleteArmedUntil;
            if (GUILayout.Button(armed ? "<color=#FF6B6B>✕?</color>" : "✕", GUIStylePreset.NormalButton, GUILayout.Width(34f), GUILayout.Height(22f)))
            {
                if (armed)
                {
                    try { File.Delete(PresetPath(preset)); } catch { }
                    SetStatus($"Deleted \"{preset}\".");
                    _deleteArmed = null;
                    _presetsUntil = 0f;
                }
                else
                {
                    _deleteArmed = preset;
                    _deleteArmedUntil = Time.unscaledTime + DeleteConfirmSeconds;
                    SetStatus($"Click ✕ again to delete \"{preset}\".");
                }
            }
            GUILayout.EndHorizontal();
        }
    }

    private static string PresetPath(string name) => Path.Combine(PresetDir, name + ".txt");

    private static void RefreshPresets()
    {
        _presetsUntil = Time.unscaledTime + 1f;
        var list = new List<string>();
        try
        {
            if (Directory.Exists(PresetDir))
                foreach (var file in Directory.GetFiles(PresetDir, "*.txt")) list.Add(Path.GetFileNameWithoutExtension(file));
        }
        catch { }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        _presets = list;
    }

    private static void SavePreset()
    {
        _typingName = false;
        string name = CustomThemeStore.Sanitize(_nameInput);
        if (name == null) { SetStatus("<color=#FF6B6B>Type a name first.</color>"); return; }
        if (_rows.Count == 0) { SetStatus("<color=#FF6B6B>Nothing to save.</color>"); return; }

        var text = new StringBuilder();
        foreach (var row in _rows)
        {
            if (row.Kind == Kind.Bool)
            {
                bool value = _pendingBools.TryGetValue(row.Key, out bool b) ? b : row.CurrentBool;
                text.Append(row.Key).Append('=').Append(value ? "true" : "false").Append('\n');
            }
            else
            {
                float value = _pendingNumbers.TryGetValue(row.Key, out float f) ? f : row.Current;
                text.Append(row.Key).Append('=').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
        }

        try
        {
            Directory.CreateDirectory(PresetDir);
            File.WriteAllText(PresetPath(name), text.ToString());
            SetStatus($"<color=#88ff88>Saved \"{name}\".</color>");
            _nameInput = "";
            _presetsUntil = 0f;
        }
        catch (Exception e)
        {
            SetStatus("<color=#FF6B6B>Couldn't save.</color>");
            MalumMenu.Log?.LogWarning($"Host Lobby Settings: saving \"{name}\" failed: {e.Message}");
        }
    }

    // Fills in the edits from a saved file. Settings this mode doesn't have are skipped.
    private static void LoadPreset(string name)
    {
        string[] lines;
        try { lines = File.ReadAllLines(PresetPath(name)); }
        catch { SetStatus("<color=#FF6B6B>Couldn't read that file.</color>"); return; }

        _pendingNumbers.Clear();
        _pendingBools.Clear();
        _typingKey = null;

        foreach (var line in lines)
        {
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim();
            string raw = line.Substring(eq + 1).Trim();
            if (!_rowsByKey.TryGetValue(key, out var row)) continue;

            if (row.Kind == Kind.Bool)
            {
                if (bool.TryParse(raw, out bool b)) SetBool(row, b);
            }
            else if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && !float.IsNaN(f) && !float.IsInfinity(f))
            {
                if (row.Kind == Kind.Map && Array.IndexOf(MapIds, (int)f) < 0) continue;
                SetNumber(row, f);
            }
        }

        int changes = _pendingNumbers.Count + _pendingBools.Count;
        SetStatus(changes == 0
            ? $"\"{name}\" matches the current settings."
            : $"<color=#88ff88>Loaded \"{name}\": {changes} change{(changes == 1 ? "" : "s")}. Press Apply to send them.</color>");
    }

    // ---- Typing ---------------------------------------------------------------------------------------------

    private static void CaptureNumber()
    {
        MenuUI.MarkTyping();
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown) return;

        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { CommitNumber(); e.Use(); return; }
        if (e.keyCode == KeyCode.Escape) { _typingKey = null; e.Use(); return; }
        if (e.keyCode == KeyCode.Backspace)
        {
            if (_typingInput.Length > 0) _typingInput = _typingInput.Substring(0, _typingInput.Length - 1);
            e.Use();
            return;
        }

        char c = e.character;
        bool allowed = (c >= '0' && c <= '9') || (c == '.' && !_typingInput.Contains('.')) || (c == '-' && _typingInput.Length == 0);
        if (allowed && _typingInput.Length < 12)
        {
            _typingInput += c;
            e.Use();
        }
    }

    private static void CommitNumber()
    {
        if (_typingKey == null) return;
        string key = _typingKey;
        _typingKey = null;

        if (_rowsByKey.TryGetValue(key, out var row)
            && float.TryParse(_typingInput, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed)
            && !float.IsNaN(typed) && !float.IsInfinity(typed))
        {
            SetNumber(row, typed);
        }
        _typingInput = "";
    }

    private static void CaptureName()
    {
        MenuUI.MarkTyping();
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown) return;

        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape) { _typingName = false; e.Use(); return; }
        if (e.keyCode == KeyCode.Backspace)
        {
            if (_nameInput.Length > 0) _nameInput = _nameInput.Substring(0, _nameInput.Length - 1);
            e.Use();
            return;
        }

        char c = e.character;
        if (c != '\0' && !char.IsControl(c) && _nameInput.Length < 24)
        {
            _nameInput += c;
            e.Use();
        }
    }

    // ---- Apply ----------------------------------------------------------------------------------------------

    private static void Apply(bool canApply)
    {
        CommitNumber();
        if (!canApply) { SetStatus("<color=#FF6B6B>Only the host can change lobby settings.</color>"); return; }

        // The map is already loaded: a different one in the settings mid-match would only confuse the game
        bool midGame = IsMidGame;
        if (midGame) _pendingNumbers.Remove(MapKey);

        int changes = _pendingNumbers.Count + _pendingBools.Count;
        if (changes == 0) { SetStatus(midGame ? "Nothing to apply. The map can't change mid-game." : "Nothing to apply."); return; }

        IGameOptions options = GameOptionsManager.Instance != null ? GameOptionsManager.Instance.CurrentGameOptions : null;
        if (options == null) { SetStatus("<color=#FF6B6B>No lobby settings to change.</color>"); return; }

        try
        {
            var roleRates = new Dictionary<RoleTypes, (int? count, int? chance)>();

            foreach (var pair in _pendingNumbers)
            {
                int split = pair.Key.IndexOf(':');
                string kind = pair.Key.Substring(0, split);
                string name = pair.Key.Substring(split + 1);

                switch (kind)
                {
                    case "F":
                        if (Enum.TryParse(name, out FloatOptionNames f)) options.SetFloat(f, pair.Value);
                        break;
                    case "I":
                        if (Enum.TryParse(name, out Int32OptionNames i)) options.SetInt(i, (int)pair.Value);
                        break;
                    case "M":
                        if (Array.IndexOf(MapIds, (int)pair.Value) >= 0) options.SetByte(ByteOptionNames.MapId, (byte)pair.Value);
                        break;
                    case "RC":
                    case "RP":
                        if (!Enum.TryParse(name, out RoleTypes role)) break;
                        roleRates.TryGetValue(role, out var rate);
                        if (kind == "RC") rate.count = (int)pair.Value;
                        else rate.chance = (int)pair.Value;
                        roleRates[role] = rate;
                        break;
                }
            }

            foreach (var pair in _pendingBools)
            {
                if (Enum.TryParse(pair.Key.Substring(2), out BoolOptionNames b)) options.SetBool(b, pair.Value);
            }

            if (options.RoleOptions != null)
            {
                foreach (var pair in roleRates)
                {
                    try
                    {
                        int count = pair.Value.count ?? options.RoleOptions.GetNumPerGame(pair.Key);
                        int chance = pair.Value.chance ?? options.RoleOptions.GetChancePerGame(pair.Key);
                        options.RoleOptions.SetRoleRate(pair.Key, count, chance);
                    }
                    catch { }
                }
            }

            GameOptionsManager.Instance.CurrentGameOptions = options;
            SendOptions(options, midGame);

            _pendingNumbers.Clear();
            _pendingBools.Clear();
            _nextRefresh = 0f;   // re-read on the next Layout so the rows show what the game now has
            SetStatus($"<color=#88ff88>Applied {changes} change{(changes == 1 ? "" : "s")}.</color>");
        }
        catch (Exception e)
        {
            SetStatus("<color=#FF6B6B>Applying failed. The details are in the BepInEx log.</color>");
            MalumMenu.Log?.LogWarning($"Host Lobby Settings: apply failed: {e}");
        }
    }

    private const string MapKey = "M:MapId";

    private static bool IsMidGame => !Utils.isFreePlay && AmongUsClient.Instance != null
        && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started;

    // SyncOptions marks the settings to be sent to everyone and also sends the server a SyncSettings message. The game only
    // ever sends that one from the lobby, so during a match it's left out: the players only need the update.
    private static void SendOptions(IGameOptions options, bool midGame)
    {
        var logic = GameManager.Instance != null ? GameManager.Instance.LogicOptions : null;
        if (logic == null) return;

        if (midGame) logic.SetGameOptions(options);
        else logic.SyncOptions();
    }

    // ---- Helpers --------------------------------------------------------------------------------------------

    private static string Label(string name)
    {
        if (Labels.TryGetValue(name, out var label)) return label;
        return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
    }

    private static float FloatStep(string name)
    {
        if (name.Contains("LightMod") || name.Contains("FlashlightSize") || name == "PlayerSpeedMod" || name == "SeekerFinalSpeed") return 0.25f;
        if (name.Contains("Percentage")) return 5f;
        if (name.Contains("Cooldown") || name.Contains("Duration") || name.Contains("Time") || name.Contains("Delay")) return 2.5f;
        return 1f;
    }

    private static float IntStep(string name)
    {
        if (name == "DiscussionTime" || name == "VotingTime" || name == "EmergencyCooldown") return 5f;
        return 1f;
    }

    private static string Format(float value, bool isInt)
    {
        return isInt ? ((int)value).ToString(CultureInfo.InvariantCulture) : value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static void SetStatus(string msg)
    {
        _status = msg;
        _statusUntil = Time.unscaledTime + 5f;
    }
}
