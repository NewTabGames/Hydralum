using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace HydralumScripting;

// A hand-built multi-line code editor for IMGUI. Unity's GUI.TextArea / TextField can't be used in this game
// (their code is stripped from the IL2CPP build and crashes with "Method unstripping failed"), so this draws the
// text itself and handles the keyboard and mouse directly.
//
// It uses a monospace font (Consolas), so every character is the same width and caret / click positions are
// plain arithmetic - Unity's text-measuring call is also stripped. Everything is drawn with GUI.* (not GUILayout)
// at rects the caller passes in.
//
// Keys: arrows (Ctrl = by word, Shift = select), Home/End (Ctrl = start/end of text), PageUp/PageDown,
// Backspace/Delete (Ctrl = word), Enter (keeps indentation), Tab / Shift+Tab (indent / unindent), Ctrl+A/C/X/V,
// Ctrl+Z / Ctrl+Y (undo / redo), Ctrl+/ (comment lines), Ctrl+] / Ctrl+[ (indent / unindent), Esc (stop typing). There is deliberately no key that runs
// code - scripts only run from the Compile & Run button.
internal sealed class CodeEditor
{
    public string Text { get; private set; } = "";
    public bool Focused { get; private set; }
    public event Action Changed;

    private int _caret, _anchor;
    private Vector2 _scroll;
    private bool _dragging;
    private Rect _lastTextRect;            // where the text area was last drawn (window coordinates)
    private bool _revealCaret;
    private float _desiredCol = -1f;       // column kept while moving up/down through shorter lines
    private float _blinkStart;
    private readonly List<int> _lineStarts = new() { 0 };
    private readonly List<bool> _lineStartsInComment = new() { false }; // inside /* */ at the start of each line

    // Undo: snapshots of (text, caret). Consecutive typing within a second is merged into one step.
    private readonly List<(string text, int caret)> _undo = new();
    private readonly List<(string text, int caret)> _redo = new();
    private float _lastTypeTime;
    private const int MaxUndo = 200;
    private int _undoTrimmed; // steps dropped off the front of _undo (so HistoryPosition never goes backwards)

    // Where we are in the undo history: goes up with every edit, down with Undo. Lets the console tell when the
    // user has undone past a point (e.g. loading a saved script).
    public int HistoryPosition => _undo.Count + _undoTrimmed;

    private const int Indent = 4;
    public static int FontSize = 14;

    private int _maxLineLength;            // longest line, for the horizontal scrollbar
    private int LineCount => _lineStarts.Count;
    private bool HasSelection => _caret != _anchor;
    private int SelStart => Math.Min(_caret, _anchor);
    private int SelEnd => Math.Max(_caret, _anchor);

    // ---- Public API ----------------------------------------------------------------------------------------

    public void SetText(string text, bool undoable = false)
    {
        text = Normalize(text);
        if (text == Text) return;
        if (undoable) { PushUndo(); _redo.Clear(); }
        _lastTypeTime = 0f;
        Text = text;
        _caret = _anchor = 0;
        _scroll = Vector2.zero;
        RebuildLines();
        Changed?.Invoke();
    }

    public void Unfocus()
    {
        Focused = false;
        _dragging = false;
    }

    // Called every frame (before OnGUI) with the raw mouse position in window coordinates: keeps a selection drag
    // following the mouse outside the window, and ends it when the button is released anywhere.
    public void UpdateDrag(Vector2 mouseInWindow, bool buttonHeld)
    {
        if (!_dragging) return;
        if (!buttonHeld) { _dragging = false; return; }
        if (_lastTextRect.width <= 0f) return;
        int index = IndexAt(mouseInWindow, _lastTextRect, Styles.LineHeight, Styles.CharWidth);
        if (index != _caret) { _caret = index; _revealCaret = true; }
    }

    // ---- Drawing & input -----------------------------------------------------------------------------------

