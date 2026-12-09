using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace HydralumScripting;

// The Saved tab: scripts kept as .cs files in BepInEx/config/Hydralum/Scripts. Run them, load them into the
// Console editor (whose Save button then writes back to that file), rename, delete (moved to Scripts/.deleted,
// so nothing is lost for good), copy, import from the clipboard, or edit them in Notepad - a script open in the
// editor reloads by itself when its file changes, as long as you haven't changed it in the editor meanwhile.
internal static partial class ScriptingConsoleUI
{
    private sealed class SavedScript
    {
        public string Name, Path;   // Name includes ".cs"
        public DateTime Modified;
        public long Size;
    }

    private static readonly List<SavedScript> _scripts = new();
    private static float _nextScan;
    private static string _selectedName;
    private static int _selectedExample = -1; // index into Snippets.All (the built-in examples), -1 = none
    private static Vector2 _listScroll, _previewScroll;
    private static float _lastRowClick;
    private static string _lastRowClicked;

    // Preview of the selected file (re-read when the file changes).
    private static string[] _previewLines = Array.Empty<string>();
    private static string _previewFor;
    private static DateTime _previewTime;
    private static int _previewWidthChars;

    // Name prompt (Save as New / New from Clipboard / Rename).
    private enum Prompt { None, NewFromEditor, FromClipboard, FromExample, Rename }
    private static Prompt _prompt;
    private static readonly LineInput NameInput = new();
    private static string _promptError, _clipboardPending, _renameFrom;

    // "Click again to confirm" for Delete and overwriting a different file.
    private static string _confirmKey;
    private static float _confirmUntil;

    // The file the Console editor was loaded from or last saved to: its Save button writes back here.
    private static string _editingFile;
    private static string _editorTextAtLoad;
    private static DateTime _editingFileTime;
    private static float _nextExternalCheck;
    private static int _historyAtLink;     // editor undo position when it was linked to _editingFile
    private static bool _editingConflict;  // the file changed outside while the editor had its own changes

    private static string ScriptsDir => ScriptingPlugin.ScriptsFolder;
    private static string PathOf(string name) => System.IO.Path.Combine(ScriptsDir, name);
    private static SavedScript Selected => _selectedName == null ? null : _scripts.Find(s => s.Name == _selectedName);

    // ---- Files ---------------------------------------------------------------------------------------------

    // Main thread, from Update (cheap: one directory listing every 2 s while the console is shown).
    private static void ScanScripts(bool force = false)
    {
        if (!force && Time.realtimeSinceStartup < _nextScan) return;
        _nextScan = Time.realtimeSinceStartup + 2f;
        _scripts.Clear();
        try
        {
            Directory.CreateDirectory(ScriptsDir);
            foreach (var path in Directory.GetFiles(ScriptsDir, "*.cs"))
            {
                string name = System.IO.Path.GetFileName(path);
                if (name.StartsWith(".")) continue; // .console.cs is the editor's own autosave
                var info = new FileInfo(path);
                _scripts.Add(new SavedScript { Name = name, Path = path, Modified = info.LastWriteTime, Size = info.Length });
            }
        }
        catch (Exception ex) { ScriptingPlugin.Log.LogWarning($"Couldn't list saved scripts: {ex.Message}"); }
        _scripts.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        if (_selectedName != null && Selected == null) _selectedName = null;
    }

