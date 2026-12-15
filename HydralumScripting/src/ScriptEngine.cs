using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using BepInEx;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace HydralumScripting;

// One variable kept in the session (for the Variables view).
public readonly struct SessionVariable
{
    public readonly string Name;
    public readonly string Type;
    public readonly string Value;

    public SessionVariable(string name, string type, string value)
    {
        Name = name;
        Type = type;
        Value = value;
    }
}

// Compiles C# with Roslyn's scripting API and runs it as one continuing session: variables and functions a
// script declares stay available to the next run (like a REPL) until Reset Env.
//
// Threads: compiling is slow and touches no game objects, so it runs on a worker thread. Running touches IL2CPP
// game objects, which only the Unity main thread may do, so the compiled script is queued back to the main
// thread. While a script runs, a SynchronizationContext that posts to the main thread is installed, so code after
// `await` also continues on the main thread.
internal static class ScriptEngine
{
    private static ScriptOptions _options;
    private static readonly object _optionsLock = new();

    private static ScriptState<object> _state;   // the session; null = fresh
    private static int _generation;              // bumped by Reset, so a compile started before it is dropped
    private static CancellationTokenSource _cts = new();
    private static readonly ScriptGlobals _globals = new();
    private static int _pendingAsync;            // scripts still running after an await
    private static bool _warmupStarted;

    public static bool IsCompiling { get; private set; }
    public static int RunningCount => _pendingAsync + ScriptCoroutines.Count;
    // Each run keeps the token that was current when it started (AsyncLocal flows through its awaits), so Stop All
    // stops it even though Stop All immediately swaps in a fresh token for later runs.
    private static readonly AsyncLocal<CancellationToken?> _runToken = new();
    public static CancellationToken StopToken => _runToken.Value ?? _cts.Token;

    // Several scripts started together (the Saved tab's Run Checked, or a Run while another script is still
    // compiling): compiled one after another as each compile finishes. Each one then runs - and keeps running,
    // if it waits or loops - alongside the others. Main thread only.
    private static readonly Queue<(string code, string label)> _runQueue = new();
    public static int QueuedCount => _runQueue.Count;

    public static void Enqueue(string code, string label) => _runQueue.Enqueue((code, label));

    // Called every frame (ScriptingConsoleUI.Update): starts the next queued script once the compiler is free
    public static void PumpQueue()
    {
        if (IsCompiling || _runQueue.Count == 0) return;
        var (code, label) = _runQueue.Dequeue();
        CompileAndRun(code, label);
    }

    // ---- Session -------------------------------------------------------------------------------------------

    public static void Reset()
    {
        _state = null;
        _generation++;
        ScriptingPlugin.Output("Environment reset: all script variables and functions were cleared.");
    }

    // Stops every script that is waiting (await Delay / coroutines). A script that never yields can't be stopped.
    public static void StopAll()
    {
        int stopped = RunningCount + _runQueue.Count;
        _runQueue.Clear(); // queued scripts that haven't started yet don't start either
        var old = _cts;
        _cts = new CancellationTokenSource();
        ScriptCoroutines.StopAll();
        try { old.Cancel(); }
        catch (AggregateException ex) { ScriptingPlugin.Output($"A script's stop callback failed: {ex.InnerException?.Message}"); }
        old.Dispose();
        ScriptingPlugin.Output(stopped == 0 ? "Nothing was running." : $"Stopped {stopped} running script(s).");
    }

    // Number of distinct variables (cached per session state; shown on the Variables tab).
    private static ScriptState<object> _countedState;
    private static int _variableCount;
    public static int VariableCount
    {
        get
        {
            if (!ReferenceEquals(_countedState, _state))
            {
                _countedState = _state;
                _variableCount = _state == null ? 0 : _state.Variables.Select(v => v.Name).Distinct().Count();
            }
            return _variableCount;
        }
    }

    public static List<SessionVariable> GetVariables()
    {
        var list = new List<SessionVariable>();
        if (_state == null) return list;

        // A later declaration with the same name hides the earlier one; show only the newest of each.
        var seen = new HashSet<string>();
        foreach (var v in _state.Variables.Reverse())
        {
            if (!seen.Add(v.Name)) continue;
            string value;
            try { value = Format(v.Value, 0, 80, enumerateLazy: false); }
            catch (Exception ex) { value = $"<{ex.GetType().Name}>"; }
            list.Add(new SessionVariable(v.Name, ShortTypeName(v.Type), value));
        }
        list.Reverse();
        return list;
    }

    // ---- References ----------------------------------------------------------------------------------------