    public void Draw(Rect rect, bool acceptInput = true)
    {
        Styles.Ensure();
        float lineH = Styles.LineHeight, charW = Styles.CharWidth;

        float gutterW = Math.Max(2, LineCount.ToString().Length) * charW + 12f;
        const float barW = 14f, barH = 14f;
        float contentW = _maxLineLength * charW + 4f + charW * 6f; // a little room past the longest line
        bool needH = contentW > rect.width - gutterW - barW;
        float textH = rect.height - (needH ? barH : 0f);
        var gutter = new Rect(rect.x, rect.y, gutterW, textH);
        var text = new Rect(rect.x + gutterW, rect.y, rect.width - gutterW - barW, textH);
        var bar = new Rect(rect.xMax - barW, rect.y, barW, textH);
        var hbar = new Rect(text.x, text.yMax, text.width, barH);

        _lastTextRect = text;
        if (acceptInput) HandleInput(rect, text, lineH, charW);

        float contentH = LineCount * lineH + lineH; // one spare line at the bottom
        float maxScrollY = Math.Max(0f, contentH - text.height);
        if (_revealCaret) RevealCaret(text, lineH, charW);
        _scroll.y = Mathf.Clamp(_scroll.y, 0f, maxScrollY);
        _scroll.x = Mathf.Clamp(_scroll.x, 0f, Math.Max(0f, contentW - text.width));

        GUI.Box(rect, GUIContent.none, Styles.Background);

        // Scrollbars (they handle their own mouse input; both sit outside the text rect so they never fight).
        // The side one is always shown; the bottom one appears once a line is wider than the editor.
        _scroll.y = GUI.VerticalScrollbar(bar, _scroll.y, text.height, 0f, Math.Max(contentH, text.height));
        if (needH) _scroll.x = GUI.HorizontalScrollbar(hbar, _scroll.x, text.width, 0f, contentW);

        int first = Math.Max(0, (int)(_scroll.y / lineH));
        int last = Math.Min(LineCount - 1, (int)((_scroll.y + text.height) / lineH) + 1);
        var (caretLine, caretCol) = LineCol(_caret);

        // Line numbers.
        GUI.BeginGroup(gutter);
        for (int i = first; i <= last; i++)
        {
            var style = i == caretLine && Focused ? Styles.LineNumberActive : Styles.LineNumber;
            GUI.Label(new Rect(0, i * lineH - _scroll.y, gutterW - 6f, lineH), (i + 1).ToString(), style);
        }
        GUI.EndGroup();

        // Text, selection and caret (clipped to the text rect by the group).
        GUI.BeginGroup(text);
        float ox = 4f - _scroll.x;
        if (Focused && !HasSelection)
            GUI.Box(new Rect(0, caretLine * lineH - _scroll.y, text.width, lineH), GUIContent.none, Styles.CurrentLine);

        if (HasSelection)
        {
            var (sl, sc) = LineCol(SelStart);
            var (el, ec) = LineCol(SelEnd);
            for (int i = Math.Max(first, sl); i <= Math.Min(last, el); i++)
            {
                int from = i == sl ? sc : 0;
                int to = i == el ? ec : LineLength(i) + 1; // +1 shows the selected line break
                float y = i * lineH - _scroll.y;
                GUI.Box(new Rect(ox + from * charW, y, Math.Max(2f, (to - from) * charW), lineH), GUIContent.none, Styles.Selection);
            }
        }

        for (int i = first; i <= last; i++)
            DrawLine(i, ox, i * lineH - _scroll.y, charW, lineH, text.width);

        if (Focused && ((Time.realtimeSinceStartup - _blinkStart) % 1f) < 0.6f)
            GUI.Box(new Rect(ox + caretCol * charW - 1f, caretLine * lineH - _scroll.y + 1f, 2f, lineH - 2f), GUIContent.none, Styles.Caret);
        GUI.EndGroup();
    }

    // One line of highlighted code at (x, y) with the editor's font and colours (Help and Saved previews).
    internal static void DrawCodeLine(string s, float x, float y)
    {
        Styles.Ensure();
        if (string.IsNullOrEmpty(s)) return;
        DrawTokens(s, SyntaxHighlighter.Tokenize(s, false), x, y, Styles.CharWidth, Styles.LineHeight, 100000f);
    }

    private void DrawLine(int line, float ox, float y, float charW, float lineH, float visibleW)
    {
        string s = LineText(line);
        if (s.Length == 0) return;
        DrawTokens(s, SyntaxHighlighter.Tokenize(s, _lineStartsInComment[line]), ox, y, charW, lineH, visibleW);
    }

    // Text is drawn in short pieces, each placed at exactly column * CharWidth. Drawing a long run as one label
    // let the font's real glyph spacing drift away from the measured width, so on a long line the caret ended up
    // a few characters before the end of the text. With short pieces any difference can't build up.
    private const int Piece = 8;

    private static void DrawTokens(string s, List<Token> tokens, float ox, float y, float charW, float lineH, float visibleW)
    {
        foreach (var token in tokens)
        {
            for (int at = 0; at < token.Length; at += Piece)
            {
                int len = Math.Min(Piece, token.Length - at);
                float x = ox + (token.Start + at) * charW;
                if (x > visibleW) return;                 // the rest is off to the right
                if (x + len * charW < 0f) continue;      // scrolled off to the left
                GUI.Label(new Rect(x, y, len * charW + charW, lineH), s.Substring(token.Start + at, len), Styles.Token(token.Kind));
            }
        }
    }

