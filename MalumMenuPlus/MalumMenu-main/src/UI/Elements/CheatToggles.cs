using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AmongUs.GameOptions;
using UnityEngine;

namespace MalumMenu;

public struct CheatToggles
{
    // Movement
    public static bool invisibility; // serverside/networked invisibility (see MalumInvisibility)
    public static bool disco;
    public static float discoSpeed = 6f; // color changes per second
    public static bool noClip;
    public static bool teleportPlayer;
    public static bool teleportCursor;
    public static bool invertControls;
    public static bool useSnapToRpc = true;

    // Hand Animations
    public static bool handAnimEnabled;
    public static int handAnimPattern = 0;
    public static float handAnimSpeed = 1.0f;
    public static float handAnimRadius = 1.0f;
    public static byte handAnimTargetId = 255;

    // Roles
    public static bool setFakeRole;
    public static bool setFakeAlive;
    public static bool noKillCd;
    public static bool showTasksMenu;
    public static bool completeMyTasks;
    public static bool autoCompleteTasks;
    public static bool autoCompleteNoAlwaysUpdates;

    // Momentary keybind "actions" (not real toggles). They auto-register into ToggleFields like every other
    // bool, which is what lets them be bound in the Keybind menu and saved to the profile. KeybindListener
    // runs an Action for these names instead of flipping the bool (see MenuUI.KeybindActions), so the value
    // itself is never used.
    public static bool switchMenu;        // swap between Malum and Hydra (like the Switch button)
    public static bool openHydraPlayers;  // jump to Hydra's Players tab
    public static bool openHydraHost;     // jump to Hydra's Host tab

    public static float autoCompleteDelay = 10f;
    public static float autoCompleteInterval = 10f;
    public static bool impostorTasks;
    public static bool killReach;
    public static bool killAnyone;
    public static bool endlessSsDuration;
    public static bool endlessBattery;
    public static bool endlessTracking;
    public static bool noTrackingCooldown;
    public static bool noTrackingDelay;
    public static bool trackReach;
    public static bool interrogateReach;
    public static bool noInterrogateCooldown;
    public static bool noVitalsCooldown;
    public static bool noVentCooldown;
    public static bool endlessVentTime;
    public static bool killVanished;
    public static bool noShapeshiftAnim;
    public static bool noShapeshiftCooldown;

    // Influencer (SpiritGuide)
    public static bool spiritGuideReach; // Infinite Message Range

    // Guardian Angel
    public static bool gaInfiniteRange;
    public static bool gaIgnoreImpostors;
    public static bool gaNoCooldown;

    // Detective
    public static bool autoDetectiveLocation; // auto-fill the room a victim died in on new notes pages
    public static bool maxSuspects; // always 4 suspects per case

    // Any role / ghosts
    public static bool bypassComms; // use role abilities while comms are sabotaged
    public static bool ghostFixSabotage;
    public static bool voteWhileDead; // host only

    // Hide and Seek seeker
    public static bool seekerVent;
    public static bool seekerMap;
    public static bool seekerPings;

    // Judge
    public static bool judgeNoTasks;
    public static bool judgeImmune;

    // ESP
    public static bool noShadows;
    public static bool seeGhosts;
    public static bool seeVanishedPhantoms;
    public static bool seeRoles;
    public static bool seePlayerInfo;
    public static bool taskArrows;
    public static bool revealVotes;
    public static bool seeLobbyInfo;
    public static bool chatColorTags;
    public static bool ventEsp;
    public static bool visionRangeEsp;
    public static bool killCooldownEsp;
    public static bool gaProtectCooldownEsp;
    public static bool advancedRoleCooldownEsp;
    public static bool showFriendCode;
    public static bool showCustomFriendCodeFeatures; // Self > Account: reveals the custom friend code controls
    public static bool useCustomFriendCode;
    public static string customFriendCode = "";
    public static bool nameTagColors;
    public static bool hideMyDevTag; // Local-only: dev hides their own [DEV] tag on this client (recording).
    public static bool showPing = true;
    public static bool showFps;
    public static bool showClock;

