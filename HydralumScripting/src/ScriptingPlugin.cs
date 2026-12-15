using System;
using System.Collections.Concurrent;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace HydralumScripting;

// Hydralum Scripting: optional add-on DLL that adds a C# script console to MalumMenu.
// MalumMenu finds it at runtime (see ScriptingBridge) and shows a Scripting tab with an Enable Scripting Console
// toggle; without this DLL that tab doesn't exist. There are no hotkeys - scripts only run from the console window.
[BepInPlugin(Id, "HydralumScripting", Version)]
[BepInProcess("Among Us.exe")]
public class ScriptingPlugin : BasePlugin
{
    public const string Id = "com.hydralum.scripting";
    public const string Version = "1.0.0";

    internal static new ManualLogSource Log;
    private static readonly ConcurrentQueue<Action> _mainThread = new();
    private static int _mainThreadId;

    public static bool IsMainThread => System.Threading.Thread.CurrentThread.ManagedThreadId == _mainThreadId;

    internal static ConfigEntry<string> ConsoleLayout;
    internal static ConfigEntry<string> CollapsedSections;

    public static string ScriptsFolder => Path.Combine(Paths.ConfigPath, "Hydralum", "Scripts");

    public override void Load()
    {
        Log = base.Log;
        _mainThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
        RoslynLoader.Install();
        ConsoleLayout = Config.Bind("Console", "Layout", "", "Scripting Console window position/size and editor split (saved automatically)");
        CollapsedSections = Config.Bind("Console", "CollapsedSections", "", "Saved tab sections you folded away (saved automatically)");
        // If a game update breaks this patch, the console still works - only "WASD doesn't walk while typing" is lost.
        try { new Harmony(Id).PatchAll(typeof(KeyboardJoystickPatch)); }
        catch (Exception ex) { Log.LogWarning($"Movement block while typing is unavailable: {ex.Message}"); }
        Log.LogInfo($"Hydralum Scripting {Version} loaded (Roslyn packed: {string.Join(", ", RoslynLoader.EmbeddedNames())})");
        AddComponent<ScriptingBehaviour>();
    }

    public static void RunOnMainThread(Action action) => _mainThread.Enqueue(action);

    internal static void DrainMainThread()
    {
        // Only what was queued before this frame's drain started: work posted while draining (e.g. a script
        // looping on `await Task.Yield()`) waits for the next frame instead of freezing the game.
        int n = _mainThread.Count;
        while (n-- > 0 && _mainThread.TryDequeue(out var action))
        {
            try { action(); }
            catch (Exception ex) { Log.LogError(ex); }
        }
    }

    // Script output: the console window's output panel plus the BepInEx log. Main thread only.
    public static void Output(string message)
    {
        // Scripts may call Log from a worker thread (e.g. inside Task.Run): hand it to the main thread.
        if (!IsMainThread) { RunOnMainThread(() => Output(message)); return; }
        Log.LogInfo(message);
        ScriptingConsoleUI.AddOutput(message);
    }
}

public class ScriptingBehaviour : MonoBehaviour
{
    public ScriptingBehaviour(IntPtr ptr) : base(ptr) { }

    // Shared with MalumMenu and HydraMenu (AppDomain data): while you type in the code editor their menu keys and
    // keybinds stay quiet, like they do while one of their own keybind buttons is waiting for a key.
    private const string TextInputDataKey = "HydralumTextInputActive";
    private static bool _publishedTyping;

    private void Update()
    {
        try
        {
            ScriptingPlugin.DrainMainThread();
            ScriptCoroutines.Update();
            ScriptingConsoleUI.Update();
        }
        finally { PublishTyping(); } // even if something above threw, the other menus get the right flag
    }

    private void OnGUI()
    {
        if (!ScriptingBridge.ShouldShow)
        {
            ScriptingBridge.ConsoleRect = default;
            return;
        }
        ScriptEngine.Warmup(); // first time the console opens: load the compiler in the background
        ScriptingConsoleUI.Draw();
        PublishTyping(); // clicking into / out of the editor takes effect this frame, not the next
    }

    private static void PublishTyping()
    {
        bool typing = ScriptingConsoleUI.IsTyping;
        if (typing == _publishedTyping) return;
        _publishedTyping = typing;
        try { AppDomain.CurrentDomain.SetData(TextInputDataKey, typing); } catch { }
    }

    private void OnApplicationQuit() => ScriptingConsoleUI.FlushSave();

    private void OnDestroy()
    {
        ScriptingConsoleUI.FlushSave();
        // Never leave the other menus' keys switched off.
        _publishedTyping = false;
        try { AppDomain.CurrentDomain.SetData(TextInputDataKey, false); } catch { }
    }
}
