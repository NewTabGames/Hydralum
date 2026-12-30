using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace MalumMenu;

// Config > Streamer Mode. While it's on:
//  - Everything the menus draw (both menus, pop-up windows, radar, ping, notifications) goes into a texture instead of
//    the game's picture, and is shown in a window on top of the game that recordings leave out (OverlayWindow).
//  - Everything drawn in the game's own world (name tags, tracers, chat tags...) is switched off, since recordings
//    would see it. The toggles go back to how they were when it's turned off, and the menu keeps showing their real
//    values meanwhile (RealToggles).
// Hydra reads StateDataKey to hide its own in-world visuals.
public class StreamerMode : MonoBehaviour
{
    public const string StateDataKey = "HydralumStreamerMode";

    // The toggles whose effect is visible in the game itself
    private static readonly string[] HiddenToggles =
    {
        nameof(CheatToggles.seePlayerInfo), nameof(CheatToggles.seeRoles), nameof(CheatToggles.showFriendCode),
        nameof(CheatToggles.nameTagColors), nameof(CheatToggles.seeGhosts), nameof(CheatToggles.seeVanishedPhantoms),
        nameof(CheatToggles.revealVotes), nameof(CheatToggles.visionRangeEsp), nameof(CheatToggles.killCooldownEsp),
        nameof(CheatToggles.gaProtectCooldownEsp), nameof(CheatToggles.advancedRoleCooldownEsp),
        nameof(CheatToggles.taskArrows), nameof(CheatToggles.ventEsp), nameof(CheatToggles.noShadows),
        nameof(CheatToggles.seeLobbyInfo), nameof(CheatToggles.seekerPings),
        nameof(CheatToggles.zoomOut), nameof(CheatToggles.freecam),
        nameof(CheatToggles.mapCrew), nameof(CheatToggles.mapImps), nameof(CheatToggles.mapGhosts),
        nameof(CheatToggles.tracersCrew), nameof(CheatToggles.tracersImps), nameof(CheatToggles.tracersGhosts), nameof(CheatToggles.tracersBodies),
        nameof(CheatToggles.chatColorTags), nameof(CheatToggles.chatTimestamps), nameof(CheatToggles.chatDarkMode),
        nameof(CheatToggles.chatShowTasks), nameof(CheatToggles.chatShowVK), nameof(CheatToggles.chatShowFriendCode),
    };

    public static bool Supported => OperatingSystem.IsWindows();
    public static bool IsOn { get; private set; }

    /// <summary>Why it couldn't run, shown under the toggle.</summary>
    public static string Problem { get; private set; }

    internal static StreamerMode Instance;

    // ---- Toggles --------------------------------------------------------------------------------

    private static FieldInfo[] _fields;
    private static bool[] _real;
    private static bool _hidden;

    // Puts the real toggle values back until disposed, for code that shows, changes, saves or loads them
    public readonly struct RealTogglesScope : IDisposable
    {
        private readonly bool _wasHidden;
        internal RealTogglesScope(bool wasHidden) => _wasHidden = wasHidden;
        public void Dispose() { if (_wasHidden) HideToggles(); }
    }

    public static RealTogglesScope RealToggles() => new(ShowRealToggles());

    private static bool ShowRealToggles()
    {
        if (!_hidden) return false;
        _hidden = false;
        for (int i = 0; i < _fields.Length; i++) _fields[i].SetValue(null, _real[i]);
        return true;
    }

    private static void HideToggles()
    {
        if (!IsOn) return;
        if (_fields == null)
        {
            _fields = Array.ConvertAll(HiddenToggles, name => CheatToggles.ToggleFields[name]);
            _real = new bool[_fields.Length];
        }

        for (int i = 0; i < _fields.Length; i++)
        {
            bool value = (bool)_fields[i].GetValue(null);
            // Already hidden: one that's on was turned on by something other than the menu, so keep it for later
            _real[i] = _hidden ? _real[i] || value : value;
            if (value) _fields[i].SetValue(null, false);
        }
        _hidden = true;

        // Opens a player picker in the game, so it's ended instead of being brought back later
        CheatToggles.spectate = false;
    }

    // ---- On / off -------------------------------------------------------------------------------

    private const float RetryDelay = 2f;
    private const int MaxFailures = 3;
    private static int _failures;
    private static float _retryAt, _overlaySince;

    // Called at the start of every frame by MenuUI.Update
    public static void Tick()
    {
        bool want = CheatToggles.streamerMode && !MalumMenu.isPanicked;
        if (want && !Supported) { CheatToggles.streamerMode = false; want = false; }

        if (want && !IsOn) TurnOn();
        else if (!want && IsOn) TurnOff(true);
        if (!IsOn) return;

        HideToggles();
        Instance.CheckOverlay();
    }