    // Camera
    public static bool spectate;
    public static bool zoomOut;
    public static bool freecam;

    // Minimap
    public static bool mapCrew;
    public static bool mapImps;
    public static bool mapGhosts;
    public static bool colorBasedMap;

    // Radar (On-Screen Minimap)
    public static bool radar;
    public static bool radarBodies = true;
    public static bool radarGhosts = true;
    public static bool radarDoors = true;

    public static bool radarLocked;
    public static float radarX = 12f;
    public static float radarY = 60f;
    public static int radarSize = 100;
    public static int radarOpacity = 93;
    public static int visionRangeOpacity = 50;   // Vision Range ESP circle opacity, percent

    // Tracers
    public static bool tracersImps;
    public static bool tracersCrew;
    public static bool tracersGhosts;
    public static bool tracersBodies;
    public static bool colorBasedTracers;
    public static bool distanceBasedTracers;
    public static bool hideTracersInLobby;

    // Chat
    public static bool enableChat;
    public static bool chatTimestamps;
    public static bool chatTimestamp24hr = true;
    
    public static bool chatDarkMode;

    // Advanced Chat Tags (Role / Level / Platform / HOST are shown via the ESP tab instead)
    public static bool chatShowTasks = true;
    public static bool chatShowVK = true;
    public static bool chatShowFriendCode = true;
    public static bool unlockCharacters;
    public static bool bypassUrlBlock;
    public static bool unlockClipboard;
    public static bool lowerRateLimits;

    // Chat Log (subwindow: records chat and exports it to a text file)
    public static bool showChatLog;
    public static bool recordChat;
    public static bool logIncludeTimestamp = true;
    public static bool logIncludeColor = true;
    public static bool logIncludeRole;
    public static bool logIncludeLevel;
    public static bool logIncludePlatform;
    public static bool logIncludeFriendCode;
    public static bool logIncludeTasks;
    public static bool logIncludeVotekick;
    public static bool logIncludeDeadTag = true;

    // Ship
    public static bool closeMeeting;
    public static bool openMeeting;
    public static bool voteDuringDiscussion;
    public static bool autoOpenDoorsOnUse;
    public static bool unfixableLights;
    public static bool callMeeting;
    public static bool reportBody;
    public static bool autoReportBodies;

    // Sabotage
    public static bool commsSab;
    public static bool unfixableComms;
    public static bool elecSab;
    public static bool autoMovingSwitches;
    public static bool reactorSab;
    public static bool oxygenSab;
    public static bool mushSab;
    public static bool mushSpore;
    public static bool showDoorsMenu;
    public static bool openAllDoors;
    public static bool closeAllDoors;
    public static bool spamOpenAllDoors;
    public static bool spamCloseAllDoors;
    public static bool sabotageMap;
    public static bool disableSabotage;
    // Auto-Fix Critical Sabotages: while on, repairs Reactor/Oxygen only once their countdown drops
    // to the last few seconds (see MalumSabotageCheats), so the sabotage still plays out but never ends the game.
    public static bool autoFixCriticalSab;
    // Host-only custom countdown for the critical sabotages (Reactor / Oxygen / Airship reactor): when a
    // critical sabotage starts we overwrite its Countdown with customSabTimerSeconds and let the host sync
    // it out, so everyone sees (and plays against) the custom timer. Float resets to default each session.
    public static bool customSabTimer;
    public static float customSabTimerSeconds = 30f;
    public static bool customO2Code;
    public static int o2Code = 69420; // 0-99999, shown with 5 digits
    public static bool sabotageAll;
    public static bool randomSabotage;
    // Momentary: sabotages every system at once but never touches doors (used by the Sabotage All
    // hotkey, so it can't pin doors shut in a way Fix Sabotages can't undo).
    public static bool sabotageAllNoDoors;
    // Momentary: fixes every active sabotage once, then resets. Unlike Disable Sabotage (a persistent
    // toggle that keeps blocking sabotages), this is a one-shot so sabotages can be used again after.
    public static bool fixSabotage;
    public static bool sabotageAllDoors;

