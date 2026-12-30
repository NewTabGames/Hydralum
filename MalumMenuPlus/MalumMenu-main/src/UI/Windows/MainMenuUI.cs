using System;
using UnityEngine;

namespace MalumMenu;

// Pop-up window for MainMenuLook
public class MainMenuUI : MonoBehaviour
{
    public static int windowHeight = 520;
    public static int windowWidth = 450;
    public static Rect windowRect;

    private const int MaxWord = 16, Columns = 3, Color = 100;

    private Vector2 _scroll = Vector2.zero;
    private static float _lastErrorLog;

    // Click-to-type: a button's number, or Color
    private static int _typing = -1;
    private static string _input = "";
    private static bool _badColor, _shownBadColor;

    /// <summary>True while something is being typed, so the game's keyboard controls pause.</summary>
    public static bool IsTyping => _typing >= 0 && IsOpen;

    private static bool IsOpen => CheatToggles.showMainMenuLook && (MenuUI.isGUIActive || (MalumMenu.menuKeepSubwindowsOpen?.Value ?? false)) && !MalumMenu.isPanicked;

    private void Start()
    {
        windowRect = new(
            Screen.width / 2f - windowWidth / 2f,
            Screen.height / 2f - windowHeight / 2f,
            windowWidth,
            windowHeight
        );
    }

    // Keeps what was typed. Also called by PopupWindows while the window is closed.
    public static void StopTyping()
    {
        if (_typing < 0) return;
        if (_typing != Color) MainMenuLook.SetWord(_typing, _input);
        else
        {
            string text = _input.Trim();
            _badColor = text.Length > 0 && !MainMenuLook.TryColor(text, out _);
            if (!_badColor) MainMenuLook.ButtonColor = text;
        }
        _typing = -1;
    }

    private static void Type(int what, string from)
    {
        bool wasThis = _typing == what;
        StopTyping();
        if (wasThis) return;
        _typing = what;
        _input = from;
    }