    // Builds the reference list once: the .NET runtime, BepInEx, every interop (game/Unity) assembly and the
    // plugins (so scripts can also use MalumMenu / Hydra types). Deduped by assembly name, first one wins.
    private static ScriptOptions GetOptions()
    {
        lock (_optionsLock)
        {
            if (_options != null) return _options;

            var paths = new List<string>();
            string runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDir)) paths.AddRange(Directory.GetFiles(runtimeDir, "*.dll"));
            paths.AddRange(SafeFiles(Paths.BepInExAssemblyDirectory));
            paths.AddRange(SafeFiles(Path.Combine(Paths.BepInExRootPath, "interop")));
            paths.AddRange(SafeFiles(Paths.PluginPath, SearchOption.AllDirectories));

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var refs = new List<MetadataReference>();

            // Assemblies already loaded come first, so scripts compile against the exact copies that will run (a
            // stale duplicate in a plugin subfolder can't win). Roslyn itself (loaded from memory) has no Location.
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic || string.IsNullOrEmpty(a.Location)) continue;
                string n = a.GetName().Name;
                if (n == null || !seen.Add(n)) continue;
                try { refs.Add(MetadataReference.CreateFromFile(a.Location)); } catch { }
            }

            foreach (var path in paths)
            {
                AssemblyName name;
                try { name = AssemblyName.GetAssemblyName(path); }
                catch { continue; } // native DLL (or not .NET) - not a reference
                if (name.Name == null || !seen.Add(name.Name)) continue;
                try { refs.Add(MetadataReference.CreateFromFile(path)); } catch { }
            }

            _options = ScriptOptions.Default
                .WithReferences(refs)
                .WithImports(DefaultImports)
                .WithAllowUnsafe(true)
                .WithEmitDebugInformation(true)  // gives runtime errors their script line number...
                .WithFileEncoding(System.Text.Encoding.UTF8); // ...which Roslyn only allows when the source has an encoding

            ScriptingPlugin.Log.LogInfo($"Script references: {refs.Count} assemblies");
            return _options;
        }
    }

    // `using` lines every script gets for free (listed in the console's Help).
    public static readonly string[] DefaultImports =
    {
        "System", "System.Linq", "System.Collections", "System.Collections.Generic", "System.Threading.Tasks",
        "UnityEngine", "AmongUs.GameOptions", "AmongUs.Data", "InnerNet"
    };

    private static IEnumerable<string> SafeFiles(string dir, SearchOption option = SearchOption.TopDirectoryOnly)
    {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dll", option) : Array.Empty<string>(); }
        catch { return Array.Empty<string>(); }
    }

    // Loads the references and compiles a trivial script in the background the first time the console opens,
    // so the user's first real run doesn't pay Roslyn's start-up cost.
    public static void Warmup()
    {
        if (_warmupStarted) return;
        _warmupStarted = true;
        Task.Run(() =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                var problem = CSharpScript.Create<object>("0", GetOptions().WithFilePath("warmup"), typeof(ScriptGlobals))
                    .Compile().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                long ms = sw.ElapsedMilliseconds;
                ScriptingPlugin.RunOnMainThread(() => ScriptingPlugin.Output(problem == null
                    ? $"Compiler ready ({ms} ms)."
                    : $"Compiler started but can't compile scripts: {problem.GetMessage()}"));
            }
            catch (Exception ex)
            {
                ScriptingPlugin.RunOnMainThread(() => ScriptingPlugin.Output($"Compiler failed to start: {ex.GetBaseException().Message}"));
            }
        });
    }

    // ---- Compile & run -------------------------------------------------------------------------------------

    // Main thread. `label` names the script in the output (and in error line numbers).
    public static void CompileAndRun(string code, string label)
    {
        if (IsCompiling)
        {
            ScriptingPlugin.Output("Still compiling the previous script - try again in a moment.");
            return;
        }
        if (string.IsNullOrWhiteSpace(code))
        {
            ScriptingPlugin.Output($"[{label}] Nothing to run.");
            return;
        }

        IsCompiling = true;
        var baseState = _state;
        int generation = _generation;

        Task.Run(() =>
        {
            try
            {
                var options = GetOptions().WithFilePath(label);
                var sw = Stopwatch.StartNew();
                Script<object> script = baseState == null
                    ? CSharpScript.Create<object>(code, options, typeof(ScriptGlobals))
                    : baseState.Script.ContinueWith<object>(code, options);
                var errors = script.Compile().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                if (errors.Count == 0) PreloadUsedAssemblies(script);
                long compileMs = sw.ElapsedMilliseconds;

                ScriptingPlugin.RunOnMainThread(() =>
                {
                    IsCompiling = false;
                    if (errors.Count > 0)
                    {
                        ScriptingPlugin.Output($"[{label}] {errors.Count} compile error(s):");
                        foreach (var e in errors.Take(20)) ScriptingPlugin.Output("  " + FormatDiagnostic(e));
                        return;
                    }
                    if (generation != _generation)
                    {
                        ScriptingPlugin.Output($"[{label}] The environment was reset while compiling - run it again.");
                        return;
                    }
                    Execute(script, baseState, label, compileMs, generation);
                });
            }
            catch (Exception ex)
            {
                ScriptingPlugin.RunOnMainThread(() =>
                {
                    IsCompiling = false;
                    ScriptingPlugin.Output($"[{label}] Compiler failed: {ex.GetBaseException().Message}");
                });
            }
        });
    }

    // Main thread only.
    private static void Execute(Script<object> script, ScriptState<object> baseState, string label, long compileMs, int generation)
    {
        var sw = Stopwatch.StartNew();
        Task<ScriptState<object>> task;

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(MainThreadContext.Instance);
        var token = _cts.Token;
        _runToken.Value = token; // captured by the script's async code; cleared again below
        try
        {
            task = baseState == null
                ? script.RunAsync(_globals, _ => true, token)
                : script.RunFromAsync(baseState, _ => true, token);
        }
        catch (Exception ex)
        {
            ScriptingPlugin.Output($"[{label}] Error: {FormatException(ex, label)}");
            return;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            _runToken.Value = null;
        }

        if (task.IsCompleted)
        {
            Finish(task, baseState, label, $"compile {compileMs} ms, run {sw.ElapsedMilliseconds} ms", generation);
            return;
        }

        // The script is awaiting (e.g. `await Delay(2)`); its code resumes on the main thread via MainThreadContext.
        _pendingAsync++;
        ScriptingPlugin.Output($"[{label}] Running... (Stop All cancels it)");
        task.ContinueWith(t => ScriptingPlugin.RunOnMainThread(() =>
        {
            _pendingAsync = Math.Max(0, _pendingAsync - 1);
            Finish(t, baseState, label, $"finished after {sw.Elapsed.TotalSeconds:0.0} s", generation);
        }), TaskScheduler.Default);
    }

    // Main thread only.
    private static void Finish(Task<ScriptState<object>> task, ScriptState<object> baseState, string label, string timing, int generation)
    {
        if (task.IsCanceled)
        {
            ScriptingPlugin.Output($"[{label}] Stopped.");
            return;
        }
        if (task.IsFaulted)
        {
            ScriptingPlugin.Output($"[{label}] Error: {FormatException(task.Exception, label)}");
            return;
        }

        var state = task.Result;

        // Keep the session moving forward - unless another run already replaced the state this one started from
        // (a long-running script finishing after newer runs); its variables are then dropped, the newer ones stay.
        if (generation == _generation && ReferenceEquals(_state, baseState)) _state = state; // never undo a Reset Env

        if (state.Exception != null)
        {
            if (state.Exception is OperationCanceledException)
                ScriptingPlugin.Output($"[{label}] Stopped.");
            else
                ScriptingPlugin.Output($"[{label}] Error: {FormatException(state.Exception, label)}");
            return;
        }

        // A coroutine: an IEnumerator, or an `IEnumerable` iterator method (which needs GetEnumerator() first).
        var rv = state.ReturnValue;
        if (ScriptCoroutines.TryGetRoutine(rv, out var routine))
        {
            ScriptCoroutines.Start(routine, label);
            ScriptingPlugin.Output($"[{label}] Started a coroutine ({timing}). Stop All cancels it.");
        }
        else if (rv != null)
        {
            string text;
            try { text = Format(rv, 0, 600); }
            catch (Exception ex) { text = $"<couldn't show the result: {FormatException(ex, label)}>"; }
            ScriptingPlugin.Output($"[{label}] Result: {text}  ({timing})");
        }
        else
        {
            ScriptingPlugin.Output($"[{label}] Done  ({timing})");
        }
    }

    // ---- Formatting ----------------------------------------------------------------------------------------

    private static string FormatDiagnostic(Diagnostic d)
    {
        var pos = d.Location.GetLineSpan().StartLinePosition;
        return d.Location.IsInSource ? $"Line {pos.Line + 1}, col {pos.Character + 1}: {d.GetMessage()}" : d.GetMessage();
    }

    private static readonly Regex LineRegex = new(@":line (\d+)", RegexOptions.Compiled);

    public static string FormatException(Exception ex, string label)
    {
        var inner = ex;
        while ((inner is AggregateException || inner is TargetInvocationException) && inner.InnerException != null)
            inner = inner.InnerException;

        string text = $"{inner.GetType().Name}: {inner.Message}";

        // Pull the script's own line number out of the stack trace (frames from the script carry its label).
        string trace = inner.StackTrace ?? "";
        foreach (var frame in trace.Split('\n'))
        {
            if (!frame.Contains(" in " + label + ":line ")) continue;
            var m = LineRegex.Match(frame);
            if (m.Success) return $"{text}  (line {m.Groups[1].Value})";
        }
        return text;
    }

    // Readable one-line value: strings as-is, collections as [a, b, c] (capped), everything else ToString().
    // enumerateLazy = false shows a lazy sequence (LINQ query / iterator) by its type instead of running it - used
    // by the Variables view, which refreshes constantly and must not re-run side effects or loop forever.
    public static string Format(object value, int depth = 0, int maxLength = 600, bool enumerateLazy = true)
    {
        string text = FormatInner(value, depth, enumerateLazy);
        return text.Length > maxLength ? text.Substring(0, maxLength) + "..." : text;
    }

    private static string FormatInner(object value, int depth, bool enumerateLazy)
    {
        switch (value)
        {
            case null: return "null";
            case string s: return s;
            case bool b: return b ? "true" : "false";
            case IEnumerable seq when depth < 2:
                bool isCollection = value is ICollection;
                if (!isCollection && !enumerateLazy) return $"<{ShortTypeName(value.GetType())}>";

                // Stop at 30 items: never walk a whole (possibly endless) sequence just to count it.
                var parts = new List<string>();
                bool more = false;
                foreach (var item in seq)
                {
                    if (parts.Count == 30) { more = true; break; }
                    parts.Add(FormatInner(item, depth + 1, enumerateLazy));
                }
                string list = $"[{string.Join(", ", parts)}{(more ? ", ..." : "")}]";
                if (isCollection)
                {
                    int count = ((ICollection)value).Count;
                    return $"{list} ({count} item{(count == 1 ? "" : "s")})";
                }
                return list;
            default: return value.ToString();
        }
    }

    // Loads every assembly the script uses into the default load context before it runs. Otherwise Roslyn's private
    // context loads its own second copy of any not-yet-loaded game module, whose types then don't match the copy
    // the game code uses. Metadata only - no IL2CPP code runs - so this is fine on the worker thread.
    private static void PreloadUsedAssemblies(Script<object> script)
    {
        try
        {
            string runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location) ?? "";
            var loaded = new HashSet<string>(AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name ?? ""), StringComparer.OrdinalIgnoreCase);
            foreach (var r in script.GetCompilation().GetUsedAssemblyReferences().OfType<PortableExecutableReference>())
            {
                string path = r.FilePath;
                if (string.IsNullOrEmpty(path) || (runtimeDir.Length > 0 && path.StartsWith(runtimeDir, StringComparison.OrdinalIgnoreCase))) continue;
                string n = AssemblyName.GetAssemblyName(path).Name;
                if (n != null && loaded.Add(n)) System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            }
        }
        catch (Exception ex)
        {
            ScriptingPlugin.Log.LogWarning($"Couldn't preload script references: {ex.Message}");
        }
    }

    private static string ShortTypeName(Type type)
    {
        if (type == null) return "?";
        if (!type.IsGenericType) return type.Name;
        string name = type.Name;
        int tick = name.IndexOf('`');
        if (tick > 0) name = name.Substring(0, tick);
        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(ShortTypeName))}>";
    }
}

// Posts `await` continuations to the main thread queue (drained every frame in ScriptingBehaviour.Update).
internal sealed class MainThreadContext : SynchronizationContext
{
    public static readonly MainThreadContext Instance = new();

    // The callback runs with this context installed, so a script's *next* await also comes back to the main
    // thread (await captures SynchronizationContext.Current at each await).
    public override void Post(SendOrPostCallback d, object state) => ScriptingPlugin.RunOnMainThread(() => RunInside(d, state));

    private void RunInside(SendOrPostCallback d, object state)
    {
        var previous = Current;
        SetSynchronizationContext(this);
        try { d(state); }
        finally { SetSynchronizationContext(previous); }
    }

    public override void Send(SendOrPostCallback d, object state)
    {
        if (ScriptingPlugin.IsMainThread) { RunInside(d, state); return; }
        using var done = new ManualResetEventSlim();
        ScriptingPlugin.RunOnMainThread(() => { try { RunInside(d, state); } finally { done.Set(); } });
        done.Wait();
    }

    public override SynchronizationContext CreateCopy() => this;
}