    // Vents
    public static bool unlockVents;
    public static bool kickVents;
    
    // Replay
    public static bool replay;
    public static int replayMask = 511; // 9 filter columns (bits 0-8): Kill,Vent,Rep,Shift,GA,Sabo,Meet,TP,Paths
    public static bool replayClearAfterMeeting;
    public static bool replayRecording = true;
    public static int replaySize = 100;
    public static int replayOpacity = 95;
    public static bool disableVents;
    public static bool ventsExcludeSelf;
    public static bool ventNetwork;
    public static bool ventNetworkHideLines;
    public static bool ventRange;
    public static float ventRangeMult = 2.5f;
    public static bool isCheatBootingVents;

    // Animations
    public static bool animShields;
    public static bool animAsteroids;
    public static bool animEmptyGarbage;
    public static bool animMedScan;
    public static bool enableMedScan;
    public static bool animCamsInUse;
    public static bool animPet;
    public static bool moonWalk;

    // Console
    public static bool showConsole;
    public static bool showScriptingConsole; // Scripting tab (only with the HydralumScripting.dll add-on)
    public static bool logDeaths;
    public static bool logShapeshifts;
    public static bool logVents;
    public static bool logMeetings;
    public static bool logTasks;
    public static bool logGameState;
    // Console - added event loggers (see ConsoleLoggers)
    public static bool logJoins;
    public static bool logDisconnects;
    public static bool logGuardianProtect;
    public static bool logVotes;
    public static bool logVotekicks;
    public static bool notifVotekick = true;
    public static bool logVerdict;
    public static bool logSabotages;
    public static bool logChat;

    // Debug
    public static bool showDebugConsole;
    public static bool logIncomingRpcs;
    public static bool logOutgoingRpcs;

    // Host-Only
    public static bool voteImmune;
    public static bool forceRole;
    public static RoleTypes? forcedRole;
    public static bool skipMeeting;
    public static bool forceStartGame;
    public static bool noGameEnd;
    public static bool showProtectMenu;
    public static bool noOptionsLimits;
    public static bool showHostSettings;
    public static bool ejectPlayer;
    public static bool killPlayer;
    public static bool telekillPlayer;
    public static bool killAll;
    public static bool killAllCrew;
    public static bool killAllImps;
    // Host-Only
    public static bool disableCloseDoors;
    public static bool disableMeetings;
    public static bool banMidGame;
    public static bool disableSecurityCameras;
    public static bool spamReportBodies;

    // Host Role Assigner (see MalumRoleAssign / HostOnlyTab). When enabled, as host we hook
    // AssignRolesFromList to force each player's pre-chosen role.
    public static bool roleAssignerEnabled;

    // Protections - all default off (opt-in)
    public static bool preventVotekick;
    public static bool shapeshiftBypass;

    // Anticheat - detection + notifications only, all default off
    public static bool anticheat;

    // Outfits & Avatar
    public static bool colorSniper;
    public static bool colorSniperLobbyOnly;
    public static byte colorSniperTargetColor;
    public static bool showWardrobeOverlay = true;

    // Passive
    public static bool unlockFps;
    public static bool unlockFeatures;
    public static bool freeCosmetics;
    public static bool avoidPenalties;
    public static bool copyLobbyCodeOnDisconnect;
    public static bool spoofAprilFoolsDate;

    // Modes
    public static bool rgbMode;
    public static bool panicMode;

    // Level (host-only self-shield strobe; rate-capped in MalumLevelStrobe)
    public static bool levelStrobe;
    public static float levelKillsPerSecond = 8f;

