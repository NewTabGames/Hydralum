using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace HydralumScripting;

// The Scripting Console window: Console (code editor + output), Saved (ScriptingConsoleUI.Saved.cs), Variables
// and Help tabs.
// Laid out by hand with GUI.* (not GUILayout): it avoids the Layout/Repaint control-count errors and the stripped
// IMGUI layout helpers, and the code editor needs exact rects anyway.
internal static partial class ScriptingConsoleUI
{
    private const int WindowId = 77001;
    private const float MinW = 560f, MinH = 400f, Pad = 8f, Row = 26f;

    private static Rect _rect = new Rect(140, 100, 780, 600);
    private static bool _rectLoaded;
    private static bool _resizing, _splitting;
    private static Vector2 _resizeStart;
    private static Rect _rectAtResize;
    private static float _splitTop, _splitArea;   // window-local, captured when a splitter drag starts
    private static float _split = 0.58f;   // editor's share of the console area

    private enum Tab { Console, Saved, Variables, Help }
    private static Tab _tab = Tab.Console;

    public static readonly CodeEditor Editor = new();
    private static bool _editorLoaded;
    private static float _saveCodeAt = -1f;
    private static bool _saveDisabled;   // the saved code couldn't be read: never overwrite it
    private static bool _wasShown;
    private static readonly GUI.WindowFunction WindowFn = (GUI.WindowFunction)DrawWindow; // made once, not per event

    private static bool _autoScroll = true;

    public static bool IsTyping => ScriptingBridge.ShouldShow && (Editor.Focused || NameInput.Focused);

    // ---- Output --------------------------------------------------------------------------------------------

    private sealed class OutLine
    {
        public string Text;
        public float Height = -1f, ForWidth = -1f;
    }

    private static readonly List<OutLine> _output = new();
    private static readonly List<string> _pending = new();
    private static bool _clearRequested, _scrollToEnd;
    private static Vector2 _outScroll, _varScroll, _helpScroll;
    private const int MaxOutputLines = 400, MaxLineChars = 4000;

    // Any thread may add output; it's moved into the list (on the main thread) the next time the window draws.
    // Capped here too, because scripts keep logging while the console is hidden and nothing is drawn.
    public static void AddOutput(string line)
    {
        lock (_pending)
        {
            foreach (var part in (line ?? "").Replace("\r", "").Split('\n'))
                _pending.Add(part.Length > MaxLineChars ? part.Substring(0, MaxLineChars) + " ... (line cut short)" : part);
            if (_pending.Count > MaxOutputLines) _pending.RemoveRange(0, _pending.Count - MaxOutputLines);
        }
    }

    private static void ApplyPending()
    {
        if (_clearRequested) { _output.Clear(); _clearRequested = false; }
        lock (_pending)
        {
            if (_pending.Count == 0) return;
            foreach (var p in _pending) _output.Add(new OutLine { Text = p });
            _pending.Clear();
        }
        if (_output.Count > MaxOutputLines) _output.RemoveRange(0, _output.Count - MaxOutputLines);
        if (_autoScroll) _scrollToEnd = true;
    }

    // ---- Styles --------------------------------------------------------------------------------------------

    private static GUIStyle _label, _small, _smallRich, _outStyle, _tabOn, _tabOff, _listItem, _richListItem, _panel, _richButton;
    private static GUIStyle _helpTitle, _helpText, _helpKey, _helpNote, _stripe, _rule, _codeBg, _gripHint;

