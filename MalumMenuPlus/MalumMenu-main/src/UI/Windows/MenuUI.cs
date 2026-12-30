using UnityEngine;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

namespace MalumMenu;

public class MenuUI : MonoBehaviour
{
    public static int windowHeight = 590;
    public static int windowWidth = 700;
    public static Rect _windowRect;
    public static Rect windowRect => _windowRect;

    public static bool isGUIActive = false;
    public static bool lastOpenedWasHydra = false;
    // Set true whenever we're in a lobby/game; the MainMenu scene-load handler uses it to auto-close the
    // Match Replay overlay and the menus only when we actually leave a game (never at startup).
    public static bool sawGameSinceMenu = false;
    private List<ITab> _tabs = new();
    private int _selectedTab;
    private Vector2 _contentScroll = Vector2.zero; // vertical scroll for the active tab's body
    private Vector2 _tabScroll = Vector2.zero;     // vertical scroll for the tab-selector column
    public static float hue; // For RGB mode
    public static float uiScale = 1f;   // menu font scaling (Menu Scale slider)
    public static float uiOpacity = 1f; // menu transparency (Menu Opacity slider)

    // Solid backdrop texture so the menu can reach FULL opacity. Unity's default IMGUI window texture is
    // itself translucent, so tinting it / lowering GUI.color alpha can never make the panel truly opaque -
    // busy game elements always bled through. We draw this solid dark fill behind the window at the current
    // Menu Opacity, so 100% opacity reads as a fully solid, readable panel.
    private static Texture2D _menuPanelTex;
    private static GUIStyle _menuPanelStyle;
    // Corner radius (unscaled points) for the backdrop - picked to sit just inside the window chrome's own
    // rounded corners so the dark fill never pokes out past them as a square.
    private const int MenuPanelCornerRadius = 12;
    // Also drawn behind every pop-up window (and offered to the scripting console) for the same reason.
    public static GUIStyle MenuPanelStyle
    {
        get
        {
            if (_menuPanelTex == null)
            {
                _menuPanelTex = BuildRoundedRectTex(MenuPanelCornerRadius, new Color(0.09f, 0.09f, 0.11f, 1f));
            }
            if (_menuPanelStyle == null)
            {
                _menuPanelStyle = new GUIStyle
                {
                    // 9-slice on the rounded corners so they stay crisp at any window size / menu scale.
                    border = new RectOffset { left = MenuPanelCornerRadius, right = MenuPanelCornerRadius, top = MenuPanelCornerRadius, bottom = MenuPanelCornerRadius }
                };
            }
            _menuPanelStyle.normal.background = _menuPanelTex;
            return _menuPanelStyle;
        }
    }