    private void OnGUI()
    {
        // Malum's own skin copy: font sizes never leak to/from HydraMenu (see GUIStylePreset.UseMenuSkin).
        GUIStylePreset.UseMenuSkin();

        if (!IsOpen)
        {
            StopTyping();
            return;
        }

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("MainMenu");
        GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), windowRect.position);
        // Menu Opacity (Config tab) applies to the pop-up windows too.
        var prevOpacityColor = GUI.color;
        GUI.color = new Color(prevOpacityColor.r, prevOpacityColor.g, prevOpacityColor.b, prevOpacityColor.a * MenuUI.uiOpacity);
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = UnityEngine.Color.white;
        GUI.Box(windowRect, GUIContent.none, MenuUI.MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;
        windowRect = GUI.Window((int)WindowId.MainMenuUI, windowRect, (GUI.WindowFunction)MainMenuWindow, "Main Menu");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void MainMenuWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showMainMenuLook = false;
            if (_typing >= 0) Capture();
            if (Event.current.type == EventType.Layout) Refresh();

            _scroll = GUILayout.BeginScrollView(_scroll, false, true);

            GUILayout.BeginHorizontal();
            MainMenuLook.CleanLook = GUILayout.Toggle(MainMenuLook.CleanLook, " Clean Look");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Reset All", GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(22f)))
            {
                _typing = -1;
                _badColor = false;
                MainMenuLook.ResetAll();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Button Color", GUIStylePreset.TabSubtitle);
            DrawColors();

            GUILayout.Space(8f);
            GUILayout.Label("Button Font", GUIStylePreset.TabSubtitle);
            DrawGrid(_fonts, MainMenuLook.ButtonFont, MenuFonts.Name, _setFont);
            Problem(_fontProblem);

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Button Text", GUIStylePreset.TabSubtitle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Clear All", GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(22f)))
            {
                if (_typing != Color) _typing = -1;
                MainMenuLook.ClearWords();
            }
            GUILayout.EndHorizontal();
            for (int i = 0; i < MainMenuLook.Buttons.Length; i++)
                DrawTyped(i, MainMenuLook.Buttons[i], MainMenuLook.Word(i), MainMenuLook.Buttons[i]);

            GUILayout.Space(8f);
            MainMenuLook.Crewmates = GUILayout.Toggle(MainMenuLook.Crewmates, " Floating Crewmates");
            Slide("Amount", MainMenuLook.CrewAmount, 1f, "0");
            Slide("Size", MainMenuLook.CrewSize, 0.05f, "0.00x");
            Slide("Speed", MainMenuLook.CrewSpeed, 0.1f, "0.0x");

            GUILayout.Space(8f);
            MainMenuLook.Stars = GUILayout.Toggle(MainMenuLook.Stars, " Stars");
            Slide("Amount", MainMenuLook.StarAmount, 50f, "0");

            GUILayout.Space(8f);
            PictureTitle("Background Picture", MainMenuLook.BackgroundPlace);
            DrawGrid(_pictures, MainMenuLook.Background, PictureName, _setBackground);
            Problem(_backgroundProblem);
            Slides(MainMenuLook.BackgroundPlace);

            GUILayout.Space(8f);
            PictureTitle("Profile Picture", MainMenuLook.ProfilePlace);
            DrawGrid(_pictures, MainMenuLook.ProfilePicture, PictureName, _setProfile);
            Problem(_profileProblem);
            Slides(MainMenuLook.ProfilePlace);

            GUILayout.Space(8f);
            if (GUILayout.Button("Open Images Folder", GUIStylePreset.NormalButton, GUILayout.Width(RowWidth), GUILayout.Height(24f)))
                Pictures.OpenFolder();

            GUILayout.EndScrollView();
        }
        catch (Exception e)
        {
            // Logged at most every 5 seconds so a broken frame can't flood the log
            if (Time.unscaledTime - _lastErrorLog > 5f)
            {
                _lastErrorLog = Time.unscaledTime;
                MalumMenu.Log?.LogWarning($"Main Menu window: {e}");
            }
        }
        GUI.DragWindow();
    }

    // Only changes on Layout, so a click never adds or removes anything part-way through an event
    private static string[] _fonts = { "" }, _pictures = { "" };
    private static string _fontProblem, _backgroundProblem, _profileProblem;

    private static void Refresh()
    {
        MenuFonts.RefreshFiles();
        _fonts = MenuFonts.All();
        string[] files = Pictures.RefreshFiles();
        if (_pictures.Length != files.Length + 1 || !_pictures.AsSpan(1).SequenceEqual(files))
        {
            _pictures = new string[files.Length + 1];
            _pictures[0] = "";
            files.CopyTo(_pictures, 1);
        }
        _fontProblem = MainMenuLook.FontProblem;
        _backgroundProblem = MainMenuLook.BackgroundProblem;
        _profileProblem = MainMenuLook.ProfileProblem;
        _shownBadColor = _badColor;
    }

    private static float RowWidth => windowWidth - 60f;

    private static readonly Action<string> _setFont = f => MainMenuLook.ButtonFont = f, _setBackground = f => MainMenuLook.Background = f,
        _setProfile = f => MainMenuLook.ProfilePicture = f;

    private static void DrawGrid(string[] all, string chosen, Func<string, string> name, Action<string> choose)
    {
        float width = (windowWidth - 66f) / Columns;
        for (int i = 0; i < all.Length; i += Columns)
        {
            GUILayout.BeginHorizontal();
            for (int c = i; c < i + Columns && c < all.Length; c++)
            {
                string shown = name(all[c]);
                if (GUILayout.Button(chosen == all[c] ? $"<color=yellow>{shown}</color>" : shown, GUIStylePreset.NormalButton, GUILayout.Width(width), GUILayout.Height(24f)))
                    choose(all[c]);
            }
            GUILayout.EndHorizontal();
        }
    }

    private static string PictureName(string file)
    {
        if (file.Length == 0) return "None";
        string name = System.IO.Path.GetFileNameWithoutExtension(file);
        return name.Length > 15 ? name.Substring(0, 14) + "..." : name;
    }

    private static void Problem(string problem)
    {
        if (problem != null) GUILayout.Label($"<color=#FF6B6B>{problem}</color>");
    }

    private static readonly (string Name, string Hex)[] Colors =
    {
        ("Normal", ""), ("Red", "#F0323C"), ("Orange", "#FF8A1E"), ("Yellow", "#FFD633"), ("Green", "#3CDC50"),
        ("Blue", "#328CFF"), ("Purple", "#9650FF"), ("Pink", "#FF6EC8"), ("White", "#F0F0F0"), ("Black", "#262626"),
    };

    private const int ColorColumns = 5;

    private static void DrawColors()
    {
        float width = (windowWidth - 74f) / ColorColumns;
        for (int i = 0; i < Colors.Length; i += ColorColumns)
        {
            GUILayout.BeginHorizontal();
            for (int c = i; c < i + ColorColumns; c++)
            {
                var (name, hex) = Colors[c];
                if (!GUILayout.Button(MainMenuLook.ButtonColor == hex ? $"<color=yellow>{name}</color>" : name, GUIStylePreset.NormalButton, GUILayout.Width(width), GUILayout.Height(24f))) continue;
                if (_typing == Color) _typing = -1;
                _badColor = false;
                MainMenuLook.ButtonColor = hex;
            }
            GUILayout.EndHorizontal();
        }
        DrawTyped(Color, "Your Own", MainMenuLook.ButtonColor, "#FF8800");
        if (_shownBadColor) Problem("That isn't a color. Type one like #FF8800.");
    }

    private static readonly GUIContent Longest = new("My Account");

    private static void DrawTyped(int what, string name, string value, string empty)
    {
        float names = Mathf.Clamp(GUI.skin.label.CalcSize(Longest).x + 8f, 100f, 190f);
        GUILayout.BeginHorizontal();
        GUILayout.Label(name, GUILayout.Width(names));
        string shown = _typing == what ? $"<color=yellow>{NoTags(_input)}_</color>" : value.Length > 0 ? NoTags(value) : $"<color=#888888>{empty}</color>";
        if (GUILayout.Button(shown, GUIStylePreset.NormalButton, GUILayout.Width(windowWidth - 66f - names), GUILayout.Height(22f))) Type(what, value);
        GUILayout.EndHorizontal();
    }

    private static void Slide(string name, MainMenuLook.Amount amount, float step, string format)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{name}: {amount.Value.ToString(format, System.Globalization.CultureInfo.InvariantCulture)}", GUILayout.Width(140f));
        float now = GUILayout.HorizontalSlider(amount.Value, amount.Min, amount.Max, GUILayout.Width(RowWidth - 150f));
        GUILayout.EndHorizontal();
        // Only when it's moved, so one that's set in the file isn't rounded by looking at it
        if (now != amount.Value) amount.Value = Mathf.Clamp(Mathf.Round(now / step) * step, amount.Min, amount.Max) + 0f;      // + 0: no "-0%"
    }

    private static void PictureTitle(string name, MainMenuLook.Placing place)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(name, GUIStylePreset.TabSubtitle);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Reset", GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(22f))) place.Reset();
        GUILayout.EndHorizontal();
    }

    private static void Slides(MainMenuLook.Placing place)
    {
        Slide("Size", place.Size, 0.05f, "0.00x");
        Slide("Left/Right", place.Across, 0.01f, "0%");
        Slide("Up/Down", place.Up, 0.01f, "0%");
        Slide("Rotate", place.Turn, 1f, "0");
        Slide("Opacity", place.Solid, 0.05f, "0%");
    }

    // A half-typed tag would colour or hide the rest of the button
    private static string NoTags(string text) => text.Replace("<", "<\u200B");

    private static void Capture()
    {
        MenuUI.MarkTyping();
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown) return;

        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { StopTyping(); e.Use(); return; }
        if (e.keyCode == KeyCode.Escape) { _typing = -1; e.Use(); return; }
        if (e.keyCode == KeyCode.Backspace)
        {
            if (_input.Length > 0) _input = _input.Substring(0, _input.Length - 1);
            e.Use();
            return;
        }

        char c = e.character;
        if (c != '\0' && !char.IsControl(c) && _input.Length < MaxWord)
        {
            _input += c;
            e.Use();
        }
    }
}
