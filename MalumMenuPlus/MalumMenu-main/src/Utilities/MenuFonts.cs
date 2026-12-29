using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace MalumMenu;

// The menus' font (Themes tab): the normal one, one that comes with the menu, or a .ttf/.otf file from the shared Fonts
// folder. Both menus use the same choice: it's kept in a file next to that folder, and passed on through DataKey.
public static class MenuFonts
{
    // Made for this menu, sized to take as much room as the normal font
    public static readonly string[] Ours = { "Minecraft", "Bubble", "Rounded", "Sci-Fi", "Doodle" };

    private const string DataKey = "HydralumMenuFont";
    private const string Sample = "etaoin shrdlu cmETAOI NSHR 0123";
    private const int SampleSize = 64;

    public static string Dir => Path.Combine(ConfigFolders.Hydralum, "Fonts");
    private static string ChoiceFile => Path.Combine(ConfigFolders.Hydralum, "MenuFont.txt");
    // Exists only while a font is being loaded: a broken one that takes the game down isn't tried again
    private static string TryingFile => Path.Combine(ConfigFolders.Hydralum, "MenuFont.loading");

    private static readonly Dictionary<string, Font> _loaded = new();
    private static string[] _files = Array.Empty<string>();
    private static float _filesUntil;

    // The font files in the folder. Call it on Layout only, so the number of buttons can't change part-way through an event.
    public static string[] RefreshFiles()
    {
        if (Time.unscaledTime < _filesUntil) return _files;
        _filesUntil = Time.unscaledTime + 1f;
        try
        {
            _files = Directory.Exists(Dir)
                ? Directory.GetFiles(Dir).Select(Path.GetFileName).Where(IsFont).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray()
                : Array.Empty<string>();
        }
        catch { }
        return _files;
    }

