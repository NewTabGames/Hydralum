using System;
using UnityEngine;

namespace MalumMenu;

// Pop-up window for GameButtonText: the font on the game's buttons and a word for each of them.
public class GameButtonsUI : MonoBehaviour
{
    public static int windowHeight = 500;
    public static int windowWidth = 450;
    public static Rect windowRect;

    private const int MaxWord = 16, Columns = 3;

    private Vector2 _scroll = Vector2.zero;
    private static float _lastErrorLog;

    // Click-to-type (GUILayout.TextField crashes under IL2CPP, so keys are captured by hand)
    private static int _typing = -1;
    private static string _input = "";

    /// <summary>True while a word is being typed, so the game's keyboard controls pause.</summary>
    public static bool IsTyping => _typing >= 0 && IsOpen;

    private static bool IsOpen => CheatToggles.showGameButtons && (MenuUI.isGUIActive || (MalumMenu.menuKeepSubwindowsOpen?.Value ?? false)) && !MalumMenu.isPanicked;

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
        GameButtonText.SetWord(_typing, _input);
        _typing = -1;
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
        float scale = CheatToggles.GetWindowScale("GameButtons");
        GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), windowRect.position);
        // Menu Opacity (Config tab) applies to the pop-up windows too.
        var prevOpacityColor = GUI.color;
        GUI.color = new Color(prevOpacityColor.r, prevOpacityColor.g, prevOpacityColor.b, prevOpacityColor.a * MenuUI.uiOpacity);
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = Color.white;
        GUI.Box(windowRect, GUIContent.none, MenuUI.MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;
        windowRect = GUI.Window((int)WindowId.GameButtonsUI, windowRect, (GUI.WindowFunction)GameButtonsWindow, "Game Button Text");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void GameButtonsWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showGameButtons = false;
            if (_typing >= 0) CaptureWord();
            if (Event.current.type == EventType.Layout) _fonts = GetFonts();

            _scroll = GUILayout.BeginScrollView(_scroll, false, true);

            GUILayout.Label("Font", GUIStylePreset.TabSubtitle);
            DrawFonts();

            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Buttons", GUIStylePreset.TabSubtitle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Clear All", GUIStylePreset.NormalButton, GUILayout.Width(90f), GUILayout.Height(22f)))
            {
                _typing = -1;
                GameButtonText.ClearWords();
            }
            GUILayout.EndHorizontal();
            DrawWords(role: false);

            GUILayout.Space(8f);
            GUILayout.Label("Roles", GUIStylePreset.TabSubtitle);
            DrawWords(role: true);

            GUILayout.EndScrollView();
        }
        catch (Exception e)
        {
            // Logged at most every 5 seconds so a broken frame can't flood the log
            if (Time.unscaledTime - _lastErrorLog > 5f)
            {
                _lastErrorLog = Time.unscaledTime;
                MalumMenu.Log?.LogWarning($"Game Button Text window: {e}");
            }
        }
        GUI.DragWindow();
    }

    // Only changes on Layout, so a click never adds or removes buttons part-way through an event
    private static string[] _fonts = { "" };
    private static string _problem;

    private static string[] GetFonts()
    {
        _problem = GameButtonText.Problem;
        MenuFonts.RefreshFiles();
        return MenuFonts.All();
    }

    private static void DrawFonts()
    {
        float width = (windowWidth - 66f) / Columns;
        for (int i = 0; i < _fonts.Length; i += Columns)
        {
            GUILayout.BeginHorizontal();
            for (int c = i; c < i + Columns && c < _fonts.Length; c++)
            {
                string font = _fonts[c], name = MenuFonts.Name(font);
                if (GUILayout.Button(GameButtonText.Font == font ? $"<color=yellow>{name}</color>" : name, GUIStylePreset.NormalButton, GUILayout.Width(width), GUILayout.Height(24f)))
                    GameButtonText.Font = font;
            }
            GUILayout.EndHorizontal();
        }
        if (_problem != null) GUILayout.Label($"<color=#FF6B6B>{_problem}</color>");
    }

    private static readonly GUIContent Longest = new("Influencer Message");

    private static void DrawWords(bool role)
    {
        float names = Mathf.Clamp(GUI.skin.label.CalcSize(Longest).x + 4f, 130f, 210f);
        for (int i = 0; i < GameButtonText.All.Length; i++)
        {
            if (GameButtonText.All[i].Role != role) continue;
            GUILayout.BeginHorizontal();
            GUILayout.Label(GameButtonText.All[i].Name, GUILayout.Width(names));

            string word = GameButtonText.Word(i);
            string shown = _typing == i ? $"<color=yellow>{NoTags(_input)}_</color>"
                : word.Length > 0 ? NoTags(word) : $"<color=#888888>{GameButtonText.Usual(i)}</color>";
            if (GUILayout.Button(shown, GUIStylePreset.NormalButton, GUILayout.Width(windowWidth - 66f - names), GUILayout.Height(22f)))
            {
                bool wasThis = _typing == i;
                StopTyping();
                if (!wasThis)
                {
                    _typing = i;
                    _input = word;
                }
            }
            GUILayout.EndHorizontal();
        }
    }

    // A half-typed tag would colour or hide the rest of the button
    private static string NoTags(string text) => text.Replace("<", "<\u200B");

    private static void CaptureWord()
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
