using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace MalumMenu;



public sealed class ReplayUI : MonoBehaviour
{
    internal enum Rt
    {
        Kill, Vent, Report, Shift, Protect, Sabotage, Meeting, Teleport
    }

    private struct Ev
    {
        public float T; public byte Type; public byte Pid; public Vector2 A; public Vector2 B;
        // Teleport only: 1 = a right-click "quick" teleport (drawn with a smaller T because it's
        // used constantly), 0 = any other teleport (menu/location/player) drawn full-size.
        public byte Flag;
    }
    private struct Pt
    {
        public Vector2 P; public float T;
    }

    private const int MaxEv = 500;
    private const int MaxPts = 1200;

    private static readonly List<Ev> _events = new List<Ev>(MaxEv);
    private static readonly Dictionary<byte, List<Pt>> _paths = new Dictionary<byte, List<Pt>>();
    private static readonly Dictionary<byte, int> _color = new Dictionary<byte, int>();
    private static int _key = int.MinValue;
    private static float _tMin, _tMax;
    private static bool _hasT;

    private float _poll;
    private bool _keyPrev;
    private bool _hadShip;
    private bool _wasMeeting;

    private Rect _win = new Rect(70f, 90f, 480f, 440f);
    private bool _drag;
    private Vector2 _grab;
    private bool _built;
    private float _scrub = 1f;
    private bool _live = true;
    private bool _playing;
    private byte _focus = 255;
    private bool _focusOpen;   // player-filter dropdown open state
    private Rect _focRect;     // anchor rect of the player-filter button
    private GUIStyle _title, _chip, _muted;

    private static Vector2 _min, _max;
    private static int _bmap = -999;
    private static readonly List<(Vector2 mn, Vector2 mx)> _rooms = new List<(Vector2 mn, Vector2 mx)>();

    internal static bool Open => CheatToggles.replay;
    private static int Mask => CheatToggles.replayMask;

    internal static void Rec(Rt type, byte pid, Vector2 a, Vector2 b, byte flag = 0)
    {
        if (!CheatToggles.replayRecording)
            return;
        try
        {
            float t = Time.time;
            Stamp(t);
            while (_events.Count >= MaxEv)
                _events.RemoveAt(0);
            _events.Add(new Ev { T = t, Type = (byte)type, Pid = pid, A = a, B = b, Flag = flag });
        }
        catch { }
    }

    private static void Stamp(float t)
    {
        if (!_hasT)
        {
            _tMin = t;
            _hasT = true;
        }
        _tMax = t;
    }

    public void Update()
    {
        KeyToggle();
        Playback();

        float now = Time.realtimeSinceStartup;
        if (now < _poll)
            return;
        _poll = now + 0.1f;
        try
        {
            ShipStatus s = ShipStatus.Instance;
            PlayerControl me = PlayerControl.LocalPlayer;
            if (s == null || me == null)
            {
                _hadShip = false;
                _wasMeeting = false;
                return;
            }
            if (!_hadShip)
            {
                Clear();
                _hadShip = true;
            }
            int key = AmongUsClient.Instance != null ? (int)AmongUsClient.Instance.GameId : 0;
            if (key != _key)
            {
                Clear();
                _key = key;
            }

            // Master recording switch: when off, capture nothing (no paths, no events).
            if (!CheatToggles.replayRecording)
                return;

            if (MeetingHud.Instance != null || ExileController.Instance != null)
            {
                _wasMeeting = true;
                return;
            }
            if (_wasMeeting)
            {
                _wasMeeting = false;
                // "Clear After Meeting" on: wipe and start each round fresh.
                // Off: keep the whole match (paths + events) so it can be replayed end-to-end
                // afterwards. Post-meeting spawn teleports are filtered out when drawing, so
                // keeping the paths doesn't create stray lines across the map.
                if (CheatToggles.replayClearAfterMeeting)
                    Clear();
            }

            // Capture the map bounds now, while ShipStatus exists. Otherwise, if the replay
            // window is only ever opened later (e.g. back in the lobby, ShipStatus == null),
            // bounds stay at their (0,0) default and the coordinate math blows up.
            Bounds();

            float t = Time.time;
            foreach (PlayerControl pc in PlayerControl.AllPlayerControls)
            {
                if (pc == null || pc.Data == null || pc.Data.IsDead)
                    continue;
                byte id = pc.PlayerId;
                Vector2 p = pc.GetTruePosition();
                if (!_paths.TryGetValue(id, out var list))
                {
                    list = new List<Pt>(64);
                    _paths[id] = list;
                }
                if (list.Count == 0 || (list[list.Count - 1].P - p).sqrMagnitude > 0.02f)
                {
                    Stamp(t);
                    list.Add(new Pt { P = p, T = t });
                    if (list.Count > MaxPts)
                        list.RemoveAt(0);
                }
                _color[id] = pc.Data.DefaultOutfit != null ? pc.Data.DefaultOutfit.ColorId : 0;
            }
        }
        catch { }
    }

