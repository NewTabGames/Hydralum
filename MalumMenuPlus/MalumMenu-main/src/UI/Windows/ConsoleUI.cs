using Il2CppSystem;
using UnityEngine;
using System.Collections.Generic;

namespace MalumMenu;

public class ConsoleUI : MonoBehaviour
{
    public static int windowHeight = 350;
    public static int windowWidth = 550;
    public static Rect windowRect;

    private GUIStyle _logStyle;
    private static Vector2 _scrollPosition = Vector2.zero;
    private static List<string> _logEntries = new();
    private const int MaxLogEntries = 300;

    private static readonly object _logLock = new();

    private void Start()
    {
        // Instantiate 2D area of ConsoleUI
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
        if (!CheatToggles.showConsole || !(MenuUI.isGUIActive || keepOpen) || MalumMenu.isPanicked) return;

        _logStyle ??= new GUIStyle(GUI.skin.label)
        {
            fontSize = 16
        };

        UIHelpers.ApplyUIColor();

        var prevMatrix = GUI.matrix;
        float scale = CheatToggles.GetWindowScale("Console");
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
        windowRect = GUI.Window((int)WindowId.ConsoleUI, windowRect, (GUI.WindowFunction)ConsoleWindow, "Console");
        GUI.color = prevOpacityColor;
        GUI.matrix = prevMatrix;
    }

    private void ConsoleWindow(int windowID)
    {
        try
        {
            if (WindowControls.CloseButton(windowRect.width)) CheatToggles.showConsole = false;

            GUILayout.BeginVertical(GUI.skin.box);

            _scrollPosition = GUILayout.BeginScrollView(_scrollPosition, false, false);

            string[] logs;
            lock (_logLock)
            {
                logs = _logEntries.ToArray();
            }

            foreach (var log in logs)
            {
                GUILayout.Label(log, _logStyle);
            }

            GUILayout.EndScrollView();

            GUILayout.EndVertical();

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("Clear Log", GUILayout.Width(260)))
            {
                lock (_logLock)
                {
                    _logEntries.Clear();
                }
            }

            if (GUILayout.Button("Copy Log to Clipboard"))
            {
                lock (_logLock)
                {
                    GUIUtility.systemCopyBuffer = String.Join("\n", _logEntries.ToArray());
                }
            }

            GUILayout.EndHorizontal();
        }
        catch { }

        GUI.DragWindow();
    }

    public static void Log(string message)
    {
        // Timestamp every entry so the console reads like a replay timeline
        var entry = $"<color=#8A8A8A>[{System.DateTime.Now:h:mm:ss tt}]</color> {message}";

        lock (_logLock)
        {
            if (_logEntries.Count >= MaxLogEntries) // Limit the number of logs to keep memory usage in check
            {
                _logEntries.RemoveAt(0); // Remove the oldest log entry
            }

            _logEntries.Add(entry);
        }

        // Scroll to the bottom
        _scrollPosition.y = float.MaxValue;
    }
}