    private void HandleInput(Rect whole, Rect text, float lineH, float charW)
    {
        var e = Event.current;
        bool inside = text.Contains(e.mousePosition);      // the text itself: clicks place the caret
        bool inEditor = whole.Contains(e.mousePosition);   // text + line numbers + scrollbar

        switch (e.type)
        {
            case EventType.MouseDown when e.button == 0 && inside:
            {
                Focused = true;
                int index = IndexAt(e.mousePosition, text, lineH, charW);
                if (e.clickCount == 2) SelectWord(index);
                else if (e.clickCount >= 3) SelectLine(LineCol(index).line);
                else
                {
                    _caret = index;
                    if (!e.shift) _anchor = _caret;
                    _dragging = true;
                }
                _desiredCol = -1f;
                ResetBlink();
                e.Use();
                break;
            }
            case EventType.MouseDown when !inEditor:
                // Clicking elsewhere in the console (buttons, tabs) stops typing - the event isn't used. Clicks
                // outside the console are handled from raw input (ScriptingConsoleUI.Update), since Unity doesn't
                // send them to this window. The scrollbar and line numbers keep the focus.
                Unfocus();
                break;
            case EventType.MouseDrag when _dragging:
                _caret = IndexAt(e.mousePosition, text, lineH, charW);
                _revealCaret = true;
                e.Use();
                break;
            case EventType.MouseUp when _dragging:
                _dragging = false;
                e.Use();
                break;
            case EventType.ScrollWheel when inEditor:
                if (e.shift) _scroll.x += e.delta.y * charW * 3f;
                else _scroll.y += e.delta.y * lineH;
                e.Use();
                break;
            case EventType.KeyDown when Focused:
                HandleKey(e, text, lineH);
                e.Use();
                break;
        }
    }

    // ---- Keyboard ------------------------------------------------------------------------------------------

    private void HandleKey(Event e, Rect text, float lineH)
    {
        // AltGr (used for { } [ ] \ | @ ~ on many non-US keyboards) reaches Unity as Ctrl+Alt: it's typing, not a
        // shortcut. Real Ctrl+letter presses arrive as control characters, so they never type a letter here.
        bool altGr = e.control && e.alt;
        bool ctrl = (e.control || e.command) && !altGr;
        bool shift = e.shift;

        if (e.keyCode == KeyCode.None && (altGr || !ctrl))
        {
            char typed = e.character;
            if (typed != '\0' && !char.IsControl(typed))
            {
                if (typed == '}') AutoDedentBeforeBrace();
                Insert(typed.ToString(), merge: true);
            }
            return;
        }
        int pageLines = Math.Max(1, (int)(text.height / lineH) - 1);

        switch (e.keyCode)
        {
            case KeyCode.Escape: Unfocus(); return;

            case KeyCode.LeftArrow:
                if (HasSelection && !shift && !ctrl) Collapse(SelStart);
                else Move(ctrl ? WordLeft(_caret) : _caret - 1, shift);
                return;
            case KeyCode.RightArrow:
                if (HasSelection && !shift && !ctrl) Collapse(SelEnd);
                else Move(ctrl ? WordRight(_caret) : _caret + 1, shift);
                return;
            case KeyCode.UpArrow: MoveLines(-1, shift); return;
            case KeyCode.DownArrow: MoveLines(1, shift); return;
            case KeyCode.PageUp: MoveLines(-pageLines, shift); return;
            case KeyCode.PageDown: MoveLines(pageLines, shift); return;
            case KeyCode.Home:
                if (ctrl) Move(0, shift);
                else
                {
                    var (line, col) = LineCol(_caret);
                    int firstChar = FirstNonSpace(line);
                    Move(_lineStarts[line] + (col == firstChar ? 0 : firstChar), shift); // smart Home
                }
                return;
            case KeyCode.End:
                Move(ctrl ? Text.Length : _lineStarts[LineCol(_caret).line] + LineLength(LineCol(_caret).line), shift);
                return;

            case KeyCode.Backspace:
                if (HasSelection) Replace(SelStart, SelEnd, "");
                else if (_caret > 0)
                {
                    int from = ctrl ? WordLeft(_caret) : BackspaceTarget();
                    Replace(from, _caret, "", merge: !ctrl);
                }
                return;
            case KeyCode.Delete:
                if (HasSelection) Replace(SelStart, SelEnd, "");
                else if (_caret < Text.Length) Replace(_caret, ctrl ? WordRight(_caret) : _caret + 1, "", merge: !ctrl);
                return;

            case KeyCode.Return:
            case KeyCode.KeypadEnter:
                InsertNewLine();
                return;
            case KeyCode.Tab:
                if (shift) IndentLines(false);
                else if (HasSelection && LineCol(SelStart).line != LineCol(SelEnd).line) IndentLines(true);
                else
                {
                    int col = LineCol(_caret).col;
                    Insert(new string(' ', Indent - col % Indent));
                }
                return;
        }

        if (ctrl)
        {
            switch (e.keyCode)
            {
                case KeyCode.A: _anchor = 0; _caret = Text.Length; return;
                case KeyCode.C: if (HasSelection) GUIUtility.systemCopyBuffer = Text.Substring(SelStart, SelEnd - SelStart); return;
                case KeyCode.X:
                    if (HasSelection)
                    {
                        GUIUtility.systemCopyBuffer = Text.Substring(SelStart, SelEnd - SelStart);
                        Replace(SelStart, SelEnd, "");
                    }
                    return;
                case KeyCode.V:
                    string clip = GUIUtility.systemCopyBuffer;
                    if (!string.IsNullOrEmpty(clip)) Insert(Normalize(clip));
                    return;
                case KeyCode.Z: if (shift) Redo(); else Undo(); return;
                case KeyCode.Y: Redo(); return;
                case KeyCode.Slash: ToggleComment(); return;
                // Indent / unindent without Tab: Steam uses Shift+Tab for its overlay.
                case KeyCode.RightBracket: IndentLines(true); return;
                case KeyCode.LeftBracket: IndentLines(false); return;
            }
            return; // other Ctrl+key: ignore (don't type the letter)
        }

        // A typed character (IMGUI sends these as KeyDown with a character; Enter/Tab are handled above).
        char c = e.character;
        if (c != '\0' && !char.IsControl(c))
        {
            if (c == '}') AutoDedentBeforeBrace();
            Insert(c.ToString(), merge: true);
        }
    }