    // A script loaded in the editor was changed outside (e.g. in Notepad): reload it if the editor still holds
    // exactly what was loaded; otherwise just say so, and keep the editor's version.
    private static void CheckEditingFileChanged()
    {
        if (_editingFile == null) return;

        // Ctrl+Z went back past the load/save that linked the editor to this script: the editor no longer holds
        // that script, so Save must not write into it.
        if (Editor.HistoryPosition < _historyAtLink)
        {
            AddOutput($"The editor no longer holds {_editingFile} (undone) - Save will ask for a name.");
            _editingFile = null;
            _editingConflict = false;
            return;
        }

        if (Time.realtimeSinceStartup < _nextExternalCheck) return;
        _nextExternalCheck = Time.realtimeSinceStartup + 1f;
        try
        {
            string path = PathOf(_editingFile);
            if (!File.Exists(path)) return;
            var time = File.GetLastWriteTime(path);
            if (time == _editingFileTime) return;
            if (Editor.Text == _editorTextAtLoad)
            {
                string text = File.ReadAllText(path); // may throw while Notepad is mid-save: retried next poll
                Editor.SetText(text, undoable: true);
                _editorTextAtLoad = Editor.Text;
                _historyAtLink = Editor.HistoryPosition;
                _editingFileTime = time;
                AddOutput($"Reloaded {_editingFile} - it was changed outside the console.");
            }
            else
            {
                _editingFileTime = time;
                _editingConflict = true;
                AddOutput($"{_editingFile} was changed outside the console. The editor still has your version: Save now asks for a second click (the outside version is kept in Scripts/.deleted), or use Load into Editor (Saved tab) to take the new one.");
            }
        }
        catch { }
    }

    // replacedEditorText: the editor's text was just replaced by the file (Load / reload), so undoing past this
    // point means the editor no longer holds that script. For saves the editor's own history stays linked.
    private static void MarkEditing(string name, bool replacedEditorText = false)
    {
        bool sameFile = _editingFile == name;
        _editingFile = name;
        _editorTextAtLoad = Editor.Text;
        if (replacedEditorText) _historyAtLink = Editor.HistoryPosition;
        else if (!sameFile) _historyAtLink = 0;
        _editingConflict = false;
        try { _editingFileTime = File.GetLastWriteTime(PathOf(name)); } catch { }
    }

    // keepOld: first copy the file's current contents to Scripts/.deleted (when replacing something the user may
    // still want: a different script, or a version changed outside the console).
    private static void WriteScript(string name, string code, bool keepOld = false)
    {
        Directory.CreateDirectory(ScriptsDir);
        string path = PathOf(name);
        if (keepOld && File.Exists(path)) File.Copy(path, TrashPath(name, "replaced"));
        File.WriteAllText(path, code ?? "");
    }

    // A unique file name in Scripts/.deleted for an old copy of `name`.
    private static string TrashPath(string name, string why)
    {
        string trash = System.IO.Path.Combine(ScriptsDir, ".deleted");
        Directory.CreateDirectory(trash);
        string baseName = System.IO.Path.GetFileNameWithoutExtension(name) + "-" + why + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string path = System.IO.Path.Combine(trash, baseName + ".cs");
        for (int i = 2; File.Exists(path); i++) path = System.IO.Path.Combine(trash, $"{baseName}-{i}.cs");
        return path;
    }

    // Console tab's Save button: back to the file it came from, or ask for a name.
    private static void SaveFromConsole()
    {
        Editor.Unfocus();
        if (_editingFile != null && File.Exists(PathOf(_editingFile)))
        {
            try
            {
                WriteScript(_editingFile, Editor.Text, keepOld: _editingConflict);
                MarkEditing(_editingFile);
                AddOutput($"Saved {_editingFile}.");
                ScanScripts(true);
            }
            catch (Exception ex) { AddOutput($"Couldn't save {_editingFile}: {ex.Message}"); }
            return;
        }
        _tab = Tab.Saved;
        StartPrompt(Prompt.NewFromEditor, SuggestName());
    }

    private static string SuggestName()
    {
        for (int i = 1; i < 1000; i++)
        {
            string n = $"Script {i}";
            if (!File.Exists(PathOf(n + ".cs"))) return n;
        }
        return "Script";
    }

    private static void StartPrompt(Prompt prompt, string initial)
    {
        _prompt = prompt;
        _promptError = null;
        Editor.Unfocus();
        NameInput.Begin(initial);
    }

