using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace HydralumScripting;

// Import / Export .cs files with the normal Windows Open and Save As windows (comdlg32). Each window runs on its
// own thread, so the game keeps going while it's open; the result comes back to the main thread. Imported files
// are copied into the Scripts folder and only listed - nothing runs until you press Run.
internal static partial class ScriptingConsoleUI
{
    private static volatile bool _fileDialogOpen;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public string lpstrFilter;
        public string lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public IntPtr lpstrFile;
        public int nMaxFile;
        public string lpstrFileTitle;
        public int nMaxFileTitle;
        public string lpstrInitialDir;
        public string lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public string lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public string lpTemplateName;
        public IntPtr pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetOpenFileNameW")]
    private static extern bool GetOpenFileName(ref OpenFileName ofn);

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetSaveFileNameW")]
    private static extern bool GetSaveFileName(ref OpenFileName ofn);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    private const int OFN_OVERWRITEPROMPT = 0x2, OFN_NOCHANGEDIR = 0x8, OFN_PATHMUSTEXIST = 0x800, OFN_FILEMUSTEXIST = 0x1000, OFN_EXPLORER = 0x80000;
    private const string CsFilter = "C# scripts (*.cs)\0*.cs\0All files (*.*)\0*.*\0\0";
    private const int MaxPath = 4096;

    // Shows the window on its own STA thread; `done` gets the chosen path (null if cancelled) on the main thread.
    private static void ShowFileDialog(bool save, string title, string initialDir, string defaultName, Action<string> done)
    {
        if (_fileDialogOpen)
        {
            AddOutput("A file window is already open.");
            return;
        }
        if (Environment.OSVersion.Platform != PlatformID.Win32NT)
        {
            AddOutput("File windows only work on Windows. Use Open Folder and copy files there instead.");
            return;
        }

        IntPtr owner = IntPtr.Zero;
        try { owner = GetActiveWindow(); } catch { }
        _fileDialogOpen = true;

        var thread = new Thread(() =>
        {
            string result = null;
            string error = null;
            IntPtr buffer = Marshal.AllocHGlobal(MaxPath * 2);
            try
            {
                // Zeroed, with the suggested file name (Save As) at the start
                var zeros = new byte[MaxPath * 2];
                Marshal.Copy(zeros, 0, buffer, zeros.Length);
                if (!string.IsNullOrEmpty(defaultName))
                {
                    char[] name = defaultName.ToCharArray();
                    Marshal.Copy(name, 0, buffer, Math.Min(name.Length, MaxPath - 1));
                }

                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    hwndOwner = owner,
                    lpstrFilter = CsFilter,
                    nFilterIndex = 1,
                    lpstrFile = buffer,
                    nMaxFile = MaxPath,
                    lpstrInitialDir = initialDir,
                    lpstrTitle = title,
                    lpstrDefExt = "cs",
                    Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
                };
                bool ok = save ? GetSaveFileName(ref ofn) : GetOpenFileName(ref ofn);
                if (ok) result = Marshal.PtrToStringUni(buffer);
            }
            catch (Exception ex) { error = ex.Message; }
            finally { Marshal.FreeHGlobal(buffer); }

            ScriptingPlugin.RunOnMainThread(() =>
            {
                _fileDialogOpen = false;
                if (error != null) AddOutput($"Couldn't open the file window: {error}");
                else done(string.IsNullOrEmpty(result) ? null : result);
            });
        });
        thread.IsBackground = true;
        // Always true in game (PC only); the check just tells the compiler this Windows-only call is guarded
        if (OperatingSystem.IsWindows())
        {
            try { thread.SetApartmentState(ApartmentState.STA); } catch { }
        }
        thread.Start();
    }

    // Import .cs: copies the picked file into the Scripts folder (a new name if one is taken) and selects it
    private static void ImportScriptFile()
    {
        ShowFileDialog(false, "Import a C# script", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), null, path =>
        {
            if (path == null) return;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > 1024 * 1024)
                {
                    AddOutput($"{info.Name} is over 1 MB - that's not a script.");
                    return;
                }
                string code = File.ReadAllText(path);
                string file = UniqueScriptName(Path.GetFileNameWithoutExtension(path));
                WriteScript(file, code);
                _selectedName = file;
                _selectedExample = -1;
                ScanScripts(true);
                AddOutput($"Imported {info.Name} as {file}. It hasn't run - press Run when you want it to.");
            }
            catch (Exception ex) { AddOutput($"Couldn't import that file: {ex.Message}"); }
        });
    }

    // Export .cs: saves a copy of a saved script wherever you pick
    private static void ExportScriptFile(SavedScript s)
    {
        string code;
        try { code = File.ReadAllText(s.Path); }
        catch (Exception ex) { AddOutput($"Couldn't read {s.Name}: {ex.Message}"); return; }

        ShowFileDialog(true, $"Export {s.Name}", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), s.Name, path =>
        {
            if (path == null) return;
            try
            {
                File.WriteAllText(path, code);
                AddOutput($"Exported {s.Name} to {path}.");
            }
            catch (Exception ex) { AddOutput($"Couldn't export {s.Name}: {ex.Message}"); }
        });
    }

    // "Name.cs", or "Name (2).cs" and so on if that's taken. Strips anything Windows won't allow in a file name.
    private static string UniqueScriptName(string baseName)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
        baseName = baseName.Trim().TrimStart('.');
        if (baseName.Length == 0) baseName = "Imported";
        if (baseName.Length > 60) baseName = baseName.Substring(0, 60);

        string file = baseName + ".cs";
        for (int i = 2; File.Exists(PathOf(file)) && i < 1000; i++) file = $"{baseName} ({i}).cs";
        return file;
    }
}