    private void Playback()
    {
        if (!_playing)
            return;
        if (!Open || !_hasT || _tMax <= _tMin)
        {
            _playing = false;
            return;
        }
        float total = _tMax - _tMin;
        _scrub = Mathf.Clamp01(_scrub + Time.unscaledDeltaTime / Mathf.Max(0.5f, total));
        _live = false;
        if (_scrub >= 1f)
        {
            _scrub = 1f;
            _playing = false;
            _live = true;
        }
    }

    private void KeyToggle()
    {
        try
        {
            KeyCode k = UnityEngine.KeyCode.None;
            if (k == KeyCode.None)
            {
                _keyPrev = false;
                return;
            }
            bool down = Input.GetKey(k);
            if (down && !_keyPrev && !false)
                CheatToggles.replay = !CheatToggles.replay;
            _keyPrev = down;
        }
        catch { }
    }

    private static void Clear()
    {
        _events.Clear();
        _paths.Clear();
        _color.Clear();
        _hasT = false;
        _tMin = _tMax = 0f;
    }

    // Where the replay window is on screen and the frame it was last drawn (for the click guard)
    public static Rect ScreenRect;
    public static int ScreenRectFrame = -100;

    internal void DrawGui()
    {
        if (!Open)
            return;
        Build();

        float userSc = Mathf.Clamp(CheatToggles.replaySize / 100f, 0.6f, 1.8f);
        float sc = Mathf.Clamp(Screen.height / 1080f, 1f, 2.4f) * userSc;
        float op = Mathf.Clamp(CheatToggles.replayOpacity / 100f, 0.3f, 1f);
        Matrix4x4 mtx = GUI.matrix;
        Color prevCol = GUI.color;
        GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
        // Global opacity: GuiDraw draws and GUI.Label both multiply by GUI.color.a,
        // so tinting the ambient alpha fades the whole window uniformly.
        GUI.color = new Color(prevCol.r, prevCol.g, prevCol.b, prevCol.a * op);
        try
        {
            float sw = Screen.width / sc, sh = Screen.height / sc;
            Event e = Event.current;
            GuiDraw.ClampWindow(ref _win, sw, sh, 360f, 260f);
            // GUI.matrix scales from the screen origin, so the window's screen rect is _win times sc
            ScreenRect = new Rect(_win.x * sc, _win.y * sc, _win.width * sc, _win.height * sc);
            ScreenRectFrame = Time.frameCount;

            GuiPalette p = GuiDraw.Current;
            float w = _win.width, h = _win.height;

            GuiDraw.FillRounded(_win, A(p.Window, 0.95f), 12);
            GuiDraw.StrokeRounded(_win, A(p.Accent, 0.28f), 12, 1);
            GuiDraw.Fill(new Rect(_win.x + 10f, _win.y + 30f - 1f, w - 20f, 1f), A(p.Accent, 0.35f));

            GuiDraw.FillRounded(new Rect(_win.x + 12f, _win.y + 9f, 3f, 12f), p.Accent, 1);
            _title.normal.textColor = p.Text;
            GUI.Label(new Rect(_win.x + 20f, _win.y + 5f, w - 200f, 20f), "MATCH REPLAY", _title);

            Rect clr = new Rect(_win.x + w - 178f, _win.y + 6f, 20f, 18f);
            if (Hover(clr))
                GuiDraw.FillRounded(clr, A(Color.white, 0.08f), 6);
            GUI.Label(new Rect(clr.x + clr.width / 2f - 7f, clr.y + 2f, 14f, 14f), "C", _chip);
            if (GUI.Button(clr, GUIContent.none, GUIStyle.none))
                Clear();

            Rect foc = new Rect(_win.x + w - 154f, _win.y + 6f, 118f, 18f);
            _focRect = foc;
            GuiDraw.FillRounded(foc, _focusOpen || _focus != 255 ? A(p.Accent, 0.22f) : A(Color.white, 0.06f), 5);
            _chip.normal.textColor = _focus == 255 ? A(p.Muted, 0.9f) : p.Accent;
            GUI.Label(foc, (_focus == 255 ? "Player: all" : Trunc(NameById(_focus), 12)) + "  " + (_focusOpen ? "▴" : "▾"), _chip);
            if (GUI.Button(foc, GUIContent.none, GUIStyle.none))
                _focusOpen = !_focusOpen;

            Rect cls = new Rect(_win.x + w - 26f, _win.y + 6f, 20f, 18f);
            if (Hover(cls))
                GuiDraw.FillRounded(cls, A(new Color(0.9f, 0.3f, 0.3f), 0.25f), 6);
            GUI.Label(new Rect(cls.x + cls.width / 2f - 7f, cls.y + 2f, 14f, 14f), "X", _chip);
            if (GUI.Button(cls, GUIContent.none, GUIStyle.none))
            {
                CheatToggles.replay = false;
                return;
            }

            string[] cru = { "Килл", "Вент", "Реп", "Обор", "Щит", "Сабо", "Собр", "ТП", "Пути" };
            string[] cen = { "Kill", "Vent", "Rep", "Shift", "GA", "Sabo", "Meet", "TP", "Paths" };
            int cols = cru.Length;
            float gap = 4f;
            float cw = (w - 12f - (cols - 1) * gap) / cols;
            int mask = Mask;
            for (int i = 0; i < cols; i++)
            {
                Rect fr = new Rect(_win.x + 6f + i * (cw + gap), _win.y + 34f, cw, 18f);
                bool on = (mask & (1 << i)) != 0;
                GuiDraw.FillRounded(fr, on ? A(p.Accent, 0.22f) : A(Color.white, 0.05f), 5);
                _chip.normal.textColor = on ? p.Accent : A(p.Muted, 0.8f);
                GUI.Label(fr, cen[i], _chip);
                if (GUI.Button(fr, GUIContent.none, GUIStyle.none))
                    CheatToggles.replayMask = mask ^ (1 << i);
            }

            Rect body = new Rect(_win.x + 8f, _win.y + 58f, w - 16f, h - 58f - 30f);
            GuiDraw.FillRounded(body, A(new Color(0.20f, 0.22f, 0.26f), 0.55f), 6);

            Rect playBtn = new Rect(_win.x + 10f, _win.y + h - 26f, 22f, 20f);
            // Reserve a fixed strip on the right for the time read-out so it no longer sits on top of
            // the seek bar. The old layout drew the time label over the slider's last ~78px, which made
            // the final seconds impossible to click precisely; now the slider ends before the read-out.
            float timeW = 74f;
            Rect slider = new Rect(_win.x + 36f, _win.y + h - 24f, Mathf.Max(40f, w - 46f - timeW - 6f), 16f);
            Rect timeBox = new Rect(slider.xMax + 6f, _win.y + h - 24f, timeW, 16f);
            if (e != null && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && slider.Contains(e.mousePosition))
            {
                _scrub = Mathf.Clamp01((e.mousePosition.x - slider.x) / slider.width);
                _playing = false; // scrubbing pauses playback so the play/pause icon stays in sync
                _live = _scrub >= 0.985f;
                e.Use();
            }

            GuiDraw.FillRounded(playBtn, Hover(playBtn) ? A(p.Accent, 0.22f) : A(Color.white, 0.06f), 5);
            _chip.normal.textColor = _playing ? p.Accent : p.Text;
            GUI.Label(playBtn, _playing ? "II" : "▶", _chip);
            if (e != null && e.type == EventType.MouseDown && e.button == 0 && playBtn.Contains(e.mousePosition))
            {
                if (_live || _scrub >= 0.999f)
                {
                    _scrub = 0f;
                    _playing = true;
                    _live = false;
                }
                else
                    _playing = !_playing;
                e.Use();
            }

            float viewT = _hasT ? (_live ? _tMax : Mathf.Lerp(_tMin, _tMax, _scrub)) : 0f;

            if (ShipStatus.Instance != null && PlayerControl.LocalPlayer != null)
                Bounds();
            // Require a real map span. If bounds were never captured (still (0,0)), skip drawing
            // instead of dividing by ~0 and freezing.
            bool haveMap = _hasT && _max.x - _min.x > 0.5f && _max.y - _min.y > 0.5f;
            if (!haveMap)
            {
                _muted.normal.textColor = A(p.Muted, 0.85f);
                GUI.Label(body, "No data yet. Play a round.", _muted);
            }
            else if ((e == null || e.type == EventType.Repaint) && body.width > 8f && body.height > 8f)
            {
                // try/finally so a stray exception in DrawMap can never skip EndGroup: an
                // unbalanced IMGUI group stack corrupts the clip stack and crashes the game.
                GUI.BeginGroup(body);
                try
                {
                    DrawMap(new Rect(0f, 0f, body.width, body.height), sc, mask, viewT, _focus);
                }
                catch { }
                finally
                {
                    GUI.EndGroup();
                }
            }

            DrawSlider(slider, timeBox, sc, mask, p, viewT);

            Drag(e, new Rect(_win.x, _win.y, w - 160f, 30f));

            // Drawn last so the open list overlays the map/controls below it.
            DrawFocusDropdown(p);
        }
        finally { GUI.matrix = mtx; GUI.color = prevCol; }
    }