    private void Move(int index, bool extend)
    {
        _caret = Mathf.Clamp(index, 0, Text.Length);
        if (!extend) _anchor = _caret;
        _desiredCol = -1f;
        _revealCaret = true;
        ResetBlink();
    }

    private void Collapse(int index) => Move(index, false);

    private void MoveLines(int delta, bool extend)
    {
        var (line, col) = LineCol(_caret);
        if (_desiredCol < 0f) _desiredCol = col;
        int target = Mathf.Clamp(line + delta, 0, LineCount - 1);
        int newCol = Math.Min((int)_desiredCol, LineLength(target));
        _caret = _lineStarts[target] + newCol;
        if (!extend) _anchor = _caret;
        _revealCaret = true;
        ResetBlink();
    }

    // Backspace in leading spaces removes back to the previous indent stop.
    private int BackspaceTarget()
    {
        var (line, col) = LineCol(_caret);
        if (col > 0 && col <= FirstNonSpace(line)) // caret inside the leading spaces
        {
            int stop = (col - 1) / Indent * Indent;
            return _lineStarts[line] + stop;
        }
        return _caret - 1;
    }

    private void InsertNewLine()
    {
        var (line, col) = LineCol(HasSelection ? SelStart : _caret);
        string current = LineText(line);
        int indent = Math.Min(FirstNonSpace(line), col);
        string before = current.Substring(0, Math.Min(col, current.Length)).TrimEnd();
        if (before.EndsWith("{")) indent += Indent;
        Insert("\n" + new string(' ', indent));
    }

    // Typing `}` on a line that is only spaces: pull it back one indent level.
    private void AutoDedentBeforeBrace()
    {
        if (HasSelection) return;
        var (line, col) = LineCol(_caret);
        if (col < Indent || col != LineLength(line) || FirstNonSpace(line) != col) return;
        Replace(_caret - Indent, _caret, "", merge: true);
    }

    private void IndentLines(bool indent)
    {
        int startLine = LineCol(SelStart).line, endLine = LineCol(SelEnd).line;
        if (HasSelection && endLine > startLine && LineCol(SelEnd).col == 0) endLine--; // selection ends at a line start

        var sb = new StringBuilder(Text);
        int caretShift = 0, anchorShift = 0;
        for (int i = endLine; i >= startLine; i--)
        {
            int start = _lineStarts[i];
            if (indent)
            {
                sb.Insert(start, new string(' ', Indent));
                if (start <= _caret) caretShift += Indent;
                if (start <= _anchor) anchorShift += Indent;
            }
            else
            {
                int remove = Math.Min(Indent, FirstNonSpace(i));
                if (remove == 0) continue;
                sb.Remove(start, remove);
                if (start < _caret) caretShift -= Math.Min(remove, _caret - start);
                if (start < _anchor) anchorShift -= Math.Min(remove, _anchor - start);
            }
        }
        CommitEdit(sb.ToString(), _caret + caretShift, _anchor + anchorShift);
    }