    private static bool IsFont(string file) =>
        file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase);

    // Normal, ours, then the player's own
    public static string[] All() => new[] { "" }.Concat(Ours).Concat(_files).ToArray();

    public static string Name(string font) => font.Length == 0 ? "Normal" : Ours.Contains(font) ? font : Path.GetFileNameWithoutExtension(font);

    // ---- The choice -----------------------------------------------------------------------------------------

    public static string Chosen
    {
        get
        {
            if (AppDomain.CurrentDomain.GetData(DataKey) is string font) return font;

            font = "";
            try
            {
                if (File.Exists(ChoiceFile)) font = File.ReadAllText(ChoiceFile).Trim();
                if (File.Exists(TryingFile))
                {
                    MalumMenu.Log.LogWarning($"Menu font {font}: the game closed while loading it, so the menu went back to the normal font");
                    File.Delete(TryingFile);
                    font = "";
                    File.WriteAllText(ChoiceFile, font);
                }
            }
            catch { }
            AppDomain.CurrentDomain.SetData(DataKey, font);
            return font;
        }
    }

    // null when it worked, otherwise what went wrong
    public static string Choose(string font)
    {
        string wrong = null;
        if (font.Length > 0) Get(font, out wrong);
        if (wrong != null) return wrong;

        AppDomain.CurrentDomain.SetData(DataKey, font);
        try
        {
            Directory.CreateDirectory(ConfigFolders.Hydralum);
            File.WriteAllText(ChoiceFile, font);
        }
        catch { }
        return null;
    }

    private static IntPtr _skin;
    private static string _applied;
    private static Font _normal;

    // Puts the chosen font on this menu's own skin. Every style without a font of its own follows the skin's.
    public static void ApplyTo(GUISkin skin)
    {
        if (skin == null || Event.current == null || Event.current.type != EventType.Layout) return;
        string chosen = Chosen;
        if (skin.Pointer == _skin && chosen == _applied) return;

        if (skin.Pointer != _skin) _normal = skin.font;
        _skin = skin.Pointer;
        _applied = chosen;
        Font font = chosen.Length == 0 ? null : Get(chosen, out _);
        skin.font = font != null ? font : _normal;
        // Window titles are drawn after the menu is done, when the skin's font isn't in use any more, so they need their own
        skin.window.font = font;
    }

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            Process.Start("explorer.exe", Dir);
        }
        catch { }
    }

    // ---- Loading --------------------------------------------------------------------------------------------

    private static Font Get(string name, out string wrong)
    {
        wrong = null;
        if (_loaded.TryGetValue(name, out Font font) && font != null) return font;

        try
        {
            string file = FileOf(name);
            Directory.CreateDirectory(ConfigFolders.Hydralum);
            File.WriteAllText(TryingFile, name);
            try
            {
                font = Load(file);
                if (!Ours.Contains(name)) font = Resized(font, file) ?? font;
            }
            finally { File.Delete(TryingFile); }
            _loaded[name] = font;
            return font;
        }
        catch (Exception ex)
        {
            MalumMenu.Log.LogWarning($"Menu font {name}: {ex}");
            wrong = ex is InvalidOperationException ? ex.Message : "That font couldn't be loaded.";
            return null;
        }
    }

    // The file of a font. Unity only reads fonts from a file, so ours are written out first.
    public static string FileOf(string name)
    {
        if (!Ours.Contains(name))
        {
            string own = Path.Combine(Dir, name);
            return File.Exists(own) ? own : throw new InvalidOperationException("That font file isn't there any more.");
        }

        using Stream from = typeof(MenuFonts).Assembly.GetManifestResourceStream($"HydralumFont.{name}.ttf");
        if (from == null) throw new InvalidOperationException("That font isn't in this version of the menu.");
        string file = Path.Combine(Paths.CachePath, $"HydralumFont-{name}.ttf");
        using MemoryStream ours = new();
        from.CopyTo(ours);
        byte[] bytes = ours.ToArray();
        if (File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes)) return file;
        Directory.CreateDirectory(Paths.CachePath);
        File.WriteAllBytes(file, bytes);
        return file;
    }

    // Where Unity 2022.3 keeps these inside a font (64-bit)
    private const int FontToImpl = 0x48, ImplMode = 0xac, ImplData = 0xf8, ImplDataSize = 0x108, ImplDataBytes = 0x20, Dynamic = -2;
    private const int FontSize = 0x3c, ImplAscent = 0x1a0, ImplDescent = 0x1a4, ShellSize = 16;

    // How tall the normal font's text is and how much of that is below the line, for each unit of its size
    private const float NormalHeight = 1.117f, NormalBelow = 0.212f;

    // Unity makes two kinds of fonts from a script: from a file (which has the letters, but can't be drawn by IMGUI because it
    // isn't dynamic and has no texture), and from one of Windows' fonts (dynamic, but without letters of its own). So a
    // Windows one is lent the file's data and copied: Unity sets a copy up from its data, like a font that's part of the
    // game. Everything is checked first, so on another version of Unity this says no instead of breaking something.
    private static unsafe Font Load(string file)
    {
        if (IntPtr.Size != 8 || !Application.unityVersion.StartsWith("2022.3.", StringComparison.Ordinal))
            throw new InvalidOperationException("Menu fonts don't work with this version of the game yet.");

        byte[] bytes = File.ReadAllBytes(file);
        if (bytes.Length < 12) throw new InvalidOperationException("That font file can't be read.");

        Font letters = Keep(new Font(Path.GetFullPath(file)));
        Font shell = Keep(Font.CreateDynamicFontFromOSFont("Arial", ShellSize));
        byte* from = Impl(letters), to = Impl(shell);
        if (from == null || to == null || *(int*)(to + ImplMode) != Dynamic || *(long*)(to + ImplDataSize) != 0
            || *(long*)(from + ImplDataSize) != bytes.Length || *(byte**)(from + ImplData) == null
            || *(int*)*(byte**)(from + ImplData) != BitConverter.ToInt32(bytes, 0))
            throw new InvalidOperationException("Menu fonts don't work with this version of the game yet.");

        Font font;
        Swap(from + ImplData, to + ImplData);
        try { font = UnityEngine.Object.Instantiate((UnityEngine.Object)shell).TryCast<Font>(); }
        finally { Swap(from + ImplData, to + ImplData); }
        if (font == null) throw new InvalidOperationException("That font file can't be read.");

        SetBelowLine(font, bytes);

        // The copy draws with the shell's texture and material, so those have to stay. Never draw or measure anything with the
        // shell: its letters would land in that same texture and show up as stray lines around the copy's letters.
        Keep(font);
        Keep(font.material);
        Keep(font.material.GetTexture("_MainTex"));
        font.name = "Hydralum " + Path.GetFileNameWithoutExtension(file);
        return font;
    }

    // Text is as tall as its part above the line and its part below it (the tail of a y). Unity works out the first one but
    // leaves the second at 0 here, so buttons and labels would be too short and cut the bottom of the text off.
    private static unsafe void SetBelowLine(Font font, byte[] file)
    {
        byte* impl = Impl(font);
        if (impl == null) return;
        float above = *(float*)(impl + ImplAscent), below = *(float*)(impl + ImplDescent);
        if (*(int*)((byte*)font.m_CachedPtr + FontSize) != ShellSize || !(above > 0f && above < ShellSize * 3f) || !(below <= 0f && below > -ShellSize * 3f))
        {
            MalumMenu.Log.LogWarning("Menu font: couldn't set how tall its text is, so it can be cut off at the bottom");
            return;
        }
        // At least as tall as the normal font, so the menu keeps its size
        *(float*)(impl + ImplDescent) = Mathf.Min(-Below(file) * ShellSize, above - NormalHeight * ShellSize);
    }

    // How far a font's letters go below the line, for each unit of its size, from the font's file
    private static float Below(byte[] file)
    {
        int units = Table(file, "head"), sizes = Table(file, "hhea");
        if (units < 0 || sizes < 0 || units + 20 > file.Length || sizes + 8 > file.Length) return NormalBelow;
        int size = file[units + 18] << 8 | file[units + 19];
        int below = -(short)(file[sizes + 6] << 8 | file[sizes + 7]);
        return size > 0 && below >= 0 && below <= size * 2 ? below / (float)size : NormalBelow;
    }

    // Where a table of a font file starts, or -1
    private static int Table(byte[] file, string name)
    {
        int tables = file[4] << 8 | file[5];
        for (int i = 0; i < tables && 28 + i * 16 <= file.Length; i++)
        {
            int at = 12 + i * 16;
            if (file[at] != name[0] || file[at + 1] != name[1] || file[at + 2] != name[2] || file[at + 3] != name[3]) continue;
            long start = (long)file[at + 8] << 24 | (long)file[at + 9] << 16 | (long)file[at + 10] << 8 | file[at + 11];
            return start < file.Length ? (int)start : -1;
        }
        return -1;
    }

    private static unsafe byte* Impl(Font font) => font.m_CachedPtr == IntPtr.Zero ? null : *(byte**)(font.m_CachedPtr + FontToImpl);

    private static unsafe void Swap(byte* a, byte* b)
    {
        for (int i = 0; i < ImplDataBytes; i += 8) (*(long*)(a + i), *(long*)(b + i)) = (*(long*)(b + i), *(long*)(a + i));
    }

    private static T Keep<T>(T thing) where T : UnityEngine.Object
    {
        if (thing != null) thing.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        return thing;
    }

    private static float Width(Font font) => new GUIStyle { font = font, fontSize = SampleSize }.CalcSize(new GUIContent(Sample)).x;

    // Fonts differ a lot in how wide they are at the same size, and the menu's rows are made for the normal one. A font's file
    // says how many units its letters are measured in, so changing that number makes all of them bigger or smaller.
    // null when it's fine as it is, or can't be changed.
    private static Font Resized(Font font, string file)
    {
        try
        {
            float same = Width(font) / (Width(Font.CreateDynamicFontFromOSFont("Arial", 16)) * 1.06f);
            if (!(same > 1.02f || same < 0.85f) || same > 5f || same < 0.2f) return null;

            byte[] bytes = File.ReadAllBytes(file);
            if (bytes[0] != 0 || bytes[1] != 1) return null;       // only TrueType letters follow that number
            int tables = bytes[4] << 8 | bytes[5];
            for (int i = 0; i < tables; i++)
            {
                int at = 12 + i * 16;
                if (bytes[at] != 'h' || bytes[at + 1] != 'e' || bytes[at + 2] != 'a' || bytes[at + 3] != 'd') continue;
                int units = (bytes[at + 8] << 24 | bytes[at + 9] << 16 | bytes[at + 10] << 8 | bytes[at + 11]) + 18;
                int changed = Mathf.RoundToInt((bytes[units] << 8 | bytes[units + 1]) * same);
                if (changed < 16 || changed > 16384) return null;
                bytes[units] = (byte)(changed >> 8);
                bytes[units + 1] = (byte)changed;
                Directory.CreateDirectory(Paths.CachePath);
                string copy = Path.Combine(Paths.CachePath, "HydralumFont-own-Malum.ttf");
                File.WriteAllBytes(copy, bytes);
                return Load(copy);
            }
        }
        catch (Exception ex) { MalumMenu.Log.LogWarning($"Menu font {Path.GetFileName(file)}: couldn't change its size: {ex.Message}"); }
        return null;
    }
}