    // Player-filter dropdown: pick a player (or All) directly instead of clicking through them.
    private void DrawFocusDropdown(GuiPalette p)
    {
        if (!_focusOpen)
            return;

        var ids = new List<byte>(_paths.Keys);
        ids.Sort((a, b) => string.Compare(NameById(a), NameById(b), System.StringComparison.OrdinalIgnoreCase));

        const float rowH = 18f;
        float listW = _focRect.width;
        float listH = (ids.Count + 1) * rowH + 4f;
        Rect list = new Rect(_focRect.x, _focRect.yMax + 2f, listW, listH);

        GuiDraw.FillRounded(list, A(new Color(0.10f, 0.11f, 0.13f), 0.98f), 6);
        GuiDraw.StrokeRounded(list, A(p.Accent, 0.5f), 6, 1);

        Event e = Event.current;
        // Click anywhere outside the list or the button closes the dropdown.
        if (e != null && e.type == EventType.MouseDown && e.button == 0
            && !list.Contains(e.mousePosition) && !_focRect.Contains(e.mousePosition))
        {
            _focusOpen = false;
        }

        float y = list.y + 2f;
        if (DrawFocusRow(new Rect(list.x + 2f, y, listW - 4f, rowH), "All Players", _focus == 255, p))
        {
            _focus = 255;
            _focusOpen = false;
        }
        y += rowH;
        foreach (byte id in ids)
        {
            if (DrawFocusRow(new Rect(list.x + 2f, y, listW - 4f, rowH), Trunc(NameById(id), 16), _focus == id, p))
            {
                _focus = id;
                _focusOpen = false;
            }
            y += rowH;
        }
    }

