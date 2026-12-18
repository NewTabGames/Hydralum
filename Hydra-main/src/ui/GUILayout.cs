using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UG = UnityEngine.GUILayout;

namespace HydraMenu;

// Drop-in stand-in for UnityEngine.GUILayout inside Hydra (code in the HydraMenu namespaces that writes
// "GUILayout.X" gets this class). It does exactly the same thing, but reuses the option arrays and the
// Width/Height/... options instead of building new ones on every call.
//
// Why: every GUILayout call passes its options to the game as a game-side array. Called the normal way, each call
// (even with no options) makes a brand-new array plus a wrapper object for it. With ~1000 menu controls drawn
// several times a frame, that was megabytes of throwaway memory a second while the menu was open, which forced the
// regular cleanup pauses (stutter). Reused arrays and options make no new memory.
public static class GUILayout
{
    private static readonly Il2CppReferenceArray<GUILayoutOption> Empty = new(0);
    private static readonly Dictionary<IntPtr, Il2CppReferenceArray<GUILayoutOption>> One = new();
    private static readonly Dictionary<(IntPtr, IntPtr), Il2CppReferenceArray<GUILayoutOption>> Two = new();
    private static readonly Dictionary<(int, float), GUILayoutOption> Options = new();

    private static Il2CppReferenceArray<GUILayoutOption> Opt(GUILayoutOption[] o)
    {
        if (o == null || o.Length == 0) return Empty;
        if (o.Length == 1 && o[0] != null)
        {
            IntPtr key = o[0].Pointer;
            if (!One.TryGetValue(key, out var arr))
            {
                if (One.Count > 2048) One.Clear();
                arr = new Il2CppReferenceArray<GUILayoutOption>(o);
                One[key] = arr;
            }
            return arr;
        }
        if (o.Length == 2 && o[0] != null && o[1] != null)
        {
            var key = (o[0].Pointer, o[1].Pointer);
            if (!Two.TryGetValue(key, out var arr))
            {
                if (Two.Count > 2048) Two.Clear();
                arr = new Il2CppReferenceArray<GUILayoutOption>(o);
                Two[key] = arr;
            }
            return arr;
        }
        return new Il2CppReferenceArray<GUILayoutOption>(o);
    }

    // Options are reused by value (same width -> same option object), which also lets the arrays above be reused.
    private static GUILayoutOption Cached(int kind, float value, Func<float, GUILayoutOption> make)
    {
        var key = (kind, value);
        if (!Options.TryGetValue(key, out var opt))
        {
            if (Options.Count > 4096) { Options.Clear(); One.Clear(); Two.Clear(); }
            opt = make(value);
            Options[key] = opt;
        }
        return opt;
    }

    public static GUILayoutOption Width(float w) => Cached(0, w, UG.Width);
    public static GUILayoutOption Height(float h) => Cached(1, h, UG.Height);
    public static GUILayoutOption MinWidth(float w) => Cached(2, w, UG.MinWidth);
    public static GUILayoutOption MaxWidth(float w) => Cached(3, w, UG.MaxWidth);
    public static GUILayoutOption MinHeight(float h) => Cached(4, h, UG.MinHeight);
    public static GUILayoutOption MaxHeight(float h) => Cached(5, h, UG.MaxHeight);
    public static GUILayoutOption ExpandWidth(bool e) => Cached(6, e ? 1 : 0, v => UG.ExpandWidth(v != 0));
    public static GUILayoutOption ExpandHeight(bool e) => Cached(7, e ? 1 : 0, v => UG.ExpandHeight(v != 0));

    public static bool Toggle(bool value, string text, params GUILayoutOption[] options) => UG.Toggle(value, text, Opt(options));
    public static bool Toggle(bool value, string text, GUIStyle style, params GUILayoutOption[] options) => UG.Toggle(value, text, style, Opt(options));
    public static bool Toggle(bool value, GUIContent content, params GUILayoutOption[] options) => UG.Toggle(value, content, Opt(options));
    public static bool Toggle(bool value, GUIContent content, GUIStyle style, params GUILayoutOption[] options) => UG.Toggle(value, content, style, Opt(options));

    public static bool Button(string text, params GUILayoutOption[] options) => UG.Button(text, Opt(options));
    public static bool Button(string text, GUIStyle style, params GUILayoutOption[] options) => UG.Button(text, style, Opt(options));
    public static bool Button(GUIContent content, params GUILayoutOption[] options) => UG.Button(content, Opt(options));
    public static bool Button(GUIContent content, GUIStyle style, params GUILayoutOption[] options) => UG.Button(content, style, Opt(options));
    public static bool Button(Texture image, params GUILayoutOption[] options) => UG.Button(image, Opt(options));
    public static bool Button(Texture image, GUIStyle style, params GUILayoutOption[] options) => UG.Button(image, style, Opt(options));