    private void ToggleComment()
    {
        int startLine = LineCol(SelStart).line, endLine = LineCol(SelEnd).line;
        if (HasSelection && endLine > startLine && LineCol(SelEnd).col == 0) endLine--;

        bool allCommented = true;
        for (int i = startLine; i <= endLine; i++)
        {
            string t = LineText(i).TrimStart();
            if (t.Length > 0 && !t.StartsWith("//")) { allCommented = false; break; }
        }

        var sb = new StringBuilder(Text);
        int caretShift = 0, anchorShift = 0;
        for (int i = endLine; i >= startLine; i--)
        {
            int at = _lineStarts[i] + FirstNonSpace(i);
            if (allCommented)
            {
                string t = LineText(i).TrimStart();
                if (!t.StartsWith("//")) continue;
                int len = t.StartsWith("// ") ? 3 : 2;
                sb.Remove(at, len);
                if (at < _caret) caretShift -= Math.Min(len, _caret - at);
                if (at < _anchor) anchorShift -= Math.Min(len, _anchor - at);
            }
            else
            {
                if (LineText(i).Trim().Length == 0) continue;
                sb.Insert(at, "// ");
                if (at <= _caret) caretShift += 3;
                if (at <= _anchor) anchorShift += 3;
            }
        }
        CommitEdit(sb.ToString(), _caret + caretShift, _anchor + anchorShift);
    }

    // A whole-lines edit (indent, comment) as its own undo step; nothing is recorded if the text didn't change.
    private void CommitEdit(string next, int caret, int anchor)
    {
        if (next == Text) return;
        PushUndo();
        _lastTypeTime = 0f; // typing right after this starts a new undo step
        ApplyEdit(next, caret, anchor);
    }

    // ---- Editing core --------------------------------------------------------------------------------------

    private void Insert(string s, bool merge = false)
    {
        if (HasSelection) Replace(SelStart, SelEnd, s);
        else Replace(_caret, _caret, s, merge);
    }

    private void Replace(int from, int to, string with, bool merge = false)
    {
        from = Mathf.Clamp(from, 0, Text.Length);
        to = Mathf.Clamp(to, from, Text.Length);

        // Typing/backspacing in quick succession is one undo step.
        bool mergeable = merge && Time.realtimeSinceStartup - _lastTypeTime < 1f && _undo.Count > 0;
        if (!mergeable) PushUndo();
        _lastTypeTime = merge ? Time.realtimeSinceStartup : 0f;

        string next = Text.Substring(0, from) + with + Text.Substring(to);
        int caret = from + with.Length;
        ApplyEdit(next, caret, caret);
    }

    private void ApplyEdit(string text, int caret, int anchor)
    {
        Text = text;
        _redo.Clear();
        RebuildLines();
        _caret = Mathf.Clamp(caret, 0, Text.Length);
        _anchor = Mathf.Clamp(anchor, 0, Text.Length);
        _desiredCol = -1f;
        _revealCaret = true;
        ResetBlink();
        Changed?.Invoke();
    }

    private void PushUndo()
    {
        _undo.Add((Text, _caret));
        if (_undo.Count > MaxUndo) { _undo.RemoveAt(0); _undoTrimmed++; }
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Add((Text, _caret));
        var (text, caret) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Restore(text, caret);
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Add((Text, _caret));
        var (text, caret) = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Restore(text, caret);
    }

    private void Restore(string text, int caret)
    {
        Text = text;
        RebuildLines();
        _caret = _anchor = Mathf.Clamp(caret, 0, Text.Length);
        _lastTypeTime = 0f;
        _revealCaret = true;
        Changed?.Invoke();
    }

    // ---- Lines & positions ---------------------------------------------------------------------------------

    private void RebuildLines()
    {
        _lineStarts.Clear();
        _lineStartsInComment.Clear();
        _lineStarts.Add(0);
        for (int i = 0; i < Text.Length; i++)
            if (Text[i] == '\n') _lineStarts.Add(i + 1);

        _maxLineLength = 0;
        bool inComment = false;
        for (int i = 0; i < _lineStarts.Count; i++)
        {
            _maxLineLength = Math.Max(_maxLineLength, LineLength(i));
            _lineStartsInComment.Add(inComment);
            inComment = SyntaxHighlighter.EndsInBlockComment(LineText(i), inComment);
        }
    }

    private int LineLength(int line)
    {
        int start = _lineStarts[line];
        int end = line + 1 < _lineStarts.Count ? _lineStarts[line + 1] - 1 : Text.Length;
        return end - start;
    }