    private bool DrawFocusRow(Rect r, string label, bool selected, GuiPalette p)
    {
        if (selected)
            GuiDraw.FillRounded(r, A(p.Accent, 0.22f), 4);
        else if (Hover(r))
            GuiDraw.FillRounded(r, A(Color.white, 0.06f), 4);
        _chip.normal.textColor = selected ? p.Accent : p.Text;
        GUI.Label(r, label, _chip);
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    
    private void DrawSlider(Rect s, Rect timeBox, float sc, int mask, GuiPalette p, float viewT)
    {
        GuiDraw.FillRounded(s, A(new Color(0.14f, 0.15f, 0.18f), 0.9f), 5);
        if (_hasT && _tMax > _tMin)
        {
            for (int i = 0; i < _events.Count; i++)
            {
                Ev ev = _events[i];
                if ((mask & (1 << ev.Type)) == 0)
                    continue;
                if (_focus != 255 && ev.Pid != 255 && ev.Pid != _focus)
                    continue;
                float n = (ev.T - _tMin) / (_tMax - _tMin);
                float x = s.x + 3f + n * (s.width - 6f);
                GuiDraw.Fill(new Rect(x - 1.2f * sc, s.y + 1f, 2.4f * sc, s.height - 2f), EvColor(ev.Type));
            }
        }
        float hx = _live ? s.xMax - 4f : s.x + 3f + _scrub * (s.width - 6f);
        GuiDraw.FillRounded(new Rect(hx - 2f * sc, s.y - 1f, 4f * sc, s.height + 2f), _live ? new Color(0.35f, 0.85f, 0.5f) : p.Accent, 2);

        float total = Mathf.Max(0f, _tMax - _tMin);
        float cur = Mathf.Clamp(viewT - _tMin, 0f, total);
        // Read-out lives in its own strip to the right of the seek bar, not on top of it.
        GuiDraw.FillRounded(timeBox, A(new Color(0.07f, 0.08f, 0.10f), 0.92f), 4);
        _chip.normal.textColor = _live ? new Color(0.35f, 0.85f, 0.5f) : p.Text;
        GUI.Label(timeBox, _live ? "LIVE" : (Fmt(cur) + " / " + Fmt(total)), _chip);
    }

    private static string Fmt(float sec)
    {
        if (sec < 0f)
            sec = 0f;
        int m = (int)(sec / 60f), ss = (int)(sec % 60f);
        return m + ":" + ss.ToString("00");
    }

    private void DrawMap(Rect r, float sc, int mask, float viewT, byte focus)
    {
        for (int i = 0; i < _rooms.Count; i++)
        {
            Vector2 a = Map(_rooms[i].mn, r);
            Vector2 d = Map(_rooms[i].mx, r);
            GuiDraw.FillRounded(new Rect(Mathf.Min(a.x, d.x), Mathf.Min(a.y, d.y), Mathf.Abs(d.x - a.x), Mathf.Abs(d.y - a.y)), new Color(0.55f, 0.6f, 0.72f, 0.10f), 4);
        }

        // Paths moved to bit 8 when the Teleport ("TP") column was inserted at bit 7.
        if ((mask & (1 << 8)) != 0)
            DrawPaths(r, sc, viewT, focus);

        for (int i = 0; i < _events.Count; i++)
        {
            Ev ev = _events[i];
            // Sabotage/Meeting are positionless (recorded at 0,0) and only appear on the slider.
            // Everything else, teleports included, has a real map position and gets a marker.
            if (ev.Type == (byte)Rt.Sabotage || ev.Type == (byte)Rt.Meeting)
                continue;
            if ((mask & (1 << ev.Type)) == 0 || ev.T > viewT)
                continue;
            if (focus != 255 && ev.Pid != focus)
                continue;
            Color col = EvColor(ev.Type);
            Vector2 pa = Map(ev.A, r);
            if (ev.Type == (byte)Rt.Kill)
            {
                Vector2 pb = Map(ev.B, r);
                if ((ev.B - ev.A).sqrMagnitude < 100f)
                    Line(pa, pb, new Color(0.95f, 0.25f, 0.25f, 0.8f), 2.4f * sc);
                Marker(pb, sc, new Color(0.9f, 0.28f, 0.28f), "x");
            }
            else if (ev.Type == (byte)Rt.Teleport)
            {
                // Draw the jump: a line from origin (A) to destination (B) with a T at each end.
                // Right-click teleports (Flag == 1) happen constantly, so their markers are drawn
                // smaller to keep the map readable; menu/location/player teleports stay full-size.
                Vector2 pb = Map(ev.B, r);
                bool quick = ev.Flag == 1;
                Line(pa, pb, A(col, 0.7f), 1.8f * sc);
                TeleMarker(pb, sc, col, quick);
                TeleMarker(pa, sc, col, quick);
                continue; // skip the generic single-marker draw below
            }
            Marker(pa, sc, col, EvLetter(ev.Type));
        }

        foreach (var kv in _paths)
        {
            if (focus != 255 && kv.Key != focus)
                continue;
            if (!PosAt(kv.Value, viewT, out Vector2 pos))
                continue;
            Vector2 sp = Map(pos, r);
            Color col = PlayerColor(_color.TryGetValue(kv.Key, out int cid) ? cid : 0);
            Dot(sp, 9f * sc, A(Color.black, 0.55f));
            Dot(sp, 7f * sc, col);
        }
    }

    // --- Path rendering (cached texture) ---
    // Movement trails used to be drawn as one GUI draw call per segment (thousands per frame),
    // which lagged the game. Instead we CPU-rasterize all trails into a single texture and blit
    // it once. The texture is only rebuilt when the data, view time, focus, size or map changes,
    // so a live/paused view costs one GUI.Box per frame.
    private static Texture2D _pathTex;
    private static Color32[] _pathPx;
    private static int _ptW = -1, _ptH = -1, _ptSig = -1;
    private static float _ptViewT = float.NaN;
    private static float _ptAt;
    private static GUIStyle _pathStyle;

    private void DrawPaths(Rect r, float sc, float viewT, byte focus)
    {
        int w = Mathf.Clamp(Mathf.RoundToInt(r.width), 1, 1024);
        int h = Mathf.Clamp(Mathf.RoundToInt(r.height), 1, 1024);

        int sig = PathSig(w, h, focus);
        // Data/size/map changes must rebuild immediately. A changing view time (during playback)
        // is throttled to ~30 fps so we don't rasterize the whole trail texture every single frame.
        bool hard = _pathTex == null || sig != _ptSig || _ptW != w || _ptH != h;
        bool viewChanged = viewT != _ptViewT;
        if (hard || (viewChanged && Time.unscaledTime - _ptAt > 0.033f))
        {
            BuildPathTex(w, h, viewT, focus, sc);
            _ptSig = sig;
            _ptViewT = viewT;
            _ptW = w;
            _ptH = h;
            _ptAt = Time.unscaledTime;
        }
        if (_pathTex == null)
            return;
        if (_pathStyle == null)
            _pathStyle = new GUIStyle();
        _pathStyle.normal.background = _pathTex;
        Color prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, prev.a);
        GUI.Box(r, GUIContent.none, _pathStyle);
        GUI.color = prev;
    }