    public static void Label(string text, params GUILayoutOption[] options) => UG.Label(text, Opt(options));
    public static void Label(string text, GUIStyle style, params GUILayoutOption[] options) => UG.Label(text, style, Opt(options));
    public static void Label(GUIContent content, params GUILayoutOption[] options) => UG.Label(content, Opt(options));
    public static void Label(GUIContent content, GUIStyle style, params GUILayoutOption[] options) => UG.Label(content, style, Opt(options));
    public static void Label(Texture image, params GUILayoutOption[] options) => UG.Label(image, Opt(options));
    public static void Label(Texture image, GUIStyle style, params GUILayoutOption[] options) => UG.Label(image, style, Opt(options));

    public static void Box(string text, params GUILayoutOption[] options) => UG.Box(text, Opt(options));
    public static void Box(string text, GUIStyle style, params GUILayoutOption[] options) => UG.Box(text, style, Opt(options));
    public static void Box(GUIContent content, GUIStyle style, params GUILayoutOption[] options) => UG.Box(content, style, Opt(options));

    public static float HorizontalSlider(float value, float left, float right, params GUILayoutOption[] options) => UG.HorizontalSlider(value, left, right, Opt(options));
    public static float HorizontalSlider(float value, float left, float right, GUIStyle slider, GUIStyle thumb, params GUILayoutOption[] options) => UG.HorizontalSlider(value, left, right, slider, thumb, Opt(options));

    public static string TextField(string text, params GUILayoutOption[] options) => UG.TextField(text, Opt(options));
    public static string TextField(string text, int maxLength, params GUILayoutOption[] options) => UG.TextField(text, maxLength, Opt(options));
    public static string TextField(string text, GUIStyle style, params GUILayoutOption[] options) => UG.TextField(text, style, Opt(options));

    public static void BeginArea(Rect screenRect) => UG.BeginArea(screenRect);
    public static void BeginArea(Rect screenRect, GUIStyle style) => UG.BeginArea(screenRect, style);
    public static void BeginArea(Rect screenRect, string text) => UG.BeginArea(screenRect, text);
    public static void BeginArea(Rect screenRect, string text, GUIStyle style) => UG.BeginArea(screenRect, text, style);
    public static void EndArea() => UG.EndArea();

    public static void Space(float pixels) => UG.Space(pixels);
    public static void FlexibleSpace() => UG.FlexibleSpace();

    public static void BeginHorizontal(params GUILayoutOption[] options) => UG.BeginHorizontal(Opt(options));
    public static void BeginHorizontal(GUIStyle style, params GUILayoutOption[] options) => UG.BeginHorizontal(style, Opt(options));
    public static void BeginHorizontal(string text, GUIStyle style, params GUILayoutOption[] options) => UG.BeginHorizontal(text, style, Opt(options));
    public static void EndHorizontal() => UG.EndHorizontal();

    public static void BeginVertical(params GUILayoutOption[] options) => UG.BeginVertical(Opt(options));
    public static void BeginVertical(GUIStyle style, params GUILayoutOption[] options) => UG.BeginVertical(style, Opt(options));
    public static void BeginVertical(string text, GUIStyle style, params GUILayoutOption[] options) => UG.BeginVertical(text, style, Opt(options));
    public static void EndVertical() => UG.EndVertical();

    public static Vector2 BeginScrollView(Vector2 pos, params GUILayoutOption[] options) => UG.BeginScrollView(pos, Opt(options));
    public static Vector2 BeginScrollView(Vector2 pos, bool alwaysH, bool alwaysV, params GUILayoutOption[] options) => UG.BeginScrollView(pos, alwaysH, alwaysV, Opt(options));
    public static Vector2 BeginScrollView(Vector2 pos, GUIStyle hBar, GUIStyle vBar, params GUILayoutOption[] options) => UG.BeginScrollView(pos, hBar, vBar, Opt(options));
    public static Vector2 BeginScrollView(Vector2 pos, GUIStyle style, params GUILayoutOption[] options) => UG.BeginScrollView(pos, style, Opt(options));
    public static Vector2 BeginScrollView(Vector2 pos, bool alwaysH, bool alwaysV, GUIStyle hBar, GUIStyle vBar, params GUILayoutOption[] options) => UG.BeginScrollView(pos, alwaysH, alwaysV, hBar, vBar, Opt(options));
    public static Vector2 BeginScrollView(Vector2 pos, bool alwaysH, bool alwaysV, GUIStyle hBar, GUIStyle vBar, GUIStyle background, params GUILayoutOption[] options) => UG.BeginScrollView(pos, alwaysH, alwaysV, hBar, vBar, background, Opt(options));
    public static void EndScrollView() => UG.EndScrollView();

    public static int SelectionGrid(int selected, string[] texts, int xCount, params GUILayoutOption[] options) => UG.SelectionGrid(selected, texts, xCount, Opt(options));
    public static int SelectionGrid(int selected, string[] texts, int xCount, GUIStyle style, params GUILayoutOption[] options) => UG.SelectionGrid(selected, texts, xCount, style, Opt(options));
    public static int Toolbar(int selected, string[] texts, params GUILayoutOption[] options) => UG.Toolbar(selected, texts, Opt(options));
}