    // Level loop (host-only auto game-cycle; see MalumLevelLoop)
    public static bool levelLoop;
    public static float levelLoopDuration = 30f; // seconds the shield runs each cycle (10-120)
    internal static bool jigglePhysics;
    internal static bool waterPouringPhysics;
    internal static bool installGta6;
    internal static bool nukeCyberleek;
    internal static bool longWeeWeePhysics;
    internal static bool sex;
    internal static bool launchFirework;
    internal static bool cokeCanPhysics;
    internal static bool sussy;
    internal static bool duelingForHonour;
    internal static bool musketLineBattles;
    internal static bool sexWithCyberleek;
    internal static bool ricky;
    internal static bool CreamPie;
    internal static bool letTyGamer4Rest;
    internal static bool sayGex;
    internal static bool makeTyGamer4WorkHarder;
    internal static bool goonToFortegreenFeet;
    internal static bool fuckPlayer;
    public static bool showLevelTab; // Config tab toggle: shows the Level tab (hidden by default)
    public static bool showStuffTab;

    // Opens the "Pop-up Window Scales" submenu (Config tab).
    public static bool showWindowScales;

    // Opens the "Keybind Settings" submenu (Config tab).
    public static bool showKeybindSettings;

    // Per-window scale multipliers for the pop-up windows, configured in that submenu and saved to the
    // profile. Keyed by a stable id; WindowScalesUI defines the display order and labels. Independent
    // of the main menu scale so each pop-up can be enlarged on high-resolution displays.
    public static readonly Dictionary<string, float> WindowScales = new()
    {
        { "Console", 1f },
        { "RPCConsole", 1f },
        { "Doors", 1f },
        { "Tasks", 1f },
        { "Protect", 1f },
        { "ChatLog", 1f },
        { "Wardrobe", 1f },
        { "WindowScales", 1f },
        { "Keybinds", 1f },
        { "HostSettings", 1f },
    };
    public const float MinWindowScale = 0.5f;
    public const float MaxWindowScale = 2.5f;

    public static float GetWindowScale(string key) => WindowScales.TryGetValue(key, out var v) ? v : 1f;

    // Config
    public static bool reloadConfig;
    public static bool openConfig;
    public static bool loadProfile;
    public static bool saveProfile;

    // Keybind Map: Toggle Name -> KeyCode (KeyCode.None == No Key)
    public static readonly Dictionary<string, KeyCode> Keybinds = new();

    // Optional modifier keys (Ctrl / Alt / Shift) that must be held together with a keybind's main key.
    // Parallel to Keybinds and defaults to None, so hotkeys can be combinations like Ctrl+F or Alt+Shift+D
    // to avoid clashing with game controls or other binds. KeybindListener requires an exact match.
    public static readonly Dictionary<string, KeyModifier> KeybindMods = new();

    [System.Flags]
    public enum KeyModifier { None = 0, Ctrl = 1, Alt = 2, Shift = 4 }

    // "Ctrl+Alt+Shift+" style prefix for a modifier set (empty when None), used in the profile format and UI.
    public static string ModifierPrefix(KeyModifier mods)
    {
        var s = "";
        if (mods.HasFlag(KeyModifier.Ctrl)) s += "Ctrl+";
        if (mods.HasFlag(KeyModifier.Alt)) s += "Alt+";
        if (mods.HasFlag(KeyModifier.Shift)) s += "Shift+";
        return s;
    }

    // Map for Reflection Access: Toggle Name -> FieldInfo
    public static readonly Dictionary<string, FieldInfo> ToggleFields = new();

    // Populate reflection map once at startup and initialize Keybinds with KeyCode.None
    static CheatToggles()
    {
        var fields = typeof(CheatToggles).GetFields(BindingFlags.Static | BindingFlags.Public);

        foreach (var field in fields)
        {
            if (field.FieldType != typeof(bool)) continue;
            if (field.Name == nameof(showStuffTab)) continue;

            ToggleFields[field.Name] = field;
            Keybinds[field.Name] = KeyCode.None;
            KeybindMods[field.Name] = KeyModifier.None;
        }
    }