    private string LineText(int line) => Text.Substring(_lineStarts[line], LineLength(line));

    private int FirstNonSpace(int line)
    {
        string s = LineText(line);
        int i = 0;
        while (i < s.Length && s[i] == ' ') i++;
        return i;
    }

    private (int line, int col) LineCol(int index)
    {
        index = Mathf.Clamp(index, 0, Text.Length);
        int lo = 0, hi = _lineStarts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_lineStarts[mid] <= index) lo = mid; else hi = mid - 1;
        }
        return (lo, index - _lineStarts[lo]);
    }

    private int IndexAt(Vector2 mouse, Rect text, float lineH, float charW)
    {
        int line = Mathf.Clamp((int)((mouse.y - text.y + _scroll.y) / lineH), 0, LineCount - 1);
        int col = Mathf.Clamp(Mathf.RoundToInt((mouse.x - text.x - 4f + _scroll.x) / charW), 0, LineLength(line));
        return _lineStarts[line] + col;
    }

    private void RevealCaret(Rect text, float lineH, float charW)
    {
        _revealCaret = false;
        var (line, col) = LineCol(_caret);
        float y = line * lineH;
        if (y < _scroll.y) _scroll.y = y;
        else if (y + lineH > _scroll.y + text.height) _scroll.y = y + lineH - text.height;

        float x = col * charW;
        if (x < _scroll.x) _scroll.x = Math.Max(0f, x - charW * 8f);
        else if (x > _scroll.x + text.width - charW * 4f) _scroll.x = x - text.width + charW * 8f;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private int WordLeft(int i)
    {
        if (i <= 0) return 0;
        int orig = i;
        i--;
        while (i > 0 && char.IsWhiteSpace(Text[i]) && Text[i] != '\n') i--;
        // Stopped on a line break after skipping indentation: stop after it (the next press crosses the line).
        if (Text[i] == '\n' && i + 1 < orig) return i + 1;
        if (i > 0 && IsWordChar(Text[i])) { while (i > 0 && IsWordChar(Text[i - 1])) i--; }
        return i;
    }

    private int WordRight(int i)
    {
        int n = Text.Length;
        if (i >= n) return n;
        if (IsWordChar(Text[i])) { while (i < n && IsWordChar(Text[i])) i++; }
        else i++;
        while (i < n && Text[i] == ' ') i++;
        return i;
    }

    private void SelectWord(int index)
    {
        int s = index, e = index;
        while (s > 0 && IsWordChar(Text[s - 1])) s--;
        while (e < Text.Length && IsWordChar(Text[e])) e++;
        _anchor = s;
        _caret = e;
    }

    private void SelectLine(int line)
    {
        _anchor = _lineStarts[line];
        _caret = line + 1 < LineCount ? _lineStarts[line + 1] : Text.Length;
    }

    private void ResetBlink() => _blinkStart = Time.realtimeSinceStartup;

    private static string Normalize(string s) => (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");

    // ---- Styles --------------------------------------------------------------------------------------------

    internal static class Styles
    {
        public static float CharWidth = 8f, LineHeight = 18f;
        public static GUIStyle Background, CurrentLine, Selection, Caret, LineNumber, LineNumberActive;
        private static readonly Dictionary<TokenKind, GUIStyle> _tokens = new();
        private static Font _mono;
        private static bool _ready;

        public static void Ensure()
        {
            if (_ready && Background != null && Background.normal.background != null) return;
            _ready = true;

            _mono = LoadMonospaceFont(FontSize);
            CharWidth = MeasureCharWidth(_mono, FontSize);
            LineHeight = Mathf.Ceil(FontSize * 1.4f);

            Background = Solid(new Color(0.09f, 0.09f, 0.11f, 0.97f));
            CurrentLine = Solid(new Color(1f, 1f, 1f, 0.045f));
            Selection = Solid(new Color(0.23f, 0.40f, 0.70f, 0.55f));
            Caret = Solid(new Color(0.92f, 0.92f, 0.92f, 1f));
            LineNumber = Text(new Color(0.45f, 0.45f, 0.50f), TextAnchor.UpperRight);
            LineNumberActive = Text(new Color(0.80f, 0.80f, 0.85f), TextAnchor.UpperRight);

            _tokens.Clear();
            _tokens[TokenKind.Plain] = Text(Hex("#D4D4D4"));
            _tokens[TokenKind.Keyword] = Text(Hex("#569CD6"));
            _tokens[TokenKind.Control] = Text(Hex("#C586C0"));
            _tokens[TokenKind.Type] = Text(Hex("#4EC9B0"));
            _tokens[TokenKind.String] = Text(Hex("#CE9178"));
            _tokens[TokenKind.Number] = Text(Hex("#B5CEA8"));
            _tokens[TokenKind.Comment] = Text(Hex("#6A9955"));
            _tokens[TokenKind.Method] = Text(Hex("#DCDCAA"));
            _tokens[TokenKind.Helper] = Text(Hex("#9CDCFE"));
        }

        public static GUIStyle Token(TokenKind kind) => _tokens.TryGetValue(kind, out var s) ? s : _tokens[TokenKind.Plain];

        private static GUIStyle Text(Color color, TextAnchor align = TextAnchor.UpperLeft)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                font = _mono,
                fontSize = FontSize,
                alignment = align,
                wordWrap = false,
                richText = false,
                clipping = TextClipping.Overflow,
                padding = new RectOffset { left = 0, right = 0, top = 1, bottom = 0 },
                margin = new RectOffset { left = 0, right = 0, top = 0, bottom = 0 }
            };
            style.normal.textColor = color;
            return style;
        }

        // A plain coloured box (GUI.DrawTexture can't be used in this game, so solid areas are GUI.Box with a
        // one-pixel background texture).
        private static GUIStyle Solid(Color color)
        {
            var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            var style = new GUIStyle { border = new RectOffset { left = 0, right = 0, top = 0, bottom = 0 } };
            style.normal.background = tex;
            return style;
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;

        private static Font LoadMonospaceFont(int size)
        {
            foreach (var name in new[] { "Consolas", "Cascadia Mono", "Lucida Console", "Courier New" })
            {
                try
                {
                    var font = Font.CreateDynamicFontFromOSFont(name, size);
                    if (font != null)
                    {
                        font.hideFlags = HideFlags.HideAndDontSave;
                        return font;
                    }
                }
                catch { }
            }
            return null; // falls back to the default font (not monospace - positions will be approximate)
        }

        private static float MeasureCharWidth(Font font, int size)
        {
            if (font == null) return size * 0.6f;
            try
            {
                font.RequestCharactersInTexture("M", size, FontStyle.Normal);
                if (font.GetCharacterInfo('M', out CharacterInfo info, size, FontStyle.Normal) && info.advance > 0)
                {
#pragma warning disable CS0618 // `width` is the unrounded advance (`advance` is rounded to whole pixels)
                    float exact = info.width;
#pragma warning restore CS0618
                    return exact > 0f && Math.Abs(exact - info.advance) < 1f ? exact : info.advance;
                }
            }
            catch { }
            return size * 0.55f;
        }
    }
}