    // Builds a solid rounded-rectangle texture (corners faded to alpha 0, 1px anti-aliased) sized for
    // 9-slicing with a `radius` border, so the menu backdrop follows the window's rounded corners instead
    // of filling the rect as a square.
    private static Texture2D BuildRoundedRectTex(int radius, Color fill)
    {
        int size = radius * 2 + 2;
        int innerMax = size - 1 - radius; // = radius + 1
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(Mathf.Max(radius - x, x - innerMax), 0);
                float dy = Mathf.Max(Mathf.Max(radius - y, y - innerMax), 0);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius - dist + 0.5f); // 1 inside, 0 outside, soft 1px edge
                tex.SetPixel(x, y, new Color(fill.r, fill.g, fill.b, fill.a * a));
            }
        }

        tex.Apply();
        return tex;
    }

    private void Start()
    {
        // Add all tabs on start
        _tabs.Add(new MovementTab());
        _tabs.Add(new ESPTab());
        _tabs.Add(new RolesTab());
        _tabs.Add(new LevelTab());
        _tabs.Add(new ShipTab());
        _tabs.Add(new SchizoTab());
        _tabs.Add(new LoggingTab()); // Lobbies + Players (player log), switched with buttons in the title row
        _tabs.Add(new ChatTab());
        _tabs.Add(new OutfitsTab());
        _tabs.Add(new ConsoleTab());
        _tabs.Add(new ScriptingTab()); // hidden unless the HydralumScripting.dll add-on is installed
        _tabs.Add(new HostOnlyTab());
        _tabs.Add(new VotekickTab());
        _tabs.Add(new ConfigTab());
        _tabs.Add(new ThemesTab());
        _tabs.Add(new InfoTab());
        _tabs.Add(new PhysicsTab());

        // Instantiate 2D area of MenuUI
        _windowRect = new(
            Screen.width / 2f - windowWidth / 2f,
            Screen.height / 2f - windowHeight / 2f,
            windowWidth,
            windowHeight
        );
    }

    public void InitStyles()
    {
        GUIStylePreset.UseMenuSkin();
        GUIStylePreset.ApplyFontScale(1f);
    }

    private void LateUpdate() => GameButtonText.Tick();

    private void Update()
    {
        // First, so nothing it hides can show for a frame
        try { StreamerMode.Tick(); } catch { }

        // Show/hide the HydralumScripting add-on's console window (no-op without the add-on). First, so an error
        // in anything below can't stop the console's "still shown" heartbeat and make it flicker away.
        ScriptingAddon.Sync();

        // Switch closed pop-up windows off (and open ones on)
        try { PopupWindows.Sync(); } catch { }

        MainMenuLook.Tick();

        // Who owns the current mouse press (a Malum/Hydra window or the game): see PassiveUiElement_Patches
        PassiveUiElement_Patches.Track();

        try { VisionRangeEsp.Update(); } catch { }

        FpsUnlocker.Apply();

        // Remember we've been in a lobby/game this session. The MainMenu scene-load handler reads this so
        // it only auto-closes the overlays when we actually leave a game (not at startup, where it's false).
        if (LobbyBehaviour.Instance != null || ShipStatus.Instance != null)
            sawGameSinceMenu = true;

        MalumColorSniper.Update();

        // Vent Network hop keys (Right arrow = next / Left arrow = previous), polled here for GetKeyDown
        MalumCheats.VentNetworkInput();

        // Disco Party recolors every player on an interval while hosting

        // While a keybind button (Keybind Settings, or either menu's Menu Keybind) is waiting for a key, the
        // press is recorded there instead of toggling a menu.
        ConfigTab.CaptureWatchdog();
        if (KeybindsUI.IsCapturing || AnyMenuKeyCapture || Time.realtimeSinceStartup < ConfigTab.IgnoreMenuKeyUntil)
        {
            // nothing: KeybindsUI's OnGUI consumes this press
        }
        else if (IsBeingTyped(Utils.StringToKeycode(MalumMenu.menuKeybind.Value)))
        {
            // nothing: a letter/number menu key is being typed into a text box
        }
        else if (Input.GetKeyDown(Utils.StringToKeycode(MalumMenu.menuKeybind.Value)) && DualMenuEnabled)
        {
            // Dual Menu: the Malum key only ever toggles Malum and leaves Hydra alone (Hydra's key does the same).
            isGUIActive = !isGUIActive;
            if (isGUIActive) PlaceWindowAtMouseIfEnabled();
        }
        else if (Input.GetKeyDown(Utils.StringToKeycode(MalumMenu.menuKeybind.Value)))
        {
            bool hydraOpen = IsHydraOpen();
            if (isGUIActive || hydraOpen)
            {
                lastOpenedWasHydra = hydraOpen;
                isGUIActive = false;
                CloseHydraMenu();
            }
            else
            {
                if (lastOpenedWasHydra)
                {
                    OpenHydraOnKeybind();
                }
                else
                {
                    isGUIActive = true;
                    PlaceWindowAtMouseIfEnabled();
                }
            }
        }

        if (CheatToggles.rgbMode)
        {
            hue += Time.deltaTime * 0.3f; // Adjust speed of color change, higher multiplier = faster
            if (hue > 1f) hue -= 1f; // Loop hue back to 0 when it exceeds 1
        }

        if (CheatToggles.panicMode) Utils.Panic();

        if (ModManager.Instance != null && ModManager.Instance.ModStamp != null)
        {
            ModManager.Instance.ModStamp.enabled = false;
        }

        if (CheatToggles.openConfig)
        {
            Utils.OpenConfigFile();
            CheatToggles.openConfig = false;
        }

        if (CheatToggles.reloadConfig)
        {
            MalumMenu.Plugin.Config.Reload();
            CheatToggles.reloadConfig = false;
        }

        if (CheatToggles.saveProfile)
        {
            CheatToggles.saveProfile = false; // Disable first to avoid saving it to profile
            CheatToggles.SaveTogglesToProfile();
        }

        if (CheatToggles.loadProfile)
        {
            CheatToggles.LoadTogglesFromProfile();
            CheatToggles.loadProfile = false;
        }

        // Some cheats only work if the LocalPlayer exists, so they are turned off if it does not
        if(!Utils.isPlayer)
        {
            CheatToggles.setFakeRole = false;
            CheatToggles.setFakeAlive = false;
            CheatToggles.telekillPlayer = false;
            CheatToggles.teleportPlayer = false;
            CheatToggles.spectate = false;
            CheatToggles.freecam = false;
            CheatToggles.callMeeting = false;
        }

        // Some cheats only work if the ship exists, so they are turned off if it does not
        if(!Utils.isShip)
        {
            CheatToggles.sabotageMap = false;
            CheatToggles.sabotageAll = false;
            CheatToggles.unfixableLights = false;
            CheatToggles.unfixableComms = false;
            CheatToggles.completeMyTasks = false;
            // autoCompleteTasks is intentionally NOT reset here: it's a persistent toggle that
            // should be enable-able in the lobby so its "start delay" can count from the real game
            // start. Its own logic already no-ops until Utils.isInGame, so leaving it on is safe.
            CheatToggles.kickVents = false;
            CheatToggles.disableVents = false;
            CheatToggles.reportBody = false;
            CheatToggles.closeMeeting = false;
            CheatToggles.openMeeting = false;
            CheatToggles.reactorSab = false;
            CheatToggles.oxygenSab = false;
            CheatToggles.commsSab = false;
            CheatToggles.elecSab = false;
            CheatToggles.mushSab = false;
            CheatToggles.closeAllDoors = false;
            CheatToggles.openAllDoors = false;
            CheatToggles.spamCloseAllDoors = false;
            CheatToggles.spamOpenAllDoors = false;
            CheatToggles.mushSpore = false;

            MalumCheats.StopShipAnimCheats();
        }

        if(!Utils.isHost && !Utils.isFreePlay)
        {
            CheatToggles.telekillPlayer = false;
            MalumLevelLoop.blockGameEnd = false;
            CheatToggles.showProtectMenu = false;
            CheatToggles.noOptionsLimits = false;
            CheatToggles.showHostSettings = false;
        }

        AnnouncementManager.Update();
        PresenceTracker.UpdateMainThread();
    }

    // Cached overlay text and styles (see the Ping/FPS and clock overlays below)
    private static int _overlayPing = int.MinValue, _overlayFps = int.MinValue, _pingStyleFont, _clockStyleFont;
    private static string _pingRich, _pingPlain, _clockText, _clockFmt;
    private static long _clockSecond;
    private static GUIStyle _pingStyle, _clockStyle;

    public void OnGUI()
    {
        GUIStylePreset.UseMenuSkin();
        PresenceTracker.RenderLockoutModalGUI();
        if (PresenceTracker.IsOutdated || (System.AppDomain.CurrentDomain.GetData("HydralumOutdated") is bool b && b))
        {
            return;
        }

        AnnouncementManager.RenderToastGUI();

        if (CheatToggles.radar && !MalumMenu.isPanicked)
        {
            RadarUI.DrawGui();
        }
        
        if (MalumMenu.replayUI != null) 
        {
            MalumMenu.replayUI.DrawGui();
        }

        if (!string.IsNullOrEmpty(MalumCheats.VentNetworkLabel) && !MalumMenu.isPanicked)
        {
            // Scale the font and vertical offset with the resolution (relative to 1080p) so the label
            // isn't tiny on WQXGA / 4K displays.
            float dpi = Mathf.Max(1f, Screen.height / 1080f);

            GUIStyle labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.RoundToInt(26f * dpi),
                fontStyle = FontStyle.Bold
            };

            float y = Screen.height - 250f * dpi;
            float h = 50f * dpi;

            // Draw drop shadow
            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(0, y + 2f * dpi, Screen.width, h), MalumCheats.VentNetworkLabelShadow, labelStyle);

            // Draw text
            GUI.color = Color.white;
            GUI.Label(new Rect(0, y, Screen.width, h), MalumCheats.VentNetworkLabel, labelStyle);
        }

        // Centred Ping / FPS overlay - replaces the game's off-centre ping so the line stays dead-centre
        // (drawn in a full-width, centre-aligned rect, so it sits at true screen centre regardless of length).
        // Only while actually inside a lobby or a live game - not the main menu and not while searching for
        // a lobby (matchmaking is still NetworkModes.OnlineGame, but LobbyBehaviour/ShipStatus don't exist yet).
        // FPS is a local stat, so it shows wherever it's enabled (menu, lobby, freeplay, in-game). Ping needs
        // an actual server connection, so it's still limited to an online lobby/game (not the main menu and not
        // while searching for a lobby - matchmaking is still NetworkModes.OnlineGame, but LobbyBehaviour/ShipStatus
        // don't exist yet). Previously FPS was bundled under Ping's online-only gate, so it silently didn't show
        // in freeplay/local/menu.
        bool showFpsNow = CheatToggles.showFps && !MalumMenu.isPanicked;
        bool showPingNow = CheatToggles.showPing && !MalumMenu.isPanicked
            && AmongUsClient.Instance != null && AmongUsClient.Instance.NetworkMode == NetworkModes.OnlineGame
            && (LobbyBehaviour.Instance != null || ShipStatus.Instance != null);

        // Overlay labels only need drawing on the Repaint pass (OnGUI runs several times a frame), and their text
        // and style are rebuilt only when they change: building them every pass made memory constantly.
        bool repaint = Event.current != null && Event.current.type == EventType.Repaint;

        if ((showFpsNow || showPingNow) && repaint)
        {
            float pfDpi = Mathf.Max(1f, Screen.height / 1080f);

            int ping = showPingNow ? AmongUsClient.Instance.Ping : -1;
            int fps = showFpsNow ? Utils.GetFps() : -1;
            if (ping != _overlayPing || fps != _overlayFps || _pingRich == null)
            {
                _overlayPing = ping; _overlayFps = fps;
                string rich = "", plain = "";
                if (showPingNow)
                {
                    rich += Utils.GetColoredPingText($"PING: {ping} ms", ping);
                    plain += $"PING: {ping} ms";
                }
                if (showFpsNow)
                {
                    if (rich.Length > 0) { rich += "   "; plain += "   "; }
                    string fpsColor = fps >= 60 ? "#00ff00ff" : (fps >= 30 ? "#ffff00ff" : "#ff0000ff");
                    rich += $"<color={fpsColor}>FPS: {fps}</color>";
                    plain += $"FPS: {fps}";
                }
                _pingRich = rich; _pingPlain = plain;
            }
            string richText = _pingRich, plainText = _pingPlain;

            if (richText.Length > 0)
            {
                int pingFont = Mathf.RoundToInt(22f * pfDpi);
                if (_pingStyle == null || _pingStyleFont != pingFont)
                {
                    _pingStyleFont = pingFont;
                    _pingStyle = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = pingFont,
                        fontStyle = FontStyle.Bold,
                        richText = true
                    };
                }
                GUIStyle pingStyle = _pingStyle;

                float pfH = 30f * pfDpi;
                float pfY = Screen.height - 48f * pfDpi;

                // Drop shadow (plain text so the dark colour isn't overridden by the rich-text tags)
                GUI.color = new Color(0, 0, 0, 0.8f);
                GUI.Label(new Rect(0, pfY + 2f * pfDpi, Screen.width, pfH), plainText, pingStyle);

                // Main text
                GUI.color = Color.white;
                GUI.Label(new Rect(0, pfY, Screen.width, pfH), richText, pingStyle);
            }
        }

        // Clock overlay: live date + time pinned to the bottom-left corner, shown
        // everywhere (menu, lobby, in-game). Respects the 24hr/12hr setting used elsewhere.
        if (CheatToggles.showClock && !MalumMenu.isPanicked && repaint)
        {
            float cDpi = Mathf.Max(1f, Screen.height / 1080f);
            string fmt = CheatToggles.chatTimestamp24hr
                ? "ddd, MMM d, yyyy   •   HH:mm:ss"
                : "ddd, MMM d, yyyy   •   h:mm:ss tt";
            // The text changes once a second, so only rebuild it then
            var nowTime = System.DateTime.Now;
            long second = nowTime.Ticks / System.TimeSpan.TicksPerSecond;
            if (second != _clockSecond || fmt != _clockFmt || _clockText == null)
            {
                _clockSecond = second; _clockFmt = fmt;
                _clockText = nowTime.ToString(fmt);
            }
            string clock = _clockText;

            int clockFont = Mathf.RoundToInt(16f * cDpi);
            if (_clockStyle == null || _clockStyleFont != clockFont)
            {
                _clockStyleFont = clockFont;
                _clockStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.LowerLeft,
                    fontSize = clockFont,
                    fontStyle = FontStyle.Bold,
                    richText = true
                };
            }
            var clockStyle = _clockStyle;

            float cPad = 10f * cDpi;
            float cH = 26f * cDpi;
            var cRect = new Rect(cPad, Screen.height - cH - cPad, Screen.width, cH);

            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(cRect.x + 1.5f * cDpi, cRect.y + 1.5f * cDpi, cRect.width, cRect.height), clock, clockStyle);
            GUI.color = Color.white;
            GUI.Label(cRect, clock, clockStyle);
        }

        if (!isGUIActive || MalumMenu.isPanicked) return;

        InitStyles();

        UIHelpers.ApplyUIColor();

        var previousColor = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, uiOpacity);

        var prevMatrix = GUI.matrix;
        GUIUtility.ScaleAroundPivot(new Vector2(uiScale, uiScale), _windowRect.position);

        // Opaque backdrop behind the window (at the current Menu Opacity) so 100% opacity is truly solid.
        // The window's own translucent chrome + content still draw on top, so the title/look are preserved.
        // Drawn as a GUI.Box with a solid background style - GUI.DrawTexture is one of the IMGUI methods that
        // can't be unstripped under IL2CPP ("Method unstripping failed") and throws, which was blanking the menu.
        var prevPanelBg = GUI.backgroundColor;
        GUI.backgroundColor = Color.white; // don't tint the dark panel with the current theme colour
        GUI.Box(_windowRect, GUIContent.none, MenuPanelStyle);
        GUI.backgroundColor = prevPanelBg;

        _windowRect = GUI.Window((int)WindowId.MenuUI, _windowRect, (GUI.WindowFunction)WindowFunction, $"Hydralum v{PresenceTracker.CurrentHydralumVersion} - Malum Menu v{MalumMenu.malumVersion}  |  Online: {PresenceTracker.GetOnlineCount()}");

        GUI.matrix = prevMatrix;
        GUI.color = previousColor;
    }

    // Level tab: only with Show "Level" Tab. Stuff tab: only with Show "Stuff" Tab. Scripting tab: only when the HydralumScripting.dll add-on is present.
    private static bool IsTabHidden(ITab tab) =>
        (tab is LevelTab && !CheatToggles.showLevelTab) || (tab is PhysicsTab && !CheatToggles.showStuffTab) || (tab is ScriptingTab && !ScriptingAddon.Available);

    public void WindowFunction(int windowID)
    {
        // Streamer Mode switches some toggles off: show and change the real ones
        using var real = StreamerMode.RealToggles();

        GUILayout.BeginHorizontal();

        // Left tab selector (18% width), scrollable so a long tab list can't run off the bottom
        GUILayout.BeginVertical(GUILayout.Width(windowWidth * 0.18f));
        // Vertical-only: hide the horizontal scrollbar (GUIStyle.none) so the vertical bar eating a
        // few px of width can't trip a phantom horizontal bar. Vertical shows on demand.
        _tabScroll = GUILayout.BeginScrollView(_tabScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (IsTabHidden(_tabs[i]))
            {
                if (_selectedTab == i) _selectedTab = 0;
                continue;
            }

            Color standardColor = GUI.backgroundColor;

            if (_selectedTab == i)
            {
                GUI.backgroundColor = new Color(0.2f, 0.2f, 0.2f);
            }
            else
            {
                GUI.backgroundColor = UIHelpers.GetGradientColor(i * 35f);
            }

            if (GUILayout.Button(_tabs[i].name, GUIStylePreset.TabButton, GUILayout.Height(30)))
                _selectedTab = i;

            GUI.backgroundColor = standardColor;
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();

        // Vertical separator line + invisible space to create gap between the tab selector and the content
        GUILayout.Box("", GUIStylePreset.Separator, GUILayout.Width(1f), GUILayout.ExpandHeight(true));
        GUILayout.Space(10f);

        // Right tab content and controls: fill the remaining width (rather than a fixed 0.85 that
        // overflowed the window's right edge and pushed the scroll bar off-screen).
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));

        // Tab-specific content
        if (_selectedTab >= 0 && _selectedTab < _tabs.Count)
        {
            if (IsTabHidden(_tabs[_selectedTab]))
            {
                _selectedTab = 0;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label(_tabs[_selectedTab].name, GUIStylePreset.TabTitle);
            if (_tabs[_selectedTab] is ITabHeader header) header.DrawHeader();
            GUILayout.FlexibleSpace();
            Color defaultBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.1f, 0.5f, 0.9f);
            if (GUILayout.Button("Switch", GUIStylePreset.NormalButton, GUILayout.Width(90), GUILayout.Height(24)))
            {
                SwitchToHydra();
            }
            GUI.backgroundColor = defaultBg;
            GUILayout.EndHorizontal();

            // Scroll the tab body so long tabs (or a smaller menu scale) don't run off the bottom.
            // The title above stays fixed; only the controls scroll. A vertical scrollbar appears
            // automatically when needed, and the flexible content reflows to keep width in-bounds.
            _contentScroll = GUILayout.BeginScrollView(_contentScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            try
            {
                _tabs[_selectedTab].Draw();
            }
            catch (System.Exception ex)
            {
                GUILayout.Label($"<color=red>Error rendering {_tabs[_selectedTab].name} tab:</color>\n<size=11>{ex.Message}</size>", GUIStylePreset.Hint);
            }

            GUILayout.EndScrollView();
        }

        GUILayout.EndVertical();

        GUILayout.EndHorizontal();
        // Make the window draggable
        GUI.DragWindow();
    }

    private static System.Type _cachedHydraUIType = null;
    private static System.Reflection.FieldInfo _cachedHydraVisField = null;
    private static System.Reflection.FieldInfo _cachedHydraPosField = null;
    private static System.Reflection.PropertyInfo _cachedHydraSizeProp = null;
    private static bool _hydraReflectionCached = false;
    private static System.Reflection.FieldInfo _cachedHydraMainUIInstanceField = null;
    private static System.Reflection.MethodInfo _cachedHydraSetTabMethod = null;
    private static System.Reflection.MethodInfo _cachedHydraPlaceAtMouseMethod = null;

    // Keybind "actions": names here run a method instead of flipping a CheatToggles bool (see
    // KeybindListener). The matching bool fields in CheatToggles exist only so these can be bound and saved.
    public static readonly System.Collections.Generic.Dictionary<string, System.Action> KeybindActions = new()
    {
        { "switchMenu", SwitchMenuKeybind },
        { "openHydraPlayers", () => OpenHydraTab("Players") },
        { "openHydraHost", () => OpenHydraTab("Host") },
    };

    public static System.Type GetHydraUIType()
    {
        if (_cachedHydraUIType != null) return _cachedHydraUIType;
        foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            _cachedHydraUIType = asm.GetType("HydraMenu.ui.MainUI");
            if (_cachedHydraUIType != null)
            {
                _cachedHydraVisField = _cachedHydraUIType.GetField("visible", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (_cachedHydraVisField == null)
                {
                    _cachedHydraVisField = _cachedHydraUIType.GetField("visible", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                    System.Type hydraType = asm.GetType("HydraMenu.Hydra");
                    if (hydraType != null)
                    {
                        _cachedHydraMainUIInstanceField = hydraType.GetField("mainUI", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    }
                }
                _cachedHydraPosField = _cachedHydraUIType.GetField("windowPosition", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                _cachedHydraSizeProp = _cachedHydraUIType.GetProperty("WindowSize", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                _cachedHydraSetTabMethod = _cachedHydraUIType.GetMethod("SetActiveTabByName", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                _cachedHydraPlaceAtMouseMethod = _cachedHydraUIType.GetMethod("PlaceAtMouseIfEnabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                _hydraReflectionCached = true;
                break;
            }
        }
        return _cachedHydraUIType;
    }

    private static void SetHydraVisible(bool value)
    {
        if (_cachedHydraVisField != null)
        {
            object instance = _cachedHydraVisField.IsStatic ? null : _cachedHydraMainUIInstanceField?.GetValue(null);
            _cachedHydraVisField.SetValue(instance, value);
        }
    }

    private static bool GetHydraVisible()
    {
        if (_cachedHydraVisField != null)
        {
            object instance = _cachedHydraVisField.IsStatic ? null : _cachedHydraMainUIInstanceField?.GetValue(null);
            return (bool)_cachedHydraVisField.GetValue(instance);
        }
        return false;
    }

    private static bool HydraAvailable()
    {
        try { return GetHydraUIType() != null && _hydraReflectionCached && _cachedHydraVisField != null; }
        catch { return false; }
    }

    public static void SwitchToHydra()
    {
        // Only change Malum's state once we know Hydra can actually open; otherwise Delete would keep trying to
        // reopen a Hydra that isn't there and Malum could never be reopened.
        if (!HydraAvailable())
        {
            Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
            return;
        }

        lastOpenedWasHydra = true;
        isGUIActive = false;
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                if (_cachedHydraPosField != null)
                {
                    _cachedHydraPosField.SetValue(null, new Vector2(_windowRect.x, _windowRect.y));
                }

                if (_cachedHydraVisField != null)
                {
                    SetHydraVisible(true);
                    return;
                }
            }

            Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogError($"Error switching to Hydra: {ex}");
        }
    }

    public static void OpenHydraOnKeybind()
    {
        // Only change Malum's state once we know Hydra can actually open; otherwise Delete would keep trying to
        // reopen a Hydra that isn't there and Malum could never be reopened.
        if (!HydraAvailable())
        {
            Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
            return;
        }

        lastOpenedWasHydra = true;
        isGUIActive = false;
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                // Hydra has its own Open on Cursor setting (Hydra > Config); let it place itself.
                _cachedHydraPlaceAtMouseMethod?.Invoke(null, null);

                if (_cachedHydraVisField != null)
                {
                    SetHydraVisible(true);
                }
            }
            else
            {
                Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
            }
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogError($"Error opening Hydra: {ex}");
        }
    }

    // Dual Menu (Config > Menu): both menus may be open at once. Shared with HydraMenu through AppDomain data so
    // Hydra's key handler can read it without a reference to this DLL.
    public const string DualMenuDataKey = "HydralumDualMenu";
    public static bool DualMenuEnabled => MalumMenu.dualMenu != null && MalumMenu.dualMenu.Value;

    public static void PublishDualMenu()
    {
        try { System.AppDomain.CurrentDomain.SetData(DualMenuDataKey, DualMenuEnabled); } catch { }
    }

    // Menu keys are shared the same way so each menu can show the other's key and refuse to take it:
    // Malum publishes its key, Hydra publishes its own (HydraMenu > Config > Menu Keybind).
    public const string MalumKeyDataKey = "HydralumMalumKey";
    public const string HydraKeyDataKey = "HydralumHydraKey";
    // Set while either menu's keybind button is waiting for a key; both menus ignore their keys meanwhile.
    public const string MalumKeyCaptureDataKey = "HydralumMalumKeyCapture";
    public const string HydraKeyCaptureDataKey = "HydralumHydraKeyCapture";

    public static void PublishMenuKey()
    {
        string key = string.IsNullOrEmpty(MalumMenu.menuKeybind?.Value) ? "Delete" : MalumMenu.menuKeybind.Value;
        try { System.AppDomain.CurrentDomain.SetData(MalumKeyDataKey, key); } catch { }
    }

    public static string HydraKeyName
    {
        get
        {
            try { return System.AppDomain.CurrentDomain.GetData(HydraKeyDataKey) is string s && s.Length > 0 ? s : "Insert"; }
            catch { return "Insert"; }
        }
    }

    public static void SetMenuKeyCapture(string dataKey, bool on)
    {
        try { System.AppDomain.CurrentDomain.SetData(dataKey, on); } catch { }
    }

    // Called by every text box each time it's drawn while you type in it, so both menus' keys ignore what you type.
    // Hydra's text boxes set the same value.
    public const string TypingFrameDataKey = "HydralumTypingFrame";

    public static void MarkTyping()
    {
        try { System.AppDomain.CurrentDomain.SetData(TypingFrameDataKey, Time.frameCount); } catch { }
    }

    // True for a letter, number or symbol key while you're typing somewhere: the press is text, not a hotkey.
    public static bool IsBeingTyped(KeyCode key) => IsTypableKey(key) && IsTypingAnywhere();

    // Typing in either menu's text boxes or in the game's chat
    private static bool IsTypingAnywhere()
    {
        try
        {
            if (System.AppDomain.CurrentDomain.GetData(TypingFrameDataKey) is int frame && Time.frameCount - frame <= 2) return true;
            return HudManager.InstanceExists && HudManager.Instance.Chat && HudManager.Instance.Chat.IsOpenOrOpening;
        }
        catch { return false; }
    }

    // Keys that type something. Delete, Insert, F-keys and so on keep working while you type.
    private static bool IsTypableKey(KeyCode key)
    {
        return (key >= KeyCode.Space && key < KeyCode.Delete) || (key >= KeyCode.Keypad0 && key <= KeyCode.KeypadEquals)
            || key == KeyCode.Backspace || key == KeyCode.Return;
    }

    private static bool DataFlag(string dataKey)
    {
        try { return System.AppDomain.CurrentDomain.GetData(dataKey) is bool b && b; }
        catch { return false; }
    }

    // Set by the optional HydralumScripting add-on while you type in its code editor.
    public const string TextInputDataKey = "HydralumTextInputActive";
    public static bool TextInputActive => DataFlag(TextInputDataKey);

    // True while a keybind button waits for a key, or while you type in the scripting editor: menu keys and
    // keybinds stay quiet so the key press goes where you're typing.
    public static bool AnyMenuKeyCapture => MenuKeyCaptureActive || TextInputActive;

    // Only the keybind buttons (Malum's or Hydra's menu key) waiting for a key, not typing in the editor.
    public static bool MenuKeyCaptureActive => DataFlag(MalumKeyCaptureDataKey) || DataFlag(HydraKeyCaptureDataKey);

    private static void PlaceWindowAtMouseIfEnabled()
    {
        if (!MalumMenu.menuOpenOnMouse.Value) return;
        Vector2 mousePosition = Input.mousePosition;
        float x = Mathf.Clamp(mousePosition.x, 0, Mathf.Max(0, Screen.width - _windowRect.width));
        float y = Mathf.Clamp(Screen.height - mousePosition.y, 0, Mathf.Max(0, Screen.height - _windowRect.height));
        _windowRect.position = new Vector2(x, y);
    }

    // "Switch Menu" hotkey: swap between whichever menu is open. Malum open -> Hydra; Hydra open -> Malum;
    // if neither is open, do nothing (so the key never pops a menu up unexpectedly).
    private static void SwitchMenuKeybind()
    {
        if (isGUIActive) SwitchToHydra();
        else if (IsHydraOpen()) SwitchHydraToMalum();
    }

    // Reverse of SwitchToHydra: close Hydra, open Malum in the same spot Hydra was sitting.
    public static void SwitchHydraToMalum()
    {
        lastOpenedWasHydra = false;
        try
        {
            Rect hr = GetHydraRect();
            if (hr != Rect.zero) { _windowRect.x = hr.x; _windowRect.y = hr.y; }
            CloseHydraMenu();
            isGUIActive = true;
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogError($"Error switching to Malum: {ex}");
        }
    }

    // "Hydra: <Tab>" hotkeys: make sure Hydra is open (switching from Malum if needed) and jump to the named
    // tab. If Hydra is already open it just changes the tab.
    public static void OpenHydraTab(string tabName)
    {
        // Only change Malum's state once we know Hydra can actually open; otherwise Delete would keep trying to
        // reopen a Hydra that isn't there and Malum could never be reopened.
        if (!HydraAvailable())
        {
            Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
            return;
        }

        lastOpenedWasHydra = true;
        if (!DualMenuEnabled) isGUIActive = false; // close Malum if it was the one open (kept open in Dual Menu)
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                // Bring Hydra to Malum's last position when it wasn't already showing, so the switch is seamless.
                if (!GetHydraVisible() && _cachedHydraPosField != null)
                {
                    _cachedHydraPosField.SetValue(null, new Vector2(_windowRect.x, _windowRect.y));
                }

                _cachedHydraSetTabMethod?.Invoke(null, new object[] { tabName });
                SetHydraVisible(true);
            }
            else
            {
                Utils.ShowPopup("\nHydraMenu DLL is not loaded in game");
            }
        }
        catch (System.Exception ex)
        {
            MalumMenu.Log?.LogError($"Error opening Hydra tab '{tabName}': {ex}");
        }
    }

    public static void CloseHydraMenu()
    {
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                if (_cachedHydraVisField != null)
                {
                    SetHydraVisible(false);
                }
            }
        }
        catch { }
    }

    public static bool IsHydraOpen()
    {
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                if (_cachedHydraVisField != null)
                {
                    return GetHydraVisible();
                }
            }
        }
        catch { }
        return false;
    }

    public static Rect GetHydraRect()
    {
        try
        {
            if (GetHydraUIType() != null && _hydraReflectionCached)
            {
                if (_cachedHydraVisField != null && GetHydraVisible())
                {
                    Vector2 pos = _cachedHydraPosField != null ? (Vector2)_cachedHydraPosField.GetValue(null) : new Vector2(250, 100);
                    Vector2 size = _cachedHydraSizeProp != null ? (Vector2)_cachedHydraSizeProp.GetValue(null, null) : new Vector2(500, 470);
                    return new Rect(pos.x, pos.y, size.x, size.y);
                }
            }
        }
        catch { }
        return Rect.zero;
    }

    private static System.Type _cachedDevMenuUIType;
    private static System.Reflection.FieldInfo _cachedDevMenuIsOpenField;
    private static System.Reflection.FieldInfo _cachedDevMenuRectField;
    private static bool _devMenuReflectionCached = false;

    public static System.Type GetDevMenuUIType()
    {
        if (_cachedDevMenuUIType != null) return _cachedDevMenuUIType;
        foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                _cachedDevMenuUIType = asm.GetType("HydralumDevConsole.DevConsoleUI");
                if (_cachedDevMenuUIType != null)
                {
                    _cachedDevMenuIsOpenField = _cachedDevMenuUIType.GetField("IsOpenStatic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    _cachedDevMenuRectField = _cachedDevMenuUIType.GetField("WindowRectStatic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    _devMenuReflectionCached = true;
                    break;
                }
            }
            catch { }
        }
        return _cachedDevMenuUIType;
    }

    public static Rect GetDevMenuRect()
    {
        try
        {
            if (GetDevMenuUIType() != null && _devMenuReflectionCached)
            {
                if (_cachedDevMenuIsOpenField != null && (bool)_cachedDevMenuIsOpenField.GetValue(null))
                {
                    if (_cachedDevMenuRectField != null)
                    {
                        return (Rect)_cachedDevMenuRectField.GetValue(null);
                    }
                }
            }
        }
        catch { }
        return Rect.zero;
    }
}