    public static void Panic() => TurnOff(false);

    private static void TurnOn()
    {
        Problem = null;
        _failures = 0;
        string error = Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen
            ? "Needs the game in borderless or windowed mode" : Instance.StartOverlay();
        if (error != null)
        {
            GiveUp(error, !MenuUI.isGUIActive);
            return;
        }

        IsOn = true;
        MalumESP.ShowOldChatTags(false);
        Publish();
        Instance.ResetCheck();
        Instance.enabled = true;
        Instance.StartLoop();
    }

    private static void TurnOff(bool restoreToggles)
    {
        if (restoreToggles) ShowRealToggles();
        _hidden = false;
        if (!IsOn) return;
        IsOn = false;
        if (restoreToggles) MalumESP.ShowOldChatTags(true);
        Publish();
        Instance.Shutdown();
    }

    // Something is wrong with the overlay. The menus would appear in the recording again, so unless they were just
    // being looked at, everything is closed and the hidden visuals stay off.
    private static void GiveUp(string error, bool closeEverything)
    {
        Problem = error;
        MalumMenu.Log.LogError("Streamer Mode: " + error);
        CheatToggles.streamerMode = false;
        if (closeEverything)
        {
            IsOn = true;
            HideToggles();
            MalumESP.ShowOldChatTags(false);
            MenuUI.isGUIActive = false;
            MenuUI.CloseHydraMenu();
            CheatToggles.radar = CheatToggles.replay = false;
            CheatToggles.showConsole = CheatToggles.showDebugConsole = CheatToggles.showDoorsMenu = CheatToggles.showTasksMenu = false;
            CheatToggles.showProtectMenu = CheatToggles.showHostSettings = CheatToggles.showChatLog = CheatToggles.showScriptingConsole = false;
            CheatToggles.showWindowScales = CheatToggles.showKeybindSettings = CheatToggles.showGameButtons = CheatToggles.showMainMenuLook = false;
        }
        TurnOff(false);
    }

    private static void Publish()
    {
        try { AppDomain.CurrentDomain.SetData(StateDataKey, IsOn); } catch { }
    }

    // ---- Messages -------------------------------------------------------------------------------

    private const float MessageSeconds = 5f;
    private const int MaxMessages = 5;
    private static readonly List<(string text, float until)> _messages = new();
    private static GUIStyle _messageStyle;
    private static int _messageFont;

    // Stands in for the game's own notifications (Utils.Notify), which a recording would see
    public static void ShowMessage(string text)
    {
        if (_messages.Count >= MaxMessages) _messages.RemoveAt(0);
        _messages.Add((text, Time.unscaledTime + MessageSeconds));
    }