    private static void EnsureStyles()
    {
        if (_label != null && _panel != null && _panel.normal.background != null) return;
        _label = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = false, richText = true };
        _small = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = false, richText = false, clipping = TextClipping.Clip };
        _smallRich = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true, richText = true, clipping = TextClipping.Clip };
        _outStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = false, padding = new RectOffset { left = 4, right = 4, top = 1, bottom = 1 } };
        _tabOn = new GUIStyle(GUI.skin.button) { fontSize = 13, fontStyle = FontStyle.Bold };
        _tabOff = new GUIStyle(GUI.skin.button) { fontSize = 13 };
        _listItem = new GUIStyle(GUI.skin.button) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        _richListItem = new GUIStyle(GUI.skin.button) { fontSize = 13, alignment = TextAnchor.MiddleLeft, richText = true, clipping = TextClipping.Clip, padding = new RectOffset { left = 8, right = 4, top = 2, bottom = 2 } };
        _richButton = new GUIStyle(GUI.skin.button) { fontSize = 13, richText = true };
        _helpTitle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = false, richText = true };
        _helpTitle.normal.textColor = new Color(0.50f, 0.82f, 1f);
        _helpText = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = true };
        _helpText.normal.textColor = new Color(0.86f, 0.86f, 0.86f);
        _helpKey = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, wordWrap = true, richText = true };
        _helpKey.normal.textColor = new Color(0.86f, 0.86f, 0.67f);
        _helpNote = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Italic, wordWrap = true, richText = true };
        _helpNote.normal.textColor = new Color(0.60f, 0.60f, 0.62f);
        _panel = Solid(new Color(0.07f, 0.07f, 0.09f, 0.92f));
        _gripHint = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleRight, richText = true };
        _stripe = Solid(new Color(1f, 1f, 1f, 0.04f));
        _rule = Solid(new Color(1f, 1f, 1f, 0.40f)); // tinted with the theme accent when drawn
        _codeBg = Solid(new Color(0.12f, 0.12f, 0.15f, 1f));
        _helpForWidth = -1f; // styles were rebuilt: measure again
    }

    // A solid rounded rectangle (9-sliced so the corners stay round at any size) matching the window's corners.
    private const int BackdropRadius = 12;
    private static GUIStyle _backdrop;
    private static GUIStyle Backdrop
    {
        get
        {
            if (_backdrop != null && _backdrop.normal.background != null) return _backdrop;
            int size = BackdropRadius * 2 + 2, innerMax = size - 1 - BackdropRadius;
            var fill = new Color(0.09f, 0.09f, 0.11f, 1f);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(Mathf.Max(BackdropRadius - x, x - innerMax), 0);
                    float dy = Mathf.Max(Mathf.Max(BackdropRadius - y, y - innerMax), 0);
                    float a = Mathf.Clamp01(BackdropRadius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    tex.SetPixel(x, y, new Color(fill.r, fill.g, fill.b, a));
                }
            tex.Apply();
            _backdrop = new GUIStyle { border = new RectOffset { left = BackdropRadius, right = BackdropRadius, top = BackdropRadius, bottom = BackdropRadius } };
            _backdrop.normal.background = tex;
            return _backdrop;
        }
    }

    private static GUIStyle Solid(Color color)
    {
        var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        tex.SetPixel(0, 0, color);
        tex.Apply();
        var style = new GUIStyle();
        style.normal.background = tex;
        return style;
    }

    // ---- Window --------------------------------------------------------------------------------------------

    public static void Draw()
    {
        EnsureStyles();
        LoadOnce();

        float scale = ScriptingBridge.SafeScale;

        // The window frame follows MalumMenu's theme colour, like Malum's own windows; Scale and Opacity come from
        // Malum's Scripting tab > Settings. Scaled around the window's top-left corner, like Malum's pop-ups, so
        // _rect stays in unscaled units (see GuiMouse for the matching mouse conversion).
        var prevBg = GUI.backgroundColor;
        var prevColor = GUI.color;
        var prevMatrix = GUI.matrix;
        GUI.color = new Color(prevColor.r, prevColor.g, prevColor.b, prevColor.a * ScriptingBridge.SafeOpacity);
        if (Math.Abs(scale - 1f) > 0.001f) GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), _rect.position);
        // Solid backdrop behind the window (same as MalumMenu's): Unity's window texture is see-through, so
        // without it even 100% opacity showed the game through the console.
        GUI.backgroundColor = Color.white;
        GUI.Box(_rect, GUIContent.none, Backdrop);
        GUI.backgroundColor = ScriptingBridge.Theme(0f);
        _rect = GUI.Window(WindowId, _rect, WindowFn, $"Hydralum Scripting v{ScriptingPlugin.Version}");
        GUI.matrix = prevMatrix;
        GUI.color = prevColor;
        GUI.backgroundColor = prevBg;

        // Keep it on screen (it may have been saved at a larger resolution or scale).
        float maxW = Math.Max(MinW, Screen.width / scale), maxH = Math.Max(MinH, Screen.height / scale);
        _rect.width = Mathf.Clamp(_rect.width, MinW, maxW);
        _rect.height = Mathf.Clamp(_rect.height, MinH, maxH);
        _rect.x = Mathf.Clamp(_rect.x, 0f, Math.Max(0f, Screen.width - 80f));
        _rect.y = Mathf.Clamp(_rect.y, 0f, Math.Max(0f, Screen.height - 40f));

        // Where it is on screen (scaled): MalumMenu ignores world clicks inside this.
        ScriptingBridge.ConsoleRect = new Rect(_rect.x, _rect.y, _rect.width * scale, _rect.height * scale);
    }

    // Called every frame from ScriptingBehaviour.Update (main thread), before OnGUI.
    public static void Update()
    {
        ScriptEngine.PumpQueue(); // scripts queued by Run Checked start one after another, shown or not
        bool shown = ScriptingBridge.ShouldShow;
        if (!shown)
        {
            if (Editor.Focused) Editor.Unfocus();
            NameInput.Unfocus();
            _resizing = _splitting = false;
            if (_wasShown) FlushSave();
            _wasShown = false;
        }
        else
        {
            _wasShown = true;
            Vector2 mouse = GuiMouse();

            // A click outside the window (the game, chat, another menu) stops typing. This is read from raw
            // input because Unity only sends a window the clicks that land on it.
            if ((Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) && !_rect.Contains(mouse))
            {
                if (Editor.Focused) { Editor.Unfocus(); FlushSave(); }
                NameInput.Unfocus();
                }

            // Drags keep going (and end properly) even when the mouse leaves the window.
            bool held = Input.GetMouseButton(0);
            if (_resizing)
            {
                if (!held) { _resizing = false; SaveLayout(); }
                else
                {
                    Vector2 d = mouse - _resizeStart;
                    _rect.width = Math.Max(MinW, _rectAtResize.width + d.x);
                    _rect.height = Math.Max(MinH, _rectAtResize.height + d.y);
                }
            }
            if (_splitting)
            {
                if (!held) { _splitting = false; SaveLayout(); }
                else if (_splitArea > 1f) _split = Mathf.Clamp((mouse.y - _rect.y - _splitTop) / _splitArea, 0.2f, 0.85f);
            }
            Editor.UpdateDrag(mouse - _rect.position, held);

            ScanScripts();             // the Saved tab's list (and its count on the tab)
            CheckEditingFileChanged(); // a script open in the editor was edited in Notepad
        }

        if (_saveCodeAt > 0f && Time.realtimeSinceStartup >= _saveCodeAt) FlushSave();
    }

    // Mouse position from raw input, in the console's own (unscaled) GUI units - the same space as _rect and the
    // window's event positions. The window is scaled around its top-left corner, so undo that scale.
    private static Vector2 GuiMouse()
    {
        Vector3 m = Input.mousePosition;
        var screen = new Vector2(m.x, Screen.height - m.y);
        return _rect.position + (screen - _rect.position) / ScriptingBridge.SafeScale;
    }

    // Saves the console code now if a save is waiting (on quit, hide, panic, unfocus and before running).
    internal static void FlushSave()
    {
        if (_saveCodeAt <= 0f) return;
        _saveCodeAt = -1f;
        SaveConsoleCode();
    }

    internal static void OnPanic()
    {
        Editor.Unfocus();
        ClosePrompt();
        _resizing = _splitting = false;
        FlushSave();
    }

    private static void DrawWindow(int id)
    {
        // Panels, the editor and scrollbars stay their own dark colours; only buttons take the theme (see Btn).
        GUI.backgroundColor = Color.white;
        if (Event.current.type == EventType.Layout || Event.current.type == EventType.Repaint) ApplyPending();

        float w = _rect.width, h = _rect.height;
        float y = 22f;

        // Tabs + status.
        const float tabW = 100f;
        DrawTab(new Rect(Pad, y, tabW, Row), Tab.Console, "Console");
        DrawTab(new Rect(Pad + tabW + 4f, y, tabW, Row), Tab.Saved, $"Saved ({_scripts.Count})");
        DrawTab(new Rect(Pad + (tabW + 4f) * 2, y, tabW, Row), Tab.Variables, $"Variables ({ScriptEngine.VariableCount})");
        DrawTab(new Rect(Pad + (tabW + 4f) * 3, y, tabW, Row), Tab.Help, "Help");
        GUI.Label(new Rect(Pad + (tabW + 4f) * 4 + 6f, y + 4f, w - (tabW + 4f) * 4 - 20f, Row), StatusText(), _label);
        y += Row + 6f;

        var body = new Rect(Pad, y, w - Pad * 2, h - y - Pad - 6f);
        // The grip overlaps the body's bottom-right corner: let it take its click before the tab's controls do.
        ResizeHandleInput(w, h);
        switch (_tab)
        {
            case Tab.Console: DrawConsole(body); break;
            case Tab.Saved: DrawSaved(body); break;
            case Tab.Variables: DrawVariables(body); break;
            case Tab.Help: DrawHelp(body); break;
        }

        DrawResizeHandle(w, h);

        // Drag the window by its title bar only (the rest of the window is the editor and buttons).
        GUI.DragWindow(new Rect(0, 0, w, 20f));
    }

    private static void DrawTab(Rect r, Tab tab, string label)
    {
        // Like Malum's tab list: the open tab is dark grey, the others take the theme colour.
        var prev = GUI.backgroundColor;
        GUI.backgroundColor = _tab == tab ? new Color(0.2f, 0.2f, 0.2f) : ScriptingBridge.Theme(r.x);
        bool clicked = GUI.Button(r, label, _tab == tab ? _tabOn : _tabOff);
        GUI.backgroundColor = prev;
        if (clicked)
        {
            _tab = tab;
            if (tab != Tab.Console) Editor.Unfocus();
            if (tab != Tab.Saved) ClosePrompt();
        }
    }

    private static string StatusText()
    {
        if (ScriptEngine.IsCompiling) return "<color=#FFD866>Compiling...</color>";
        int running = ScriptEngine.RunningCount;
        if (running > 0) return $"<color=#7FD1FF>Running: {running}</color>  <color=#888888>(Stop All ends it)</color>";
        string editing = _editingFile != null ? $"  <color=#888888>· editing {System.IO.Path.GetFileNameWithoutExtension(_editingFile)}</color>" : "";
        return "<color=#888888>Idle</color>" + editing;
    }

    // ---- Console tab ---------------------------------------------------------------------------------------

    private static void DrawConsole(Rect body)
    {
        float x = body.x, y = body.y;

        // Row 1: actions. There is no keyboard shortcut that runs code - only this button.
        float bw = (body.width - 4f * 5) / 6f;
        if (Btn(new Rect(x, y, bw, Row), "<b>Compile & Run</b>", _richButton))
        {
            Editor.Unfocus();
            FlushSave();
            ScriptEngine.CompileAndRun(Editor.Text, "console");
        }
        // Save: back to the saved script the editor was loaded from, or asks for a name (Saved tab).
        // If the script was changed outside the console meanwhile, Save needs a second click (see CheckEditingFileChanged).
        var saveRect = new Rect(x + (bw + 4f), y, bw, Row);
        if (_editingConflict ? ConfirmBtn(saveRect, "Save", "save-over-outside-change") : Btn(saveRect, "Save", _richButton)) SaveFromConsole();
        if (Btn(new Rect(x + (bw + 4f) * 2, y, bw, Row), "Stop All", _richButton)) ScriptEngine.StopAll();
        if (Btn(new Rect(x + (bw + 4f) * 3, y, bw, Row), "Reset Env", _richButton)) ScriptEngine.Reset();
        if (Btn(new Rect(x + (bw + 4f) * 4, y, bw, Row), "Clear Log", _richButton)) _clearRequested = true;
        if (Btn(new Rect(x + (bw + 4f) * 5, y, bw, Row), "Clear Code", _richButton))
        {
            Editor.SetText("", undoable: true);
            _editingFile = null; // so Save can't write an empty file over the script
            _editingConflict = false;
        }
        y += Row + 4f;

        // Row 2: auto-scroll, copy log (examples live in the Saved tab).
        var toggleRect = new Rect(x, y + 3f, 110f, Row);
        var prevBg = GUI.backgroundColor;
        GUI.backgroundColor = ScriptingBridge.Theme(toggleRect.x);
        _autoScroll = GUI.Toggle(toggleRect, _autoScroll, " Auto-scroll");
        GUI.backgroundColor = prevBg;
        if (Btn(new Rect(body.xMax - 100f, y, 100f, Row), "Copy Log", _richButton)) CopyLog();
        y += Row + 6f;

        // Editor / output split (drag the bar between them).
        float area = body.yMax - y;
        float editorH = Mathf.Clamp(area * _split, 80f, Math.Max(80f, area - 80f));
        var editorRect = new Rect(x, y, body.width, editorH);
        var splitRect = new Rect(x, y + editorH, body.width, 8f);
        var outRect = new Rect(x, y + editorH + 8f, body.width, Math.Max(40f, area - editorH - 8f));

        Editor.Draw(editorRect);
        DrawSplitter(splitRect, y, area);
        DrawOutput(outRect);
    }

    // The drag itself is followed in Update (raw mouse), so it keeps working outside the window.
    private static void DrawSplitter(Rect r, float top, float area)
    {
        GUI.Box(new Rect(r.x + r.width / 2f - 20f, r.y + 3f, 40f, 2f), GUIContent.none, _panel);
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
        {
            _splitting = true;
            _splitTop = top;
            _splitArea = area;
            e.Use();
        }
        else if ((e.type == EventType.MouseDrag || e.type == EventType.MouseUp) && _splitting) e.Use();
    }

    private static void DrawOutput(Rect r)
    {
        GUI.Box(r, GUIContent.none, _panel);
        var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
        // Wrap width in 16px steps, so resizing doesn't re-measure every line on every mouse move.
        float lineW = Math.Max(40f, Mathf.Floor((inner.width - 18f) / 16f) * 16f);

        float total = 0f;
        foreach (var line in _output)
        {
            if (line.ForWidth != lineW)
            {
                _measure.text = line.Text;
                line.Height = Math.Max(18f, _outStyle.CalcHeight(_measure, lineW));
                line.ForWidth = lineW;
            }
            total += line.Height;
        }

        var content = new Rect(0, 0, lineW, Math.Max(Math.Max(total, 18f), inner.height));
        if (_scrollToEnd && Event.current.type == EventType.Repaint)
        {
            _outScroll.y = Math.Max(0f, total - inner.height);
            _scrollToEnd = false;
        }

        _outScroll = GUI.BeginScrollView(inner, _outScroll, content);
        if (_output.Count == 0) GUI.Label(new Rect(0, 0, lineW, 22f), "Output appears here. Write some code above and press Compile & Run.", _outStyle);
        float y = 0f;
        foreach (var line in _output)
        {
            if (y + line.Height >= _outScroll.y && y <= _outScroll.y + inner.height) // only what's visible
                GUI.Label(new Rect(0, y, lineW, line.Height), line.Text, _outStyle);
            y += line.Height;
        }
        GUI.EndScrollView();
    }

    private static readonly GUIContent _measure = new();

    // A button tinted with MalumMenu's theme; the offset (its x) makes gradient themes flow across a row.
    private static bool Btn(Rect r, string text, GUIStyle style)
    {
        var prev = GUI.backgroundColor;
        GUI.backgroundColor = ScriptingBridge.Theme(r.x);
        bool clicked = GUI.Button(r, text, style);
        GUI.backgroundColor = prev;
        return clicked;
    }

    private static void CopyLog()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var line in _output) sb.AppendLine(line.Text);
        GUIUtility.systemCopyBuffer = sb.ToString();
        AddOutput($"(Copied {_output.Count} line(s) to the clipboard.)");
    }

    // ---- Variables tab -------------------------------------------------------------------------------------

    private static List<SessionVariable> _vars = new();
    private static float _nextVarsRefresh;

    private const float VarRowH = 22f; // room for 12px text plus the label's padding (letters like g/y aren't cut)

    private static void DrawVariables(Rect body)
    {
        if (Event.current.type == EventType.Layout && Time.realtimeSinceStartup >= _nextVarsRefresh)
        {
            _nextVarsRefresh = Time.realtimeSinceStartup + 0.5f; // formatting calls into the game: not every frame
            _vars = ScriptEngine.GetVariables();
        }

        GUI.Label(new Rect(body.x, body.y, body.width, 22f),
            "<color=#9A9A9A>Variables and functions your scripts declared. They stay until Reset Env.</color>", _label);

        float y = body.y + 26f;
        float nameW = body.width * 0.22f, typeW = body.width * 0.22f;
        GUI.Label(new Rect(body.x + 4f, y, nameW, 22f), "<b>Name</b>", _label);
        GUI.Label(new Rect(body.x + 4f + nameW, y, typeW, 22f), "<b>Type</b>", _label);
        GUI.Label(new Rect(body.x + 4f + nameW + typeW, y, body.width - nameW - typeW, 22f), "<b>Value</b>", _label);
        y += 24f;

        var list = new Rect(body.x, y, body.width, body.yMax - y);
        GUI.Box(list, GUIContent.none, _panel);
        var inner = new Rect(list.x + 2f, list.y + 2f, list.width - 4f, list.height - 4f);
        var content = new Rect(0, 0, inner.width - 18f, Math.Max(inner.height, _vars.Count * VarRowH));

        _varScroll = GUI.BeginScrollView(inner, _varScroll, content);
        if (_vars.Count == 0) GUI.Label(new Rect(2f, 0, content.width, VarRowH), "(none yet - run a script that declares something, e.g.  var me = Local;)", _small);
        for (int i = 0; i < _vars.Count; i++)
        {
            var v = _vars[i];
            float ry = i * VarRowH;
            GUI.Label(new Rect(2f, ry, nameW - 4f, VarRowH), v.Name, _small);
            GUI.Label(new Rect(2f + nameW, ry, typeW - 4f, VarRowH), v.Type, _small);
            GUI.Label(new Rect(2f + nameW + typeW, ry, content.width - nameW - typeW - 4f, VarRowH), v.Value, _small);
        }
        GUI.EndScrollView();
    }

    // ---- Help tab ------------------------------------------------------------------------------------------

    // Laid out once per width: each block's position and height (titles, text, two-column rows, code examples).
    private struct HelpItem { public HelpBlock Block; public float Y, H; public bool Striped; }
    private static readonly List<HelpItem> _helpLayout = new();
    private static float _helpHeight, _helpForWidth = -1f;

    private static float HelpKeyWidth(float w) => Mathf.Clamp(w * 0.34f, 150f, 290f);

    private static float Measure(GUIStyle style, string text, float width)
    {
        _measure.text = text ?? "";
        return style.CalcHeight(_measure, Math.Max(20f, width));
    }

    private static void LayoutHelp(float w)
    {
        CodeEditor.Styles.Ensure();
        _helpLayout.Clear();
        float y = 2f, keyW = HelpKeyWidth(w);
        int rowIndex = 0;
        foreach (var b in HelpText.Blocks)
        {
            float h = b.Kind switch
            {
                HelpKind.Title => 34f,
                HelpKind.Text => Measure(_helpText, b.A, w - 8f) + 2f,
                HelpKind.Note => Measure(_helpNote, b.A, w - 8f) + 4f,
                HelpKind.Row => Math.Max(Measure(_helpKey, b.A, keyW - 12f), Measure(_helpText, b.B, w - keyW - 8f)) + 6f,
                HelpKind.Code => b.A.Split('\n').Length * CodeEditor.Styles.LineHeight + 16f,
                _ => 14f
            };
            rowIndex = b.Kind == HelpKind.Row ? rowIndex + 1 : 0;
            _helpLayout.Add(new HelpItem { Block = b, Y = y, H = h, Striped = b.Kind == HelpKind.Row && rowIndex % 2 == 0 });
            y += h;
        }
        _helpHeight = y + 10f;
        _helpForWidth = w;
    }

    private static void DrawHelp(Rect body)
    {
        if (_rpcListOpen)
        {
            DrawRpcList(body);
            return;
        }
        if (_cosListOpen)
        {
            DrawCosmeticsList(body);
            return;
        }

        // Tools above the help text
        if (Btn(new Rect(body.x, body.y, 160f, Row), "Game RPC List", _richButton))
        {
            _rpcListOpen = true;
            _rpcList = null; // fresh scan every time it's opened
        }
        if (Btn(new Rect(body.x + 164f, body.y, 160f, Row), "Cosmetics List", _richButton))
        {
            _cosListOpen = true;
            _cosRows = null; // fresh read every time it's opened
        }
        body = new Rect(body.x, body.y + Row + 4f, body.width, body.height - Row - 4f);

        GUI.Box(body, GUIContent.none, _panel);
        var inner = new Rect(body.x + 8f, body.y + 4f, body.width - 12f, body.height - 8f);
        float w = Math.Max(200f, inner.width - 20f);
        if (_helpForWidth != w) LayoutHelp(w);
        float keyW = HelpKeyWidth(w);
        Color accent = ScriptingBridge.Accent;
        _helpTitle.normal.textColor = accent;

        _helpScroll = GUI.BeginScrollView(inner, _helpScroll, new Rect(0, 0, w, Math.Max(_helpHeight, inner.height)));
        foreach (var item in _helpLayout)
        {
            if (item.Y + item.H < _helpScroll.y || item.Y > _helpScroll.y + inner.height) continue; // off screen
            var b = item.Block;
            float y = item.Y;
            switch (b.Kind)
            {
                case HelpKind.Title:
                    GUI.Label(new Rect(0, y + 3f, w, 28f), b.A, _helpTitle);
                    GUI.backgroundColor = accent;
                    GUI.Box(new Rect(0, y + 30f, w, 1f), GUIContent.none, _rule);
                    GUI.backgroundColor = Color.white;
                    break;
                case HelpKind.Text:
                    GUI.Label(new Rect(4f, y, w - 8f, item.H), b.A, _helpText);
                    break;
                case HelpKind.Note:
                    GUI.Label(new Rect(4f, y + 2f, w - 8f, item.H), b.A, _helpNote);
                    break;
                case HelpKind.Row:
                    if (item.Striped) GUI.Box(new Rect(0, y, w, item.H), GUIContent.none, _stripe);
                    GUI.Label(new Rect(6f, y + 3f, keyW - 12f, item.H), b.A, _helpKey);
                    GUI.Label(new Rect(keyW, y + 3f, w - keyW - 8f, item.H), b.B, _helpText);
                    break;
                case HelpKind.Code:
                    GUI.Box(new Rect(0, y + 4f, w, item.H - 8f), GUIContent.none, _codeBg);
                    var lines = b.A.Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                        CodeEditor.DrawCodeLine(lines[i], 12f, y + 8f + i * CodeEditor.Styles.LineHeight);
                    break;
            }
        }
        GUI.EndScrollView();
    }

    // ---- Resize --------------------------------------------------------------------------------------------

    private static Rect GripRect(float w, float h) => new Rect(w - 26f, h - 26f, 26f, 26f);

    private const float GripSize = 13f;
    private static GUIStyle _gripStyle;

    // White right-angled triangle (corner at the bottom right), tinted with the theme colour when drawn.
    private static GUIStyle GripStyle
    {
        get
        {
            if (_gripStyle != null && _gripStyle.normal.background != null) return _gripStyle;
            const int n = 26; // drawn at half size, so the diagonal edge stays smooth
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(x - y + 0.5f))); // y = 0 is the bottom row
            tex.Apply();
            _gripStyle = new GUIStyle { border = new RectOffset { left = 0, right = 0, top = 0, bottom = 0 } };
            _gripStyle.normal.background = tex;
            return _gripStyle;
        }
    }

    // Before the tab content (see DrawWindow), so the grip wins over the log/preview under it.
    private static void ResizeHandleInput(float w, float h)
    {
        var e = Event.current;
        // The resize itself is followed in Update (raw mouse, screen space), so it keeps up when the mouse moves
        // faster than the window grows and ends properly when released outside the window.
        if (e.type == EventType.MouseDown && e.button == 0 && GripRect(w, h).Contains(e.mousePosition))
        {
            _resizing = true;
            _resizeStart = e.mousePosition + _rect.position;
            _rectAtResize = _rect;
            e.Use();
        }
    }

    // After the tab content: drawn on top. A clear grip (theme colour, brighter on hover) with a hint.
    private static void DrawResizeHandle(float w, float h)
    {
        var e = Event.current;
        bool hover = GripRect(w, h).Contains(e.mousePosition) || _resizing;
        Color accent = ScriptingBridge.Accent;
        if (!hover) accent = Color.Lerp(accent, new Color(0.5f, 0.5f, 0.5f), 0.35f);
        // A drawn triangle (not a text glyph, whose position depends on the font) tucked exactly into the corner.
        var prevBg = GUI.backgroundColor;
        GUI.backgroundColor = accent;
        GUI.Box(new Rect(w - GripSize - 4f, h - GripSize - 4f, GripSize, GripSize), GUIContent.none, GripStyle);
        GUI.backgroundColor = prevBg;
        if (hover) GUI.Label(new Rect(w - GripSize - 120f, h - GripSize - 7f, 112f, 20f), "<color=#B0B0B0>drag to resize</color>", _gripHint);

        if ((e.type == EventType.MouseDrag || e.type == EventType.MouseUp) && _resizing)
        {
            e.Use();
        }
        else if (e.type == EventType.MouseUp)
        {
            SaveLayout(); // the window may have been dragged by its title bar
        }
    }

    // ---- Persistence (window layout + the console's code) --------------------------------------------------

    private static string ConsoleCodeFile => Path.Combine(ScriptingPlugin.ScriptsFolder, ".console.cs");

    private static void LoadOnce()
    {
        if (!_rectLoaded)
        {
            _rectLoaded = true;
            var parts = (ScriptingPlugin.ConsoleLayout?.Value ?? "").Split(',');
            if (parts.Length == 5
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float rx)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float ry)
                && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float rw)
                && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float rh)
                && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float sp))
            {
                _rect = new Rect(rx, ry, rw, rh);
                _split = Mathf.Clamp(sp, 0.2f, 0.85f);
            }
        }

        if (!_editorLoaded)
        {
            _editorLoaded = true;
            try
            {
                if (File.Exists(ConsoleCodeFile)) Editor.SetText(File.ReadAllText(ConsoleCodeFile));
                else Editor.SetText("// Write C# here and press Compile & Run. The Help tab lists everything you can use.\nLog($\"Hello {Local.Data.PlayerName}!\");\n");
            }
            catch (Exception ex)
            {
                // Don't replace a script we couldn't read (e.g. the file was locked) with whatever gets typed next.
                _saveDisabled = true;
                AddOutput($"Couldn't load your saved console code ({ex.Message}). It won't be overwritten this session.");
            }
            Editor.Changed += () => _saveCodeAt = Time.realtimeSinceStartup + 1f; // save a second after you stop typing
        }
    }

    private static void SaveConsoleCode()
    {
        if (_saveDisabled || !_editorLoaded) return;
        try
        {
            Directory.CreateDirectory(ScriptingPlugin.ScriptsFolder);
            File.WriteAllText(ConsoleCodeFile, Editor.Text);
        }
        catch (Exception ex)
        {
            ScriptingPlugin.Log.LogWarning($"Couldn't save the console code: {ex.Message}");
        }
    }

    private static void SaveLayout()
    {
        if (ScriptingPlugin.ConsoleLayout == null) return;
        string value = string.Join(",", new[] { _rect.x, _rect.y, _rect.width, _rect.height, _split }
            .Select(f => f.ToString("0.###", CultureInfo.InvariantCulture)));
        if (ScriptingPlugin.ConsoleLayout.Value != value) ScriptingPlugin.ConsoleLayout.Value = value;
    }
}