    private static void ClosePrompt()
    {
        _prompt = Prompt.None;
        _promptError = null;
        _clipboardPending = null;
        NameInput.Unfocus();
    }

    private static void SubmitPrompt()
    {
        string name = NameInput.Text.Trim();
        if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 3).TrimEnd();
        if (name.Length == 0) { _promptError = "Type a name first."; return; }
        if (name.StartsWith(".")) { _promptError = "Names can't start with a dot."; return; }

        string file = name + ".cs";
        bool sameFile = _prompt == Prompt.Rename && string.Equals(file, _renameFrom, StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(PathOf(file))) { _promptError = $"There's already a script called {name}."; return; }

        try
        {
            switch (_prompt)
            {
                case Prompt.NewFromEditor:
                    WriteScript(file, Editor.Text);
                    MarkEditing(file);
                    AddOutput($"Saved the editor's code as {file}. The Console's Save button now saves to it.");
                    break;
                case Prompt.FromClipboard:
                    WriteScript(file, _clipboardPending);
                    AddOutput($"Saved the clipboard as {file}.");
                    break;
                case Prompt.FromExample:
                    WriteScript(file, _clipboardPending);
                    AddOutput($"Saved the example as {file} - it's yours to change now.");
                    break;
                case Prompt.Rename:
                    if (_renameFrom == null || !File.Exists(PathOf(_renameFrom))) { _promptError = "That script is gone."; return; }
                    if (!string.Equals(file, _renameFrom, StringComparison.Ordinal))
                    {
                        if (sameFile) // only the letter case changes: Windows needs a two-step move
                        {
                            string tmp = PathOf(_renameFrom + ".renaming");
                            File.Move(PathOf(_renameFrom), tmp);
                            File.Move(tmp, PathOf(file));
                        }
                        else File.Move(PathOf(_renameFrom), PathOf(file));
                        if (_editingFile == _renameFrom) _editingFile = file;
                        AddOutput($"Renamed {_renameFrom} to {file}.");
                    }
                    break;
            }
        }
        catch (Exception ex) { _promptError = ex.Message; return; }