internal enum TokenKind { Plain, Keyword, Control, Type, String, Number, Comment, Method, Helper }

internal readonly struct Token
{
    public readonly int Start, Length;
    public readonly TokenKind Kind;
    public Token(int start, int length, TokenKind kind) { Start = start; Length = length; Kind = kind; }
}

// Small single-line C# highlighter (block comments carry over between lines via `inComment`).
internal static class SyntaxHighlighter
{
    private static readonly HashSet<string> Keywords = new()
    {
        "var", "new", "null", "true", "false", "this", "base", "public", "private", "protected", "internal", "static",
        "readonly", "const", "class", "struct", "enum", "interface", "void", "int", "uint", "long", "ulong", "short",
        "ushort", "byte", "sbyte", "float", "double", "decimal", "bool", "char", "string", "object", "dynamic", "is",
        "as", "typeof", "nameof", "sizeof", "default", "out", "ref", "in", "params", "using", "namespace", "async",
        "await", "override", "virtual", "abstract", "sealed", "get", "set", "value", "lock", "unsafe", "fixed"
    };

    private static readonly HashSet<string> ControlKeywords = new()
    {
        "if", "else", "for", "foreach", "while", "do", "switch", "case", "break", "continue", "return", "yield",
        "try", "catch", "finally", "throw", "goto", "when"
    };

    // Script helpers (ScriptGlobals) and the most-used game types.
    private static readonly HashSet<string> Helpers = new()
    {
        "Local", "Players", "Ship", "Hud", "IsHost", "InLobby", "InGame", "FindPlayer", "GetPlayer", "Log", "Notify",
        "Chat", "Delay", "Wait", "WaitUntil", "StartCoroutine", "StopToken"
    };

    private static readonly HashSet<string> Types = new()
    {
        "PlayerControl", "ShipStatus", "HudManager", "AmongUsClient", "GameManager", "MeetingHud", "NetworkedPlayerInfo",
        "Vector2", "Vector3", "Color", "Time", "Mathf", "Debug", "List", "Dictionary", "HashSet", "IEnumerator",
        "IEnumerable", "Task", "Math", "Random", "String", "Enumerable", "RoleTypes", "SystemTypes", "Palette"
    };

