using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HydralumScripting;

// What a coroutine can `yield return`: Wait(seconds), WaitUntil(() => condition), another IEnumerator (runs it to
// the end first), a number of seconds, or null (next frame).
public sealed class ScriptWait
{
    public readonly float Seconds;
    public ScriptWait(float seconds) => Seconds = seconds;
}

public sealed class ScriptWaitUntil
{
    public readonly Func<bool> Condition;
    public ScriptWaitUntil(Func<bool> condition) => Condition = condition;
}

// A small managed coroutine runner for scripts (driven from ScriptingBehaviour.Update on the main thread). It
// doesn't use Unity's StartCoroutine, so scripts can use plain C# iterators with no IL2CPP wrapping.
internal static class ScriptCoroutines
{
    private sealed class Routine
    {
        public readonly Stack<IEnumerator> Stack = new();
        public string Label;
        public float ResumeAt;
        public Func<bool> Until;
    }

    // Is this value a coroutine? An IEnumerator, or an `IEnumerable` iterator method (compiler-generated: it also
    // implements IEnumerator but must be started through GetEnumerator()). LINQ queries implement both interfaces
    // too but aren't compiler-generated, so they are NOT treated as coroutines.
    public static bool TryGetRoutine(object value, out IEnumerator routine)
    {
        routine = null;
        if (value is not IEnumerator e) return false;
        if (value is not IEnumerable seq) { routine = e; return true; }
        if (!value.GetType().IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)) return false;
        routine = seq.GetEnumerator();
        return true;
    }

    private static readonly List<Routine> _routines = new();
    private static readonly List<Routine> _added = new();

    public static int Count => _routines.Count + _added.Count;

    public static void Start(IEnumerator routine, string label)
    {
        if (routine == null) return;
        var r = new Routine { Label = label };
        r.Stack.Push(routine);
        _added.Add(r); // picked up next Update, so starting one from inside a coroutine is safe
    }

    public static void StopAll()
    {
        _routines.Clear();
        _added.Clear();
    }

    public static void Update()
    {
        if (_added.Count > 0)
        {
            _routines.AddRange(_added);
            _added.Clear();
        }
        if (_routines.Count == 0) return;

        float now = Time.realtimeSinceStartup;

        // Async code started from a coroutine step (e.g. `_ = Later();`) must also resume on the main thread.
        var previousContext = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(MainThreadContext.Instance);
        try { StepAll(now); }
        finally { System.Threading.SynchronizationContext.SetSynchronizationContext(previousContext); }
    }

    private static void StepAll(float now)
    {
        for (int i = _routines.Count - 1; i >= 0; i--)
        {
            if (i >= _routines.Count) continue; // a step stopped everything (e.g. a script called Stop All)
            var r = _routines[i];
            if (now < r.ResumeAt) continue;

            try
            {
                if (r.Until != null)
                {
                    if (!r.Until()) continue;
                    r.Until = null;
                }

                if (!Step(r, now)) _routines.Remove(r);
            }
            catch (Exception ex)
            {
                ScriptingPlugin.Output($"[{r.Label}] Coroutine error: {ScriptEngine.FormatException(ex, r.Label)}");
                _routines.Remove(r);
            }
        }
    }

    // Advances one routine; false when it has finished.
    private static bool Step(Routine r, float now)
    {
        while (r.Stack.Count > 0)
        {
            var top = r.Stack.Peek();
            if (!top.MoveNext())
            {
                r.Stack.Pop(); // finished: continue the routine that yielded it
                continue;
            }

            switch (top.Current)
            {
                case null:
                    return true; // next frame
                case ScriptWait w:
                    r.ResumeAt = now + Math.Max(0f, w.Seconds);
                    return true;
                case ScriptWaitUntil u:
                    r.Until = u.Condition;
                    return true;
                case object o when TryGetRoutine(o, out var nested):
                    r.Stack.Push(nested);
                    continue; // run the nested coroutine to the end first
                case float f:
                    r.ResumeAt = now + Math.Max(0f, f);
                    return true;
                case int n:
                    r.ResumeAt = now + Math.Max(0, n);
                    return true;
                case double d:
                    r.ResumeAt = now + (float)Math.Max(0d, d);
                    return true;
                default:
                    return true; // anything else: wait one frame
            }
        }
        return false;
    }
}