    private static void DrawMessages()
    {
        _messages.RemoveAll(m => Time.unscaledTime > m.until);
        if (_messages.Count == 0) return;

        float scale = Mathf.Max(1f, Screen.height / 1080f);
        int font = Mathf.RoundToInt(18f * scale);
        if (_messageStyle == null || _messageFont != font)
        {
            _messageFont = font;
            _messageStyle = new GUIStyle(GUI.skin.label) { fontSize = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
        }

        Color before = GUI.color;
        GUI.color = Color.white;
        float y = Screen.height * 0.6f;
        foreach (var (text, _) in _messages)
        {
            GUI.Label(new Rect(20f * scale, y, Screen.width * 0.5f, 28f * scale), text, _messageStyle);
            y += 28f * scale;
        }
        GUI.color = before;
    }

    // ---- Drawing --------------------------------------------------------------------------------

    private const int GuiDepth = 100000;          // drawn before every menu, so the redirect covers all of them
    private const float MinInterval = 1f / 62f;   // about 60 overlay updates a second at most
    private const int CheckFrames = 40;           // give up if this many frames never reach the texture

    private OverlayWindow _overlay;
    private RenderTexture _target;
    private Texture2D _read;
    private GUIStyle _markStyle;
    private bool _redirected, _loopStarted, _verified, _flipped, _swapRedBlue;
    private int _checked, _w, _h;
    private float _nextCopy;

    private void OnApplicationQuit() => _overlay?.Stop();

    [HideFromIl2Cpp]
    private string StartOverlay()
    {
        var overlay = new OverlayWindow();
        if (!overlay.Start())
        {
            overlay.Stop();
            return overlay.Error ?? "The overlay couldn't start";
        }
        _overlay = overlay;
        _overlaySince = Time.unscaledTime;
        return null;
    }

    // While the overlay is down the menus still draw into the texture, so nothing shows up in the recording
    [HideFromIl2Cpp]
    private void CheckOverlay()
    {
        if (_overlay != null && _overlay.Error == null)
        {
            if (_failures > 0 && Time.unscaledTime - _overlaySince > 30f) _failures = 0;
            return;
        }

        string error = null;
        if (_overlay != null)
        {
            error = _overlay.Error;
            _overlay.Stop();
            _overlay = null;
        }
        else if (Time.unscaledTime >= _retryAt)
        {
            error = StartOverlay();
        }

        if (error == null) return;
        _retryAt = Time.unscaledTime + RetryDelay;
        if (++_failures >= MaxFailures) GiveUp(error, true);
    }

    [HideFromIl2Cpp]
    private void StartLoop()
    {
        if (_loopStarted) return;
        _loopStarted = true;
        StartCoroutine(EndOfFrameLoop().WrapToIl2Cpp());
    }

    [HideFromIl2Cpp]
    private void Shutdown()
    {
        RestoreTarget();
        _overlay?.Stop();
        _overlay = null;
        FreeTextures();
        _messages.Clear();
        enabled = false;
    }

    [HideFromIl2Cpp]
    private void ResetCheck()
    {
        _verified = false;
        _checked = 0;
    }

    [HideFromIl2Cpp]
    private void FreeTextures()
    {
        if (_target != null) { _target.Release(); Destroy(_target); _target = null; }
        if (_read != null) { Destroy(_read); _read = null; }
    }

    [HideFromIl2Cpp]
    private void EnsureTextures()
    {
        int w = Screen.width, h = Screen.height;
        if (_target != null && _read != null && w == _w && h == _h) return;

        FreeTextures();
        _w = w; _h = h;
        _target = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
        _target.Create();
        _read = new Texture2D(w, h, _swapRedBlue ? TextureFormat.RGBA32 : TextureFormat.BGRA32, false) { hideFlags = HideFlags.HideAndDontSave };
        ResetCheck();
    }

    private void OnGUI()
    {
        GUI.depth = GuiDepth;
        if (!IsOn || _redirected || Event.current.type != EventType.Repaint) return;

        try
        {
            EnsureTextures();
            RenderTexture.active = _target;
            _redirected = true;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));

            if (!_verified)
            {
                // A red mark in the corner shows whether drawing reaches the texture and which way up it is. It's a box
                // because GUI.DrawTexture isn't in the game, and this picture is never shown.
                _markStyle ??= new GUIStyle();
                _markStyle.normal.background = Texture2D.whiteTexture;
                Color before = GUI.color;
                GUI.color = Color.red;
                GUI.Box(new Rect(0, 0, 8, 8), GUIContent.none, _markStyle);
                GUI.color = before;
            }
            DrawMessages();
        }
        catch (Exception ex)
        {
            GiveUp("Drawing failed: " + ex.Message, true);
        }
    }

    [HideFromIl2Cpp]
    private void RestoreTarget()
    {
        if (!_redirected) return;
        _redirected = false;
        RenderTexture.active = null;
    }

    // Runs after every menu has drawn: copies the texture to the overlay and gives the screen back to the game
    [HideFromIl2Cpp]
    private IEnumerator EndOfFrameLoop()
    {
        var wait = new WaitForEndOfFrame();
        while (true)
        {
            yield return wait;
            if (!_redirected) continue;
            try
            {
                if (IsOn && Time.unscaledTime >= _nextCopy)
                {
                    _nextCopy = Time.unscaledTime + MinInterval;
                    CopyToOverlay();
                }
            }
            catch (Exception ex)
            {
                GiveUp("Copying failed: " + ex.Message, true);
            }
            RestoreTarget();
        }
    }

    [HideFromIl2Cpp]
    private unsafe void CopyToOverlay()
    {
        if (_overlay == null) return;
        RenderTexture.active = _target;
        _read.ReadPixels(new Rect(0, 0, _w, _h), 0, 0, false);
        uint* pixels = (uint*)_read.GetWritableImageData(0);
        if (pixels == null) throw new InvalidOperationException("no pixel data");

        if (_verified) _overlay.Submit(pixels, _w, _h, _flipped, _swapRedBlue);
        else CheckMark(pixels);
    }

    // Texture rows start at the bottom, so the mark is normally in the last rows
    [HideFromIl2Cpp]
    private unsafe void CheckMark(uint* pixels)
    {
        uint want = _swapRedBlue ? 0xFF0000FF : 0xFFFF0000;
        uint top = pixels[(long)(_h - 3) * _w + 2], bottom = pixels[2L * _w + 2];
        if (top == want || bottom == want)
        {
            _verified = true;
            _flipped = top != want;
            return;
        }

        _checked++;
        if (_checked == CheckFrames / 2 && !_swapRedBlue)
        {
            // Try the other pixel layout before giving up
            _swapRedBlue = true;
            Destroy(_read);
            _read = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        }
        else if (_checked >= CheckFrames)
        {
            GiveUp("Not supported on this PC", true);
        }
    }
}