    public static List<Token> Tokenize(string s, bool inComment)
    {
        var tokens = new List<Token>();
        int i = 0, n = s.Length;

        if (inComment)
        {
            int end = s.IndexOf("*/", StringComparison.Ordinal);
            int len = end < 0 ? n : end + 2;
            tokens.Add(new Token(0, len, TokenKind.Comment));
            i = len;
        }

        while (i < n)
        {
            char c = s[i];
            if (c == ' ') { i++; continue; }

            if (c == '/' && i + 1 < n && s[i + 1] == '/') { tokens.Add(new Token(i, n - i, TokenKind.Comment)); break; }
            if (c == '/' && i + 1 < n && s[i + 1] == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                int len = end < 0 ? n - i : end + 2 - i;
                tokens.Add(new Token(i, len, TokenKind.Comment));
                i += len;
                continue;
            }

            if (c == '"' || c == '\'' || ((c == '$' || c == '@') && i + 1 < n && s[i + 1] == '"'))
            {
                int start = i;
                bool verbatim = c == '@' || (c == '$' && i + 2 < n && s[i + 1] == '@');
                if (c == '$' || c == '@') i++;
                if (i < n && s[i] == '@') i++;
                char quote = s[i];
                i++;
                while (i < n)
                {
                    if (!verbatim && s[i] == '\\') { i += 2; continue; }
                    if (s[i] == quote) { i++; break; }
                    i++;
                }
                tokens.Add(new Token(start, Math.Min(i, n) - start, TokenKind.String));
                continue;
            }

            if (char.IsDigit(c))
            {
                int start = i;
                while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] == '.' || s[i] == '_')) i++;
                tokens.Add(new Token(start, i - start, TokenKind.Number));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                string word = s.Substring(start, i - start);
                int j = i;
                while (j < n && s[j] == ' ') j++;
                bool call = j < n && s[j] == '(';

                TokenKind kind =
                    ControlKeywords.Contains(word) ? TokenKind.Control :
                    Keywords.Contains(word) ? TokenKind.Keyword :
                    Helpers.Contains(word) ? TokenKind.Helper :
                    Types.Contains(word) ? TokenKind.Type :
                    call ? TokenKind.Method :
                    TokenKind.Plain;
                tokens.Add(new Token(start, i - start, kind));
                continue;
            }

            // Punctuation/operators: group a run of them into one plain token.
            int p = i;
            while (i < n && s[i] != ' ' && !char.IsLetterOrDigit(s[i]) && s[i] != '_' && s[i] != '"' && s[i] != '\''
                   && !(s[i] == '/' && i + 1 < n && (s[i + 1] == '/' || s[i + 1] == '*'))
                   && !((s[i] == '$' || s[i] == '@') && i + 1 < n && s[i + 1] == '"'))
                i++;
            if (i == p) i++;
            tokens.Add(new Token(p, i - p, TokenKind.Plain));
        }
        return tokens;
    }

    // Whether a /* */ comment is still open at the end of this line.
    public static bool EndsInBlockComment(string s, bool inComment)
    {
        int i = 0;
        while (i < s.Length)
        {
            if (inComment)
            {
                int end = s.IndexOf("*/", i, StringComparison.Ordinal);
                if (end < 0) return true;
                inComment = false;
                i = end + 2;
                continue;
            }
            // Skip strings and char literals the same way Tokenize does, so a quote or /* inside them is ignored.
            if (s[i] == '\'')
            {
                i++;
                while (i < s.Length && s[i] != '\'') { if (s[i] == '\\') i++; i++; }
                i++;
                continue;
            }
            if (s[i] == '"' || ((s[i] == '$' || s[i] == '@') && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] == '@' || s[i + 1] == '$')))
            {
                bool verbatim = false;
                while (i < s.Length && (s[i] == '$' || s[i] == '@')) { if (s[i] == '@') verbatim = true; i++; }
                if (i >= s.Length || s[i] != '"') continue;
                i++;
                while (i < s.Length)
                {
                    if (verbatim && s[i] == '"' && i + 1 < s.Length && s[i + 1] == '"') { i += 2; continue; } // "" in @"..."
                    if (!verbatim && s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '"') break;
                    i++;
                }
                i++;
                continue;
            }
            if (s[i] == '/' && i + 1 < s.Length)
            {
                if (s[i + 1] == '/') return false;
                if (s[i + 1] == '*') { inComment = true; i += 2; continue; }
            }
            i++;
        }
        return inComment;
    }
}
