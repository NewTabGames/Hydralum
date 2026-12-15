using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UnityEngine;

namespace HydralumScripting;

// The Library: shared scripts from the public GitHub repo NewTabGames/HydralumScripts.
//
// Every .cs file in the repo is listed (any folder), found through GitHub's public API. Each one's name is its
// file name and its description is the comment at the top of the file. Optionally, an index.json at the repo
// root overrides that with chosen names/descriptions/authors:
//   { "scripts": [ { "name": "...", "file": "scripts/Name.cs", "description": "...", "author": "..." } ] }
//
// Downloaded over HTTPS from raw.githubusercontent.com (no account, no credentials, nothing about the user is
// sent). A downloaded script is only ADDED to Saved, where its code can be read first. It never runs by itself:
// you press Run.
internal static partial class ScriptingConsoleUI
{
    private const string LibraryRepoUrl = "https://github.com/NewTabGames/HydralumScripts";
    private const string LibraryRawBase = "https://raw.githubusercontent.com/NewTabGames/HydralumScripts/HEAD/";
    private const string LibraryTreeUrl = "https://api.github.com/repos/NewTabGames/HydralumScripts/git/trees/HEAD?recursive=1";
    private const int MaxLibraryFiles = 200;
    private const int MaxLibraryScriptBytes = 256 * 1024;

    private sealed class LibraryEntry
    {
        public string Name, File, Description, Author;
    }

    private static bool _libraryOpen;
    private static bool _libraryLoading;
    private static string _libraryStatus;
    private static readonly List<LibraryEntry> _library = new();
    private static readonly HashSet<string> _libraryDownloading = new();
    private static Vector2 _libraryScroll;

    private static readonly HttpClient LibraryHttp = CreateLibraryClient();