    public static void DisablePPMCheats(string variableToKeep)
    {
        ejectPlayer = variableToKeep == "ejectPlayer" && ejectPlayer;
        reportBody = variableToKeep == "reportBody" && reportBody;
        killPlayer = variableToKeep == "killPlayer" && killPlayer;
        telekillPlayer = variableToKeep == "telekillPlayer" && telekillPlayer;
        spectate = variableToKeep == "spectate" && spectate;
        setFakeRole = variableToKeep == "setFakeRole" && setFakeRole;
        setFakeAlive = variableToKeep == "setFakeAlive" && setFakeAlive;
        forceRole = variableToKeep == "forceRole" && forceRole;
        teleportPlayer = variableToKeep == "teleportPlayer" && teleportPlayer;
    }

    public static bool ShouldPPMClose()
    {
        return !setFakeRole && !setFakeAlive && !forceRole && !ejectPlayer && !reportBody && !telekillPlayer && !killPlayer && !spectate && !teleportPlayer;
    }

    // Disables all cheat toggles by setting all to false using the cached ToggleFields
    public static void DisableAll()
    {
        foreach (var field in ToggleFields.Values)
        {
            field.SetValue(null, false);
        }
    }

    // Saves cheat toggles and their keybinds to a profile file (defaults to the current profile).
    // Format per line: ToggleName = True/False = KeyCode.KEY
    public static void SaveTogglesToProfile(string path = null)
    {
        path ??= ProfileManager.CurrentProfilePath;
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)); } catch { }

        using var writer = new StreamWriter(path);

        writer.WriteLine("# MalumProfile");
        writer.WriteLine("# Format: ToggleName = True/False = [Ctrl+][Alt+][Shift+]KeyCode.KEY");
        writer.WriteLine("# - List of supported keycodes: https://docs.unity3d.com/Packages/com.unity.tiny@0.16/api/Unity.Tiny.Input.KeyCode.html");
        writer.WriteLine("# - Setting a keybind is optional. Use KeyCode.None to not set a keybind");
        writer.WriteLine("# - Optional Ctrl+/Alt+/Shift+ prefixes require those modifiers be held with the key (e.g. Ctrl+KeyCode.F)");
        writer.WriteLine("# - Multiple toggles may have the same key, but multiple keys per toggle are NOT supported");
        writer.WriteLine("# - Keybinds are only applied after loading this profile by pressing 'Load from Profile' in the Config menu");
        writer.WriteLine();

        foreach (var field in ToggleFields.Values)
        {
            Keybinds.TryGetValue(field.Name, out var key);  // If no key is set then write KeyCode.None
            KeybindMods.TryGetValue(field.Name, out var mods);
            writer.WriteLine($"{field.Name} = {field.GetValue(null)} = {ModifierPrefix(mods)}KeyCode.{key}");
        }

        writer.WriteLine();
        writer.WriteLine("# FPS limit used by the Unlock FPS toggle (30 - 240)");
        writer.WriteLine($"FpsLimit = {FpsUnlocker.TargetFps}");

        writer.WriteLine();
        writer.WriteLine("# Outfits / Color Sniper");
        writer.WriteLine($"ColorSniperTargetColor = {CheatToggles.colorSniperTargetColor}");

        writer.WriteLine();
        writer.WriteLine("# Per-window pop-up scales (0.50 - 2.50), set via the Pop-up Window Scales submenu");
        foreach (var kv in WindowScales)
        {
            writer.WriteLine($"WindowScale.{kv.Key} = {kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }


        writer.WriteLine();
        writer.WriteLine("# Radar config");
        writer.WriteLine($"RadarX = {CheatToggles.radarX.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        writer.WriteLine($"RadarY = {CheatToggles.radarY.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        writer.WriteLine($"RadarSize = {CheatToggles.radarSize}");
        writer.WriteLine($"O2Code = {CheatToggles.o2Code}");
        writer.WriteLine($"RadarOpacity = {CheatToggles.radarOpacity}");
        writer.WriteLine($"VisionRangeOpacity = {CheatToggles.visionRangeOpacity}");

        writer.WriteLine();
        writer.WriteLine("# Replay config");
        writer.WriteLine($"ReplaySize = {CheatToggles.replaySize}");
        writer.WriteLine($"ReplayOpacity = {CheatToggles.replayOpacity}");

        writer.WriteLine();
        writer.WriteLine("# Vent interaction range multiplier (applies when the Vent Interaction Range toggle is on)");
        writer.WriteLine($"VentRangeMult = {CheatToggles.ventRangeMult.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

        writer.WriteLine();
        writer.WriteLine("# Auto Complete Tasks config (seconds)");
        writer.WriteLine($"AutoCompleteDelay = {CheatToggles.autoCompleteDelay.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        writer.WriteLine($"AutoCompleteInterval = {CheatToggles.autoCompleteInterval.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

        writer.WriteLine();
        writer.WriteLine("# Menu appearance (scale 0.50 - 2.00, opacity 0.10 - 1.00)");
        writer.WriteLine($"MenuScale = {MenuUI.uiScale.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        writer.WriteLine($"MenuOpacity = {MenuUI.uiOpacity.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

        writer.WriteLine();
        writer.WriteLine("# Menu accent color / theme (empty = default, #RRGGBB = solid, grad:#AAAAAA,#BBBBBB = gradient)");
        writer.WriteLine("# RGB Mode is saved separately as the rgbMode toggle above and overrides this color while on");
        writer.WriteLine($"MenuColor = {MalumMenu.menuHtmlColor.Value}");

        // Auto-save of the BepInEx .cfg is disabled (SaveOnConfigSet = false), so flush it to disk here:
        // saving the profile is an explicit user action, so persist the .cfg-backed settings at the same time.
        try { MalumMenu.Plugin?.Config?.Save(); } catch { }
    }

    // Loads cheat toggles and their keybinds from a profile file (defaults to the current profile).
    // Format per line: ToggleName = True/False = KeyCode.KEY
    public static void LoadTogglesFromProfile(string path = null)
    {
        path ??= ProfileManager.CurrentProfilePath;
        if (!File.Exists(path)) return;

        using var reader = new StreamReader(path);

        while (reader.ReadLine() is { } line)
        {
            // Skips empty lines
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Skips lines that are commented out
            line = line.Trim();
            if (line.StartsWith("#")) continue;

            // Extracts the three relevant config values for each remaining line
            var parts = line.Split('=', 3);
            if (parts.Length < 2) continue;

            // Gets the cheat's FieldInfo from its name
            var name = parts[0].Trim();

            // Special non-toggle setting: the FPS limit for the Unlock FPS feature
            if (name == "FpsLimit")
            {
                if (int.TryParse(parts[1].Trim(), out var fps))
                {
                    // No upper clamp: the FPS can be typed in or set to "Unlock FPS" (int.MaxValue).
                    FpsUnlocker.TargetFps = Mathf.Max(1, fps);
                    if (MalumMenu.fpsLimit != null) MalumMenu.fpsLimit.Value = FpsUnlocker.TargetFps;
                }
                continue;
            }

            if (name == "ColorSniperTargetColor")
            {
                if (byte.TryParse(parts[1].Trim(), out var col))
                {
                    CheatToggles.colorSniperTargetColor = col;
                    if (MalumMenu.colorSniperTargetColor != null) MalumMenu.colorSniperTargetColor.Value = col;
                }
                continue;
            }

            if (name.StartsWith("WindowScale.") && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wscale))
            {
                var wkey = name.Substring("WindowScale.".Length);
                if (WindowScales.ContainsKey(wkey)) WindowScales[wkey] = Mathf.Clamp(wscale, MinWindowScale, MaxWindowScale);
                continue;
            }

            if (name == "RadarX" && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rx)) { CheatToggles.radarX = rx; continue; }
            if (name == "RadarY" && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ry)) { CheatToggles.radarY = ry; continue; }
            if (name == "O2Code" && int.TryParse(parts[1].Trim(), out var o2)) { CheatToggles.o2Code = Mathf.Clamp(o2, 0, 99999); continue; }
            if (name == "RadarSize" && int.TryParse(parts[1].Trim(), out var rsize)) { CheatToggles.radarSize = rsize; continue; }
            if (name == "RadarOpacity" && int.TryParse(parts[1].Trim(), out var ropac)) { CheatToggles.radarOpacity = ropac; continue; }
            if (name == "VisionRangeOpacity" && int.TryParse(parts[1].Trim(), out var vropac)) { CheatToggles.visionRangeOpacity = vropac; continue; }

            if (name == "ReplaySize" && int.TryParse(parts[1].Trim(), out var rpsize)) { CheatToggles.replaySize = rpsize; continue; }
            if (name == "ReplayOpacity" && int.TryParse(parts[1].Trim(), out var rpopac)) { CheatToggles.replayOpacity = rpopac; continue; }

            if (name == "VentRangeMult" && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vrange)) { CheatToggles.ventRangeMult = Mathf.Clamp(vrange, 1f, 8f); continue; }

            if (name == "AutoCompleteDelay" && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var acDelay)) { CheatToggles.autoCompleteDelay = Mathf.Clamp(acDelay, 0f, 60f); continue; }
            if (name == "AutoCompleteInterval" && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var acInterval)) { CheatToggles.autoCompleteInterval = Mathf.Clamp(acInterval, 0f, 20f); continue; }

            // Menu appearance settings (scale / opacity)
            if (name == "MenuScale")
            {
                if (float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var scale))
                {
                    MenuUI.uiScale = Mathf.Clamp(scale, 0.5f, 2.0f);
                    if (MalumMenu.menuScale != null) MalumMenu.menuScale.Value = MenuUI.uiScale;
                }
                continue;
            }

            if (name == "MenuOpacity")
            {
                if (float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var opacity))
                {
                    MenuUI.uiOpacity = Mathf.Clamp(opacity, 0.1f, 1f);
                    if (MalumMenu.menuOpacity != null) MalumMenu.menuOpacity.Value = MenuUI.uiOpacity;
                }
                continue;
            }

            // Menu accent color / theme. Value has no '=' (hex or "grad:#a,#b"), so parts[1] holds it all.
            // An empty value restores the default (unset) color, mirroring the Default theme button.
            if (name == "MenuColor")
            {
                MalumMenu.menuHtmlColor.Value = parts.Length >= 2 ? parts[1].Trim() : "";
                continue;
            }

            if (!ToggleFields.TryGetValue(name, out var field)) continue;

            // Loads whether the cheat is enabled or disabled by default
            if (bool.TryParse(parts[1].Trim(), out var boolVal))
            {
                field.SetValue(null, boolVal);
            }

            // Loads the keybind (and any Ctrl+/Alt+/Shift+ modifiers) associated with each cheat
            KeyCode key = KeyCode.None;
            KeyModifier mods = KeyModifier.None;
            if (parts.Length >= 3)
            {
                var keyPart = parts[2].Trim();

                // Strip optional modifier prefixes that precede the KeyCode token
                bool more = true;
                while (more)
                {
                    if (keyPart.StartsWith("Ctrl+", System.StringComparison.OrdinalIgnoreCase)) { mods |= KeyModifier.Ctrl; keyPart = keyPart.Substring(5).TrimStart(); }
                    else if (keyPart.StartsWith("Alt+", System.StringComparison.OrdinalIgnoreCase)) { mods |= KeyModifier.Alt; keyPart = keyPart.Substring(4).TrimStart(); }
                    else if (keyPart.StartsWith("Shift+", System.StringComparison.OrdinalIgnoreCase)) { mods |= KeyModifier.Shift; keyPart = keyPart.Substring(6).TrimStart(); }
                    else more = false;
                }

                if (keyPart.StartsWith("KeyCode."))
                {
                    keyPart = keyPart["KeyCode.".Length..];
                }

                if (!string.IsNullOrEmpty(keyPart) && System.Enum.TryParse<KeyCode>(keyPart, true, out var parsed))
                {
                    key = parsed;
                }
            }

            Keybinds[name] = key;
            KeybindMods[name] = key == KeyCode.None ? KeyModifier.None : mods;
        }
    }
}
