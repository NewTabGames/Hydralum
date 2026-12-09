using System;
using System.IO;
using UnityEngine;

namespace HydralumScripting;

// A one-line text box (script names). GUI.TextField is stripped from this game's build, so like CodeEditor it
// draws the text itself (monospace, so the caret position is arithmetic) and reads the keyboard directly.
// Only characters allowed in a file name can be typed.
internal sealed class LineInput
{
    public string Text { get; private set; } = "";
    public bool Focused { get; private set; }
    public int MaxLength = 60;

    private int _caret;
    private float _blinkStart;
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

    public enum Result { None, Submit, Cancel }

    public void Begin(string initial)
    {
        Text = Clean(initial ?? "");
        _caret = Text.Length;
        Focused = true;
        _blinkStart = Time.realtimeSinceStartup;
    }

    public void Unfocus() => Focused = false;

    // Draws the box and handles its input. Enter = Submit, Esc = Cancel.
    public Result Draw(Rect r, GUIStyle background)
    {
        CodeEditor.Styles.Ensure();
        float charW = CodeEditor.Styles.CharWidth;
        var e = Event.current;
        var result = Result.None;

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (r.Contains(e.mousePosition))
            {
                Focused = true;
                _caret = Mathf.Clamp(Mathf.RoundToInt((e.mousePosition.x - r.x - 6f) / charW), 0, Text.Length);
                _blinkStart = Time.realtimeSinceStartup;
                e.Use();
            }
            else Focused = false; // not used: the click still reaches the buttons next to the box
        }
        else if (e.type == EventType.KeyDown && Focused)
        {
            result = HandleKey(e);
            e.Use();
        }

        GUI.Box(r, GUIContent.none, background);
        var textStyle = CodeEditor.Styles.Token(TokenKind.Plain);
        float ty = r.y + (r.height - CodeEditor.Styles.LineHeight) / 2f;
        GUI.BeginGroup(r);
        // Scroll left if the caret would run past the right edge.
        float offset = Math.Max(0f, (_caret + 1) * charW - (r.width - 12f));
        if (Text.Length > 0)
            GUI.Label(new Rect(6f - offset, ty - r.y, Text.Length * charW + charW, CodeEditor.Styles.LineHeight), Text, textStyle);
        if (Focused && ((Time.realtimeSinceStartup - _blinkStart) % 1f) < 0.6f)
            GUI.Box(new Rect(6f - offset + _caret * charW - 1f, ty - r.y + 1f, 2f, CodeEditor.Styles.LineHeight - 2f), GUIContent.none, CodeEditor.Styles.Caret);
        GUI.EndGroup();
        return result;
    }

    private Result HandleKey(Event e)
    {
        bool altGr = e.control && e.alt;
        bool ctrl = (e.control || e.command) && !altGr;

        switch (e.keyCode)
        {
            case KeyCode.Return:
            case KeyCode.KeypadEnter: return Result.Submit;
            case KeyCode.Escape: Focused = false; return Result.Cancel;
            case KeyCode.LeftArrow: _caret = Math.Max(0, _caret - 1); Blink(); return Result.None;
            case KeyCode.RightArrow: _caret = Math.Min(Text.Length, _caret + 1); Blink(); return Result.None;
            case KeyCode.Home: _caret = 0; Blink(); return Result.None;
            case KeyCode.End: _caret = Text.Length; Blink(); return Result.None;
            case KeyCode.Backspace:
                if (ctrl) { Text = Text.Substring(_caret); _caret = 0; }
                else if (_caret > 0) { Text = Text.Remove(_caret - 1, 1); _caret--; }
                Blink();
                return Result.None;
            case KeyCode.Delete:
                if (_caret < Text.Length) Text = Text.Remove(_caret, 1);
                Blink();
                return Result.None;
        }

        if (ctrl)
        {
            if (e.keyCode == KeyCode.V) Insert(GUIUtility.systemCopyBuffer);
            else if (e.keyCode == KeyCode.A) _caret = Text.Length;
            return Result.None;
        }

        char c = e.character;
        if (c != '\0' && !char.IsControl(c)) Insert(c.ToString());
        return Result.None;
    }

    private void Insert(string s)
    {
        s = Clean(s);
        if (s.Length == 0) return;
        int room = MaxLength - Text.Length;
        if (room <= 0) return;
        if (s.Length > room) s = s.Substring(0, room);
        Text = Text.Insert(_caret, s);
        _caret += s.Length;
        Blink();
    }

    private void Blink() => _blinkStart = Time.realtimeSinceStartup;

    // Keeps only characters a Windows file name can have (and no line breaks).
    private static string Clean(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
            if (!char.IsControl(c) && Array.IndexOf(Invalid, c) < 0) sb.Append(c);
        return sb.ToString();
    }
}