    private static HttpClient CreateLibraryClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        // Generic client name only
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HydralumScripting/1.0");
        return http;
    }

    private static void OpenLibrary()
    {
        _libraryOpen = true;
        _selectedName = null;
        _selectedExample = -1;
        if (!_libraryLoading && _library.Count == 0) RefreshLibrary();
    }

    private static void RefreshLibrary()
    {
        if (_libraryLoading) return;
        _libraryLoading = true;
        _libraryStatus = "Loading the library...";

        Task.Run(async () =>
        {
            var entries = new List<LibraryEntry>();
            string status;
            try
            {
                // index.json if the repo has one (chosen names/descriptions); otherwise every .cs file in it
                var indexed = await TryLoadIndex();
                if (indexed != null && indexed.Count > 0) entries = indexed;
                else entries = await LoadFromRepoFiles();
                status = entries.Count == 0 ? "The library has no scripts yet." : null;
            }
            catch (LibraryEmptyException) { status = "The library is empty for now."; }
            catch (LibraryLimitedException) { status = "GitHub is limiting requests right now. Try again in a few minutes."; }
            catch (LibraryHttpException ex) { status = $"Couldn't load the library (GitHub said {ex.Code})."; }
            catch (TaskCanceledException) { status = "The library took too long to answer. Check your connection and try again."; }
            catch (HttpRequestException) { status = "Couldn't reach GitHub. Check your connection and try again."; }
            catch (JsonException) { status = "GitHub sent something unexpected. Try again later."; }
            catch (Exception ex) { status = $"Couldn't load the library: {ex.Message}"; }

            ScriptingPlugin.RunOnMainThread(() =>
            {
                _library.Clear();
                _library.AddRange(entries);
                _libraryStatus = status;
                _libraryLoading = false;
            });
        });
    }

    private sealed class LibraryEmptyException : Exception { }
    private sealed class LibraryLimitedException : Exception { }
    private sealed class LibraryHttpException : Exception
    {
        public readonly int Code;
        public LibraryHttpException(int code) { Code = code; }
    }

    // null when there's no index.json (or it's unusable) - the file listing is used then
    private static async Task<List<LibraryEntry>> TryLoadIndex()
    {
        using var response = await LibraryHttp.GetAsync(LibraryRawBase + "index.json");
        if (!response.IsSuccessStatusCode) return null;
        try { return ParseLibraryIndex(await response.Content.ReadAsStringAsync()); }
        catch (JsonException) { return null; }
    }

    // Every .cs file in the repo (GitHub's tree API; 60 requests an hour without an account, plenty for this),
    // each described by the comment at the top of the file
    private static async Task<List<LibraryEntry>> LoadFromRepoFiles()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LibraryTreeUrl);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await LibraryHttp.SendAsync(request);
        int code = (int)response.StatusCode;
        if (code == 409 || code == 404) throw new LibraryEmptyException(); // 409 = the repo has no commits yet
        if (code == 403 || code == 429) throw new LibraryLimitedException();
        if (!response.IsSuccessStatusCode) throw new LibraryHttpException(code);

        var list = new List<LibraryEntry>();
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            if (!doc.RootElement.TryGetProperty("tree", out var tree) || tree.ValueKind != JsonValueKind.Array) return list;
            foreach (var item in tree.EnumerateArray())
            {
                if (Str(item, "type") != "blob") continue;
                string path = Str(item, "path");
                if (!SafeRepoPath(path)) continue;
                list.Add(new LibraryEntry { Name = Clip(System.IO.Path.GetFileNameWithoutExtension(path), 60), File = path, Description = "", Author = "" });
                if (list.Count >= MaxLibraryFiles) break;
            }
        }
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        // Descriptions: the top comment of each file (raw.githubusercontent.com doesn't count against the API limit)
        var reads = new List<Task>();
        foreach (var e in list)
        {
            var entry = e;
            reads.Add(Task.Run(async () =>
            {
                try
                {
                    string code = await LibraryHttp.GetStringAsync(RawUrl(entry.File));
                    entry.Description = TopComment(code);
                }
                catch { }
            }));
        }
        await Task.WhenAll(reads);
        return list;
    }

    private static string RawUrl(string file)
        => LibraryRawBase + string.Join("/", Array.ConvertAll(file.Split('/'), Uri.EscapeDataString));

    // The // lines at the very top of a script, joined (the first ~300 characters)
    private static string TopComment(string code)
    {
        if (string.IsNullOrEmpty(code)) return "(empty file)";
        var sb = new System.Text.StringBuilder();
        foreach (var raw in code.TrimStart('\uFEFF').Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("//")) break;
            string text = line.TrimStart('/').Trim();
            if (text.Length == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(text);
            if (sb.Length >= 300) break;
        }
        return Clip(sb.ToString(), 300);
    }

    // Text from the repo is shown with rich text on: drop tags so a file can't restyle the window
    private static string PlainText(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "").Replace(">", "");

    // Reads index.json, keeping only entries whose file is a plain .cs path inside the repo
    private static List<LibraryEntry> ParseLibraryIndex(string json)
    {
        var list = new List<LibraryEntry>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("scripts", out var scripts) || scripts.ValueKind != JsonValueKind.Array) return list;

        foreach (var item in scripts.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            string file = Str(item, "file");
            if (!SafeRepoPath(file)) continue;
            string name = Str(item, "name");
            list.Add(new LibraryEntry
            {
                Name = string.IsNullOrWhiteSpace(name) ? System.IO.Path.GetFileNameWithoutExtension(file) : Clip(name, 60),
                File = file,
                Description = Clip(Str(item, "description"), 300),
                Author = Clip(Str(item, "author"), 40),
            });
            if (list.Count >= 500) break;
        }
        return list;
    }

    private static string Str(JsonElement obj, string key)
        => obj.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string Clip(string s, int max) => s == null ? "" : (s.Length > max ? s.Substring(0, max) : s);

    // "scripts/Name.cs" style: relative, .cs, no "..", no backslashes or URL tricks
    private static bool SafeRepoPath(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || file.Length > 200) return false;
        if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return false;
        if (file.StartsWith("/") || file.Contains("..") || file.Contains("\\") || file.Contains(":") || file.Contains("?") || file.Contains("#")) return false;
        foreach (char c in file)
            if (!(char.IsLetterOrDigit(c) || c == '/' || c == '_' || c == '-' || c == '.' || c == ' ')) return false;
        return true;
    }

    // Saves a library script into Saved and selects it there. It does NOT run.
    private static void DownloadLibraryScript(LibraryEntry entry)
    {
        if (!_libraryDownloading.Add(entry.File)) return;
        string url = RawUrl(entry.File);

        Task.Run(async () =>
        {
            string code = null, error = null;
            try
            {
                using var response = await LibraryHttp.GetAsync(url);
                if ((int)response.StatusCode == 403 || (int)response.StatusCode == 429) error = "GitHub is limiting requests right now. Try again in a few minutes.";
                else if (!response.IsSuccessStatusCode) error = $"GitHub said {(int)response.StatusCode}.";
                else
                {
                    byte[] bytes = await response.Content.ReadAsByteArrayAsync();
                    if (bytes.Length > MaxLibraryScriptBytes) error = "the file is too big to be a script.";
                    else code = System.Text.Encoding.UTF8.GetString(bytes).TrimStart('﻿');
                }
            }
            catch (TaskCanceledException) { error = "it took too long. Check your connection."; }
            catch (HttpRequestException) { error = "couldn't reach GitHub. Check your connection."; }
            catch (Exception ex) { error = ex.Message; }

            ScriptingPlugin.RunOnMainThread(() =>
            {
                _libraryDownloading.Remove(entry.File);
                if (error != null)
                {
                    AddOutput($"Couldn't download {entry.Name}: {error}");
                    return;
                }
                try
                {
                    string file = UniqueScriptName(entry.Name);
                    WriteScript(file, code);
                    ScanScripts(true);
                    _libraryOpen = false;
                    _selectedName = file;
                    _selectedExample = -1;
                    AddOutput($"Downloaded {entry.Name} into Saved as {file}. Read it first - it only runs when you press Run.");
                }
                catch (Exception ex) { AddOutput($"Couldn't save {entry.Name}: {ex.Message}"); }
            });
        });
    }

    private static void OpenLibraryOnGitHub()
    {
        try { Process.Start(new ProcessStartInfo(LibraryRepoUrl) { UseShellExecute = true }); }
        catch { Application.OpenURL(LibraryRepoUrl); }
    }

    // Shown in place of a script's details while the Library is open
    private static void DrawLibrary(Rect r)
    {
        float x = r.x, y = r.y;
        GUI.Label(new Rect(x, y, r.width, 24f), "<b>Library</b>   <color=#9A9A9A>scripts shared on GitHub</color>", _label);
        y += 26f;

        float bw3 = (r.width - 8f) / 3f;
        if (Btn(new Rect(x, y, bw3, Row), _libraryLoading ? "Loading..." : "Refresh", _richButton)) RefreshLibrary();
        if (Btn(new Rect(x + bw3 + 4f, y, bw3, Row), "Open on GitHub", _richButton)) OpenLibraryOnGitHub();
        if (Btn(new Rect(x + (bw3 + 4f) * 2, y, bw3, Row), "Close", _richButton)) _libraryOpen = false;
        y += Row + 6f;

        GUI.Label(new Rect(x, y, r.width, 22f), "<color=#9A9A9A>Download adds a script to Saved. It never runs until you press Run.</color>", _smallRich);
        y += 24f;

        var area = new Rect(x, y, r.width, Math.Max(40f, r.yMax - y));
        GUI.Box(area, GUIContent.none, _panel);
        if (!string.IsNullOrEmpty(_libraryStatus) || _library.Count == 0)
        {
            GUI.Label(new Rect(area.x + 10f, area.y + 8f, area.width - 20f, 60f), $"<color=#9A9A9A>{_libraryStatus ?? "Nothing here yet."}</color>", _helpText);
            if (_library.Count == 0) return;
            area.y += 40f;
            area.height -= 40f;
        }

        const float rowH = 58f;
        var inner = new Rect(area.x + 2f, area.y + 2f, area.width - 4f, area.height - 4f);
        var content = new Rect(0, 0, inner.width - 18f, Math.Max(inner.height, _library.Count * rowH));
        _libraryScroll = GUI.BeginScrollView(inner, _libraryScroll, content);
        for (int i = 0; i < _library.Count; i++)
        {
            var e = _library[i];
            float ry = i * rowH;
            const float dlW = 96f;
            string by = string.IsNullOrEmpty(e.Author) ? "" : $"  <color=#9A9A9A>by {PlainText(e.Author)}</color>";
            string folder = e.File.Contains("/") ? $"  <color=#777777>{PlainText(e.File.Substring(0, e.File.LastIndexOf('/')))}/</color>" : "";
            GUI.Label(new Rect(6f, ry + 2f, content.width - dlW - 16f, 22f), $"<b>{PlainText(e.Name)}</b>{by}{folder}", _label);
            string desc = string.IsNullOrEmpty(e.Description) ? "<color=#777777>No description</color>" : $"<color=#BBBBBB>{PlainText(e.Description)}</color>";
            GUI.Label(new Rect(6f, ry + 22f, content.width - dlW - 16f, 34f), desc, _smallRich);
            bool busy = _libraryDownloading.Contains(e.File);
            if (Btn(new Rect(content.width - dlW - 4f, ry + 12f, dlW, Row), busy ? "..." : "Download", _richButton) && !busy) DownloadLibraryScript(e);
        }
        GUI.EndScrollView();
    }
}