    private static int PathSig(int w, int h, byte focus)
    {
        int s = 17;
        s = s * 31 + w;
        s = s * 31 + h;
        s = s * 31 + focus;
        s = s * 31 + _bmap;
        int tp = 0;
        foreach (var kv in _paths)
            tp += kv.Value.Count;
        s = s * 31 + tp;
        return s;
    }

    private static void BuildPathTex(int w, int h, float viewT, byte focus, float sc)
    {
        if (_pathTex == null || _pathTex.width != w || _pathTex.height != h)
        {
            if (_pathTex != null)
                UnityEngine.Object.Destroy(_pathTex);
            _pathTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _pathPx = new Color32[w * h];
        }
        System.Array.Clear(_pathPx, 0, _pathPx.Length);

        int thick = Mathf.Max(1, Mathf.RoundToInt(2.0f * sc));
        foreach (var kv in _paths)
        {
            if (focus != 255 && kv.Key != focus)
                continue;
            List<Pt> list = kv.Value;
            if (list.Count < 2)
                continue;
            int last = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].T > viewT)
                    break;
                last = i;
            }
            if (last < 1)
                continue;
            Color32 pc = PlayerColor(_color.TryGetValue(kv.Key, out int cid) ? cid : 0);
            for (int i = 1; i <= last; i++)
            {
                Vector2 wa = list[i - 1].P, wb = list[i].P;
                if ((wb - wa).sqrMagnitude > 9f)
                    continue; // skip teleports / vent jumps
                byte alpha = (byte)(Mathf.Clamp01(0.20f + 0.6f * ((float)i / (last + 1))) * 255f);
                Color32 c = new Color32(pc.r, pc.g, pc.b, alpha);
                StampLine(_pathPx, w, h, WorldPix(wa, w, h), WorldPix(wb, w, h), thick, c);
            }
        }
        _pathTex.SetPixels32(_pathPx);
        _pathTex.Apply();
    }

    // World -> pixel for the path texture. Uses ty*h (not 1-ty): a GUIStyle background texture is
    // displayed with its top row at the top of the rect, which matches Map()'s (1-ty) screen space.
    private static Vector2 WorldPix(Vector2 world, int w, int h)
    {
        float tx = (world.x - _min.x) / Mathf.Max(0.01f, _max.x - _min.x);
        float ty = (world.y - _min.y) / Mathf.Max(0.01f, _max.y - _min.y);
        return new Vector2(tx * w, ty * h);
    }

    private static void StampLine(Color32[] px, int w, int h, Vector2 a, Vector2 b, int thick, Color32 col)
    {
        float dx = b.x - a.x, dy = b.y - a.y;
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        // Hard cap: a segment can never cost more than 512 stamps, so a bad coordinate can't
        // freeze the game (with valid bounds a segment is only a few pixels anyway).
        int steps = Mathf.Clamp(Mathf.CeilToInt(len), 1, 512);
        float sx = dx / steps, sy = dy / steps;
        int half = thick / 2;
        for (int s = 0; s <= steps; s++)
        {
            int cx = Mathf.RoundToInt(a.x + sx * s);
            int cy = Mathf.RoundToInt(a.y + sy * s);
            for (int oy = -half; oy <= half; oy++)
            {
                int y = cy + oy;
                if (y < 0 || y >= h)
                    continue;
                int row = y * w;
                for (int ox = -half; ox <= half; ox++)
                {
                    int x = cx + ox;
                    if (x < 0 || x >= w)
                        continue;
                    px[row + x] = col;
                }
            }
        }
    }

    private void Marker(Vector2 c, float sc, Color col, string ch)
    {
        float s = 13f * sc;
        Dot(c, s + 4f * sc, A(Color.black, 0.7f));
        Dot(c, s, col);
        _chip.normal.textColor = Color.white;
        GUI.Label(new Rect(c.x - s / 2f, c.y - s / 2f - 1f, s, s), ch, _chip);
    }

    // A teleport marker drawn as a geometric "T" (a crossbar + a stem, two filled rects) rather than a
    // font glyph. A small font "T" rendered as a sub-pixel blob; rectangles stay a crisp T at any size.
    // Right-click ("quick") teleports are drawn smaller because they're used constantly.
    private void TeleMarker(Vector2 c, float sc, Color col, bool quick)
    {
        float s = (quick ? 11f : 15f) * sc;
        Dot(c, s + 4f * sc, A(Color.black, 0.75f));
        Dot(c, s, col);
        float g = s * 0.56f;                 // side of the T's bounding square
        float t = Mathf.Max(2f, g * 0.28f);  // stroke thickness
        float left = c.x - g / 2f, top = c.y - g / 2f;
        GuiDraw.Fill(new Rect(left, top, g, t), Color.white);         // crossbar
        GuiDraw.Fill(new Rect(c.x - t / 2f, top, t, g), Color.white); // stem
    }

    private static string EvLetter(byte t) => t switch
    {
        (byte)Rt.Kill => "K",
        (byte)Rt.Vent => "V",
        (byte)Rt.Report => "R",
        (byte)Rt.Shift => "S",
        (byte)Rt.Protect => "P",
        (byte)Rt.Teleport => "T",
        _ => "",
    };

    private static bool PosAt(List<Pt> list, float t, out Vector2 pos)
    {
        pos = default;
        int n = list.Count;
        if (n == 0)
            return false;
        if (t <= list[0].T)
        {
            pos = list[0].P;
            return true;
        }
        if (t >= list[n - 1].T)
        {
            pos = list[n - 1].P;
            return true;
        }
        for (int i = 0; i < n - 1; i++)
        {
            if (t >= list[i].T && t <= list[i + 1].T)
            {
                float span = list[i + 1].T - list[i].T;
                Vector2 a = list[i].P, b = list[i + 1].P;
                if (span <= 0.0001f || (b - a).sqrMagnitude > 9f)
                {
                    pos = a;
                    return true;
                }
                float u = (t - list[i].T) / span;
                Vector2 p0 = list[Mathf.Max(0, i - 1)].P, p3 = list[Mathf.Min(n - 1, i + 2)].P;
                if ((a - p0).sqrMagnitude > 9f)
                    p0 = a;
                if ((p3 - b).sqrMagnitude > 9f)
                    p3 = b;
                pos = Catmull(p0, a, b, p3, u);
                return true;
            }
        }
        pos = list[n - 1].P;
        return true;
    }

    private static string NameById(byte id)
    {
        try
        {
            foreach (PlayerControl pc in PlayerControl.AllPlayerControls)
                if (pc != null && pc.PlayerId == id && pc.Data != null)
                    return pc.Data.PlayerName;
        }
        catch { }
        return "#" + id;
    }

    private static string Trunc(string s, int n) => string.IsNullOrEmpty(s) ? "" : (s.Length > n ? s.Substring(0, n) : s);

    private static bool Bounds()
    {
        int map = Utils.GetCurrentMapID();
        if (map == _bmap && _min.x <= _max.x)
            return true;
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        var rooms = new List<(Vector2 mn, Vector2 mx)>();
        ShipStatus s = ShipStatus.Instance;
        if (s != null && s.AllRooms != null)
        {
            var ar = s.AllRooms;
            for (int i = 0; i < ar.Length; i++)
            {
                Collider2D c = ar[i] != null ? ar[i].roomArea : null;
                if (c == null)
                    continue;
                Bounds b = c.bounds;
                Vector2 rmn = new Vector2(b.min.x, b.min.y), rmx = new Vector2(b.max.x, b.max.y);
                Grow(ref min, ref max, rmn);
                Grow(ref min, ref max, rmx);
                rooms.Add((rmn, rmx));
            }
        }
        if (min.x > max.x)
            return false;
        Vector2 pad = (max - min) * 0.03f + Vector2.one * 0.5f;
        _min = min - pad;
        _max = max + pad;
        _bmap = map;
        _rooms.Clear();
        _rooms.AddRange(rooms);
        return true;
    }

    private static void Grow(ref Vector2 min, ref Vector2 max, Vector2 v)
    {
        if (v.x < min.x)
            min.x = v.x;
        if (v.y < min.y)
            min.y = v.y;
        if (v.x > max.x)
            max.x = v.x;
        if (v.y > max.y)
            max.y = v.y;
    }

    private static Vector2 Map(Vector2 w, Rect r)
    {
        float tx = (w.x - _min.x) / Mathf.Max(0.01f, _max.x - _min.x);
        float ty = (w.y - _min.y) / Mathf.Max(0.01f, _max.y - _min.y);
        return new Vector2(r.x + tx * r.width, r.y + (1f - ty) * r.height);
    }

    private static Color PlayerColor(int id)
    {
        try
        {
            if (Palette.PlayerColors != null && id >= 0 && id < Palette.PlayerColors.Length)
            {
                Color32 c = Palette.PlayerColors[id];
                return new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);
            }
        }
        catch { }
        return Color.white;
    }

    private static Color EvColor(byte t) => t switch
    {
        (byte)Rt.Kill => new Color(0.95f, 0.25f, 0.25f),
        (byte)Rt.Vent => new Color(0.6f, 0.6f, 0.65f),
        (byte)Rt.Report => new Color(0.30f, 0.55f, 1f),
        (byte)Rt.Shift => new Color(0.75f, 0.4f, 1f),
        (byte)Rt.Protect => new Color(0.35f, 0.85f, 0.5f),
        (byte)Rt.Sabotage => new Color(1f, 0.5f, 0.12f),
        (byte)Rt.Meeting => new Color(1f, 0.85f, 0.25f),
        (byte)Rt.Teleport => new Color(0.25f, 0.85f, 0.95f),
        _ => Color.white,
    };

    private static void Dot(Vector2 c, float s, Color col)
        => GuiDraw.FillRounded(new Rect(c.x - s / 2f, c.y - s / 2f, s, s), col, Mathf.Max(1, (int)(s / 2f)));

    private static Vector2 Catmull(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    // Rotation-free line: stamp overlapping axis-aligned squares along the segment.
    // This deliberately avoids GUIUtility.RotateAroundPivot / GUI.matrix, which does NOT
    // compose with GUI.BeginGroup clipping (the rotated quads escaped the map panel and
    // splattered colored dashes all over the screen). Plain Fill clips and scales correctly.
    private static void Line(Vector2 a, Vector2 b, Color col, float w)
    {
        float half = w * 0.5f;
        float dx = b.x - a.x, dy = b.y - a.y;
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        if (len < 0.5f)
        {
            GuiDraw.Fill(new Rect(a.x - half, a.y - half, w, w), col);
            return;
        }
        float spacing = Mathf.Max(1f, w * 0.5f);
        int steps = Mathf.Clamp(Mathf.CeilToInt(len / spacing), 1, 128);
        for (int i = 0; i <= steps; i++)
        {
            float u = (float)i / steps;
            float cx = a.x + dx * u, cy = a.y + dy * u;
            GuiDraw.Fill(new Rect(cx - half, cy - half, w, w), col);
        }
    }

    private void Drag(Event e, Rect head)
    {
        if (e == null)
            return;
        if (e.type == EventType.MouseDown && e.button == 0 && head.Contains(e.mousePosition))
        {
            _drag = true;
            _grab = e.mousePosition - new Vector2(_win.x, _win.y);
            e.Use();
        }
        else if (_drag && e.type == EventType.MouseDrag)
        {
            _win.x = e.mousePosition.x - _grab.x;
            _win.y = e.mousePosition.y - _grab.y;
            e.Use();
        }
        else if (_drag && e.type == EventType.MouseUp)
            _drag = false;
    }

    private static bool Hover(Rect r) => Event.current != null && r.Contains(Event.current.mousePosition);
    private static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

    private void Build()
    {
        if (_built)
            return;
        _built = true;
        _title = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
        _chip = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
        _muted = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
    }
}