        _selectedName = file;
        _selectedExample = -1;
        ClosePrompt();
        ScanScripts(true);
    }

    private static void RunScript(SavedScript s)
    {
        try
        {
            string code = File.ReadAllText(s.Path); // always the file as it is now (e.g. just saved in Notepad)
            ScriptEngine.CompileAndRun(code, System.IO.Path.GetFileNameWithoutExtension(s.Name));
        }
        catch (Exception ex) { AddOutput($"Couldn't read {s.Name}: {ex.Message}"); }
    }

    private static void LoadIntoEditor(SavedScript s)
    {
        try
        {
            Editor.SetText(File.ReadAllText(s.Path), undoable: true);
            MarkEditing(s.Name, replacedEditorText: true);
            _tab = Tab.Console;
            ClosePrompt();
            AddOutput($"Loaded {s.Name} into the editor. Save writes back to it. (Ctrl+Z in the editor brings back what was there before - and unlinks it from {s.Name}.)");
        }
        catch (Exception ex) { AddOutput($"Couldn't read {s.Name}: {ex.Message}"); }
    }

    private static void OverwriteWithEditor(SavedScript s)
    {
        try
        {
            bool otherScript = s.Name != _editingFile || _editingConflict;
            WriteScript(s.Name, Editor.Text, keepOld: otherScript);
            MarkEditing(s.Name);
            AddOutput(otherScript
                ? $"Saved the editor's code into {s.Name} (its old version was kept in Scripts/.deleted)."
                : $"Saved the editor's code into {s.Name}.");
            ScanScripts(true);
        }
        catch (Exception ex) { AddOutput($"Couldn't save {s.Name}: {ex.Message}"); }
    }

    // Deleted scripts are moved to Scripts/.deleted (hidden from the list), never destroyed.
    private static void DeleteScript(SavedScript s)
    {
        try
        {
            File.Move(s.Path, TrashPath(s.Name, "deleted"));
            if (_editingFile == s.Name) _editingFile = null;
            _selectedName = null;
            AddOutput($"Deleted {s.Name} (a copy was moved to Scripts/.deleted in case you need it back).");
            ScanScripts(true);
        }
        catch (Exception ex) { AddOutput($"Couldn't delete {s.Name}: {ex.Message}"); }
    }

    private static void CopyScript(SavedScript s)
    {
        try
        {
            GUIUtility.systemCopyBuffer = File.ReadAllText(s.Path);
            AddOutput($"Copied {s.Name} to the clipboard.");
        }
        catch (Exception ex) { AddOutput($"Couldn't read {s.Name}: {ex.Message}"); }
    }

    private static void OpenInNotepad(SavedScript s)
    {
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{s.Path}\"") { UseShellExecute = true });
            AddOutput($"Opened {s.Name} in Notepad. Save it there and the console updates.");
        }
        catch (Exception ex) { AddOutput($"Couldn't open Notepad: {ex.Message}"); }
    }

    private static void OpenScriptsFolder()
    {
        try
        {
            Directory.CreateDirectory(ScriptsDir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{ScriptsDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { AddOutput($"Couldn't open the folder: {ex.Message}"); }
    }

    // ---- Drawing -------------------------------------------------------------------------------------------

    private static void DrawSaved(Rect body)
    {
        float x = body.x, y = body.y;

        // Toolbar.
        float bw = (body.width - 4f * 3) / 4f;
        if (Btn(new Rect(x, y, bw, Row), "Save Editor as New", _richButton)) StartPrompt(Prompt.NewFromEditor, SuggestName());
        if (Btn(new Rect(x + (bw + 4f), y, bw, Row), "New from Clipboard", _richButton))
        {
            string clip = GUIUtility.systemCopyBuffer;
            if (string.IsNullOrWhiteSpace(clip)) AddOutput("The clipboard is empty - copy some code first.");
            else
            {
                StartPrompt(Prompt.FromClipboard, "Pasted " + SuggestName().Replace("Script ", ""));
                _clipboardPending = clip;
            }
        }
        if (Btn(new Rect(x + (bw + 4f) * 2, y, bw, Row), "Open Folder", _richButton)) OpenScriptsFolder();
        if (Btn(new Rect(x + (bw + 4f) * 3, y, bw, Row), "Refresh", _richButton)) ScanScripts(true);
        y += Row + 6f;

        if (_prompt != Prompt.None) y = DrawPrompt(new Rect(x, y, body.width, Row)) + 6f;

        float listW = Mathf.Clamp(body.width * 0.34f, 170f, 300f);
        DrawScriptList(new Rect(x, y, listW, body.yMax - y));
        DrawScriptDetails(new Rect(x + listW + 8f, y, body.width - listW - 8f, body.yMax - y));
    }

    // Returns the y below the prompt (and its error line, if any).
    private static float DrawPrompt(Rect r)
    {
        string title = _prompt switch
        {
            Prompt.NewFromEditor => "Save the editor's code as:",
            Prompt.FromClipboard => "Name for the pasted code:",
            Prompt.FromExample => "Save the example as:",
            _ => $"Rename {System.IO.Path.GetFileNameWithoutExtension(_renameFrom ?? "")} to:"
        };
        const float titleW = 180f, okW = 64f, cancelW = 70f, extW = 26f;
        GUI.Label(new Rect(r.x, r.y + 4f, titleW, Row), title, _label);
        var box = new Rect(r.x + titleW, r.y, Math.Max(80f, r.width - titleW - extW - okW - cancelW - 12f), Row);
        var result = NameInput.Draw(box, _panel);
        GUI.Label(new Rect(box.xMax + 2f, r.y + 4f, extW, Row), "<color=#888888>.cs</color>", _label);
        bool ok = Btn(new Rect(box.xMax + extW + 4f, r.y, okW, Row), "<b>OK</b>", _richButton);
        bool cancel = Btn(new Rect(box.xMax + extW + 8f + okW, r.y, cancelW, Row), "Cancel", _richButton);

        if (result == LineInput.Result.Submit || ok) SubmitPrompt();
        else if (result == LineInput.Result.Cancel || cancel) ClosePrompt();

        float bottom = r.yMax;
        if (!string.IsNullOrEmpty(_promptError))
        {
            GUI.Label(new Rect(r.x + titleW, bottom + 2f, r.width - titleW, 22f), $"<color=#FF7070>{_promptError}</color>", _label);
            bottom += 24f;
        }
        return bottom;
    }

    private static void DrawScriptList(Rect r)
    {
        GUI.Box(r, GUIContent.none, _panel);
        var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
        const float rowH = 26f, headerH = 26f, emptyH = 52f;
        float scriptsH = _scripts.Count == 0 ? emptyH : _scripts.Count * rowH;
        float examplesTop = headerH + scriptsH + 8f;
        var content = new Rect(0, 0, inner.width - 18f, Math.Max(inner.height, examplesTop + headerH + Snippets.All.Length * rowH + 4f));

        _listScroll = GUI.BeginScrollView(inner, _listScroll, content);
        GUI.Label(new Rect(4f, 2f, content.width - 8f, headerH), "<b>Your scripts</b>", _label);
        if (_scripts.Count == 0)
        {
            GUI.Label(new Rect(4f, headerH, content.width - 8f, emptyH),
                "<color=#9A9A9A>None yet. Write code in the Console tab and press Save.</color>", _helpText);
        }
        for (int i = 0; i < _scripts.Count; i++)
        {
            var s = _scripts[i];
            var row = new Rect(2f, headerH + i * rowH, content.width - 4f, rowH - 2f);
            bool selected = s.Name == _selectedName;
            string label = System.IO.Path.GetFileNameWithoutExtension(s.Name) + (s.Name == _editingFile ? "  <color=#9A9A9A>(in editor)</color>" : "");

            var prev = GUI.backgroundColor;
            GUI.backgroundColor = selected ? new Color(0.2f, 0.2f, 0.2f) : ScriptingBridge.Theme(row.y);
            bool clicked = GUI.Button(row, label, _richListItem);
            GUI.backgroundColor = prev;

            if (clicked)
            {
                // A second click on the same row soon after opens it in the editor.
                bool doubleClick = _lastRowClicked == s.Name && Time.realtimeSinceStartup - _lastRowClick < 0.35f;
                _lastRowClicked = s.Name;
                _lastRowClick = Time.realtimeSinceStartup;
                _selectedName = s.Name;
                _selectedExample = -1;
                _confirmKey = null;
                if (doubleClick) LoadIntoEditor(s);
            }
        }

        // Built-in examples (read-only; Save as My Script makes an editable copy).
        GUI.Label(new Rect(4f, examplesTop, content.width - 8f, headerH), "<b>Examples</b>", _label);
        for (int i = 0; i < Snippets.All.Length; i++)
        {
            var row = new Rect(2f, examplesTop + headerH + i * rowH, content.width - 4f, rowH - 2f);
            bool selected = i == _selectedExample;
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = selected ? new Color(0.2f, 0.2f, 0.2f) : ScriptingBridge.Theme(row.y);
            bool clicked = GUI.Button(row, Snippets.All[i].name, _richListItem);
            GUI.backgroundColor = prev;
            if (clicked)
            {
                string key = "example:" + i;
                bool doubleClick = _lastRowClicked == key && Time.realtimeSinceStartup - _lastRowClick < 0.35f;
                _lastRowClicked = key;
                _lastRowClick = Time.realtimeSinceStartup;
                _selectedExample = i;
                _selectedName = null;
                _confirmKey = null;
                if (doubleClick) LoadExample(i);
            }
        }
        GUI.EndScrollView();
    }

    private static void DrawScriptDetails(Rect r)
    {
        if (_selectedExample >= 0 && _selectedExample < Snippets.All.Length)
        {
            DrawExampleDetails(_selectedExample, r);
            return;
        }

        var s = Selected;
        if (s == null)
        {
            GUI.Box(r, GUIContent.none, _panel);
            GUI.Label(new Rect(r.x + 10f, r.y + 8f, r.width - 20f, 60f),
                "<color=#9A9A9A>Pick a script or an example on the left.\nDouble-click one to open it in the editor.</color>", _helpText);
            return;
        }

        float x = r.x, y = r.y;
        string info = $"{Ago(s.Modified)}  ·  {Size(s.Size)}" + (s.Name == _editingFile ? "  ·  open in the editor" : "");
        GUI.Label(new Rect(x, y, r.width, 24f), $"<b>{System.IO.Path.GetFileNameWithoutExtension(s.Name)}</b>   <color=#9A9A9A>{info}</color>", _label);
        y += 26f;

        float bw3 = (r.width - 8f) / 3f;
        if (Btn(new Rect(x, y, bw3, Row), "<b>Run</b>", _richButton)) RunScript(s);
        if (Btn(new Rect(x + bw3 + 4f, y, bw3, Row), "Load into Editor", _richButton)) LoadIntoEditor(s);
        // Writing the editor's code over a different script asks for a second click.
        if (s.Name == _editingFile)
        {
            if (Btn(new Rect(x + (bw3 + 4f) * 2, y, bw3, Row), "Save Editor Here", _richButton)) OverwriteWithEditor(s);
        }
        else if (ConfirmBtn(new Rect(x + (bw3 + 4f) * 2, y, bw3, Row), "Save Editor Here", "overwrite:" + s.Name)) OverwriteWithEditor(s);
        y += Row + 4f;

        float bw4 = (r.width - 12f) / 4f;
        if (Btn(new Rect(x, y, bw4, Row), "Rename", _richButton))
        {
            _renameFrom = s.Name;
            StartPrompt(Prompt.Rename, System.IO.Path.GetFileNameWithoutExtension(s.Name));
        }
        if (ConfirmBtn(new Rect(x + bw4 + 4f, y, bw4, Row), "Delete", "delete:" + s.Name)) DeleteScript(s);
        if (Btn(new Rect(x + (bw4 + 4f) * 2, y, bw4, Row), "Copy Code", _richButton)) CopyScript(s);
        if (Btn(new Rect(x + (bw4 + 4f) * 3, y, bw4, Row), "Notepad", _richButton)) OpenInNotepad(s);
        y += Row + 6f;

        // Recent output, so a Run's result shows without leaving this tab.
        const float logH = 64f;
        DrawPreview(s.Path, s.Modified, () => File.ReadAllText(s.Path), new Rect(x, y, r.width, Math.Max(40f, r.yMax - y - logH - 4f)));
        DrawRecentOutput(new Rect(x, r.yMax - logH, r.width, logH));
    }

    private static void DrawExampleDetails(int i, Rect r)
    {
        var (name, code) = Snippets.All[i];
        float x = r.x, y = r.y;
        GUI.Label(new Rect(x, y, r.width, 24f), $"<b>{name}</b>   <color=#9A9A9A>built-in example</color>", _label);
        y += 26f;

        float bw3 = (r.width - 8f) / 3f;
        if (Btn(new Rect(x, y, bw3, Row), "<b>Run</b>", _richButton)) ScriptEngine.CompileAndRun(code, name);
        if (Btn(new Rect(x + bw3 + 4f, y, bw3, Row), "Load into Editor", _richButton)) LoadExample(i);
        if (Btn(new Rect(x + (bw3 + 4f) * 2, y, bw3, Row), "Save as My Script", _richButton))
        {
            StartPrompt(Prompt.FromExample, name);
            _clipboardPending = code;
        }
        y += Row + 6f;

        const float logH = 64f;
        DrawPreview("example:" + i, DateTime.MinValue, () => code, new Rect(x, y, r.width, Math.Max(40f, r.yMax - y - logH - 4f)));
        DrawRecentOutput(new Rect(x, r.yMax - logH, r.width, logH));
    }

    // Examples aren't linked to a file: the Console's Save asks for a name.
    private static void LoadExample(int i)
    {
        Editor.SetText(Snippets.All[i].code, undoable: true);
        _editingFile = null;
        _editingConflict = false;
        _tab = Tab.Console;
        ClosePrompt();
        AddOutput($"Loaded the \"{Snippets.All[i].name}\" example into the editor. Ctrl+Z there brings back what was there before.");
    }

    // key + stamp identify what's shown; read() is called again only when either changes.
    private static void DrawPreview(string key, DateTime stamp, Func<string> read, Rect r)
    {
        if (_previewFor != key || _previewTime != stamp)
        {
            _previewFor = key;
            _previewTime = stamp;
            try
            {
                string text = read().Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ");
                _previewLines = text.Split('\n');
                if (_previewLines.Length > 3000) Array.Resize(ref _previewLines, 3000);
            }
            catch (Exception ex) { _previewLines = new[] { "// Couldn't read the file: " + ex.Message }; }
            _previewWidthChars = 0;
            foreach (var l in _previewLines) _previewWidthChars = Math.Max(_previewWidthChars, l.Length);
            _previewScroll = Vector2.zero;
        }

        CodeEditor.Styles.Ensure();
        GUI.Box(r, GUIContent.none, CodeEditor.Styles.Background);
        float lineH = CodeEditor.Styles.LineHeight, charW = CodeEditor.Styles.CharWidth;
        var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
        var content = new Rect(0, 0, Math.Max(inner.width - 18f, _previewWidthChars * charW + 24f), Math.Max(inner.height, _previewLines.Length * lineH + 8f));

        _previewScroll = GUI.BeginScrollView(inner, _previewScroll, content);
        int first = Math.Max(0, (int)((_previewScroll.y - 4f) / lineH));
        int last = Math.Min(_previewLines.Length - 1, (int)((_previewScroll.y + inner.height) / lineH) + 1);
        for (int i = first; i <= last; i++)
            CodeEditor.DrawCodeLine(_previewLines[i], 8f, 4f + i * lineH);
        GUI.EndScrollView();
    }

    private static void DrawRecentOutput(Rect r)
    {
        GUI.Box(r, GUIContent.none, _panel);
        int n = Math.Min(3, _output.Count);
        if (n == 0)
        {
            GUI.Label(new Rect(r.x + 6f, r.y + 4f, r.width - 12f, 22f), "<color=#777777>Output shows here and in the Console tab.</color>", _label);
            return;
        }
        for (int i = 0; i < n; i++)
        {
            string text = _output[_output.Count - n + i].Text;
            GUI.Label(new Rect(r.x + 6f, r.y + 3f + i * 20f, r.width - 12f, 20f), text, _small);
        }
    }

    // A button that needs a second click within 3 seconds; shows "Click again" in between.
    private static bool ConfirmBtn(Rect r, string label, string key)
    {
        bool armed = _confirmKey == key && Time.realtimeSinceStartup < _confirmUntil;
        if (!Btn(r, armed ? "<color=#FF8080><b>Click again</b></color>" : label, _richButton)) return false;
        if (armed)
        {
            _confirmKey = null;
            return true;
        }
        _confirmKey = key;
        _confirmUntil = Time.realtimeSinceStartup + 3f;
        return false;
    }

    private static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalSeconds < 60) return "saved just now";
        if (d.TotalMinutes < 60) return $"saved {(int)d.TotalMinutes} min ago";
        if (d.TotalHours < 24) return $"saved {(int)d.TotalHours} h ago";
        return "saved " + t.ToString("MMM d, yyyy");
    }

    private static string Size(long bytes) => bytes < 1024 ? $"{bytes} B" : $"{bytes / 1024f:0.#} KB";
}
