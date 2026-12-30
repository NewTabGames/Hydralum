using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine.SceneManagement;
using System;
using UnityEngine;
using UnityEngine.Analytics;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace MalumMenu;

[BepInAutoPlugin]
[BepInProcess("Among Us.exe")]
public partial class MalumMenu : BasePlugin
{
    public Harmony Harmony { get; } = new(Id);
    public static MalumMenu Plugin;
    public new static ManualLogSource Log;
    public static readonly string ProfilePath = Path.Combine(Paths.ConfigPath, "MalumProfile.txt");

    public static MenuUI menuUI;
    public static ConsoleUI consoleUI;
    public static DebugUI debugUI;
    public static DoorsUI doorsUI;
    public static TasksUI tasksUI;
    public static ProtectUI protectUI;
    public static HostSettingsUI hostSettingsUI;
    public static GameButtonsUI gameButtonsUI;
    public static MainMenuUI mainMenuUI;
    public static InventoryOutfitsUI inventoryOutfitsUI;
    public static KeybindListener keybindListener;
    public static ReplayUI replayUI;
    public static ChatLogUI chatLogUI;
    public static WindowScalesUI windowScalesUI;
    public static KeybindsUI keybindsUI;

    public static string malumVersion = "3.4.0";
    public static List<string> supportedAU = new List<string> { "2026.12.1", "2026.9.29", "2026.9.29s", "2026.8.18", "2026.8.18s", "2026.6.5", "2026.3.31" };
    public static bool isPanicked = false;

    public static ConfigEntry<string> menuKeybind;
    public static ConfigEntry<string> menuHtmlColor;
    public static ConfigEntry<float> menuScale;
    public static ConfigEntry<float> menuOpacity;
    public static ConfigEntry<bool> menuOpenOnMouse;
    public static ConfigEntry<bool> dualMenu;
    public static ConfigEntry<bool> menuKeepSubwindowsOpen;
    public static ConfigEntry<float> scriptingScale;
    public static ConfigEntry<float> scriptingOpacity;
    public static ConfigEntry<string> scriptingKeybind;
    public static ConfigEntry<bool> showVersionWarning;
    public static ConfigEntry<bool> autoCloseMenuOnMainMenu;
    public static ConfigEntry<string> spoofLevel;
    public static ConfigEntry<string> spoofPlatform;
    public static ConfigEntry<bool> spoofDeviceId;
    public static ConfigEntry<bool> noTelemetry;
    public static ConfigEntry<string> guestFriendCode;
    public static ConfigEntry<bool> guestMode;
    public static ConfigEntry<bool> autoLoadProfile;
    public static ConfigEntry<bool> clearLobbyLogOnStartup;
    public static ConfigEntry<bool> clearPlayerLogOnStartup;
    public static ConfigEntry<string> currentProfile;
    public static ConfigEntry<string> configEditor;
    public static ConfigEntry<int> fpsLimit;
    public static ConfigEntry<byte> colorSniperTargetColor;
    public static ConfigEntry<bool> colorSniperEnabled;
    public static ConfigEntry<bool> showWardrobeOverlay;
    public static ConfigEntry<bool> useSnapToRpc;

    public override void Load()
    {
        Log = base.Log;
        Plugin = this;
        ConfigFolders.MoveOldFiles();

        // Force Stuff tab to be always disabled on launch
        CheatToggles.showStuffTab = false;

        // Manual-save only: changing a setting updates it in memory but must NOT write the .cfg to disk
        // on its own. BepInEx otherwise re-saves the whole file on every .Value change (SaveOnConfigSet),
        // which is the auto-save we don't want. The .cfg is flushed explicitly instead, whenever the user
        // saves their profile (Config tab -> Update / New / Save to Profile; see SaveTogglesToProfile).
        Config.SaveOnConfigSet = false;

        // Loads config settings
        menuKeybind = Config.Bind("MalumMenu.GUI",
                                "Keybind",
                                "Delete",
                                "The keyboard key used to toggle the GUI on and off. List of supported keycodes: https://docs.unity3d.com/Packages/com.unity.tiny@0.16/api/Unity.Tiny.Input.KeyCode.html");

        menuHtmlColor = Config.Bind("MalumMenu.GUI",
                                "Color",
                                "",
                                "A custom color for your MalumMenu GUI. Supports html color codes");

        menuScale = Config.Bind("MalumMenu.GUI",
                                "Scale",
                                1.0f,
                                "Menu scale multiplier (0.5 to 2.0)");

        menuOpacity = Config.Bind("MalumMenu.GUI",
                                "Opacity",
                                1.0f,
                                "Menu opacity (0.1 to 1.0)");

        menuOpenOnMouse = Config.Bind("MalumMenu.GUI",
                                "OpenOnMouse",
                                false,
                                "When enabled, the MalumMenu GUI will always be opened at the current mouse position");

        dualMenu = Config.Bind("MalumMenu.GUI",
                                "DualMenu",
                                false,
                                "When enabled, MalumMenu and HydraMenu can be open at the same time: the Malum key (default Delete) toggles only Malum and the Hydra key (default Insert, set in HydraMenu > Config) toggles only Hydra");
        MenuUI.PublishDualMenu();
        // Keep Hydra in sync when the value changes any other way (e.g. Config > Reload Config).
        dualMenu.SettingChanged += (_, _) => MenuUI.PublishDualMenu();
        MenuUI.PublishMenuKey();
        menuKeybind.SettingChanged += (_, _) => MenuUI.PublishMenuKey();

        menuKeepSubwindowsOpen = Config.Bind("MalumMenu.GUI",
                                "KeepSubwindowsOpen",
                                false,
                                "When enabled, closing the MalumMenu GUI will not automatically close its subwindows");

        GameButtonText.Bind(Config);
        MainMenuLook.Bind(Config);

        // HydralumScripting add-on console (Scripting tab > Settings). Harmless without the add-on.
        scriptingScale = Config.Bind("MalumMenu.Scripting", "Scale", 1.0f, "Scripting Console scale (0.5 to 2.0)");
        scriptingOpacity = Config.Bind("MalumMenu.Scripting", "Opacity", 1.0f, "Scripting Console opacity (0.2 to 1.0)");
        scriptingKeybind = Config.Bind("MalumMenu.Scripting", "Keybind", "None",
                                "Key that opens/closes the Scripting Console (it never runs code). None = no key");

        showVersionWarning = Config.Bind("MalumMenu.GUI",
                                "ShowVersionWarning",
                                true,
                                "When enabled, a warning popup will appear at main menu if your Among Us version is not in the supported list");

        autoCloseMenuOnMainMenu = Config.Bind("MalumMenu.GUI",
                                "AutoCloseMenuOnMainMenu",
                                false,
                                "When enabled, the MalumMenu and Hydra menus automatically close when you leave a game back to the main menu (off = they stay open)");

        autoLoadProfile = Config.Bind("MalumMenu.Profile",
                                "AutoLoadProfile",
                                false,
                                "When enabled, your saved keybind and toggle profile will be automatically loaded at game startup");

        clearLobbyLogOnStartup = Config.Bind("MalumMenu.Logging",
                                "ClearLobbyLogOnStartup",
                                false,
                                "When enabled, Logging > Lobbies is cleared every time the game starts");

        clearPlayerLogOnStartup = Config.Bind("MalumMenu.Logging",
                                "ClearPlayerLogOnStartup",
                                false,
                                "When enabled, Logging > Players is cleared every time the game starts");

        currentProfile = Config.Bind("MalumMenu.Profile",
                                "CurrentProfile",
                                "",
                                "The profile in use last time (set automatically). It's the one selected, and auto-loaded, at startup");

        configEditor = Config.Bind("MalumMenu.Config",
                                "ConfigEditor",
                                "notepad.exe",
                                "The program used to open the config file when using the Open Config toggle. Can be any executable, but using a text editor is recommended");

        fpsLimit = Config.Bind("MalumMenu.Account",
                                "FpsLimit",
                                60,
                                "Target FPS for Unlock FPS toggle (30 to 240)");

        useSnapToRpc = Config.Bind("MalumMenu.Movement",
                                "UseSnapToRpc",
                                true,
                                "Use SnapTo RPC for teleports");

        MenuUI.uiScale = menuScale.Value;
        MenuUI.uiOpacity = menuOpacity.Value;
        FpsUnlocker.TargetFps = fpsLimit.Value;
        CheatToggles.useSnapToRpc = useSnapToRpc.Value;

        // GuestMode config settings are commented out as the cheats are broken in latest updates

        // guestMode = Config.Bind("MalumMenu.GuestMode",
        //                         "GuestMode",
        //                         false,
        //                         "When enabled, a new guest account will generate every time you start the game, allowing you to bypass account bans and PUID detection");

        // guestFriendCode = Config.Bind("MalumMenu.GuestMode",
        //                         "FriendName",
        //                         "",
        //                         "The username that will be used when setting a friend code for your guest account. IMPORTANT: Can only be used with GuestMode, needs to be ≤ 10 characters, and cannot include special characters/discriminator (#1234)");

        spoofLevel = Config.Bind("MalumMenu.Spoofing",
                                "Level",
                                "",
                                "A custom player level to display to others in online games to hide your actual platform. IMPORTANT: Custom levels can only be within 1 and 100001. Decimal numbers will not work");

        spoofPlatform = Config.Bind("MalumMenu.Spoofing",
                                "Platform",
                                "",
                                "A custom gaming platform to display to others in online lobbies to hide your actual platform. List of supported platforms: https://skeld.js.org/enums/_skeldjs_constant.Platform.html");

        spoofDeviceId = Config.Bind("MalumMenu.Privacy",
                                "HideDeviceId",
                                true,
                                "When enabled, it will hide your unique deviceId from Among Us, which could potentially help bypass hardware bans in the future");

        noTelemetry = Config.Bind("MalumMenu.Privacy",
                                "NoTelemetry",
                                true,
                                "When enabled, it will stop Among Us from collecting analytics of your games and sending them to Innersloth using Unity Analytics");

        colorSniperTargetColor = Config.Bind("MalumMenu.Outfits",
                                "ColorSniperTargetColor",
                                (byte)0,
                                "The saved target color ID (0-17) for Color Sniper");

        colorSniperEnabled = Config.Bind("MalumMenu.Outfits",
                                "ColorSniperEnabled",
                                false,
                                "When enabled, Color Sniper will automatically snipe your target color in lobbies");

        showWardrobeOverlay = Config.Bind("MalumMenu.Outfits",
                                "ShowWardrobeOverlay",
                                true,
                                "When enabled, the outfit presets menu overlay will automatically appear when opening your Wardrobe/Inventory");

        CheatToggles.colorSniperTargetColor = colorSniperTargetColor.Value;
        CheatToggles.colorSniper = colorSniperEnabled.Value;
        CheatToggles.showWardrobeOverlay = showWardrobeOverlay.Value;

        // Enabled by default
        CheatToggles.unlockFeatures = true;
        CheatToggles.freeCosmetics = true;
        CheatToggles.avoidPenalties = true;

        Harmony.PatchAll();

        // UI
        menuUI = AddComponent<MenuUI>();
        consoleUI = AddComponent<ConsoleUI>();
        debugUI = AddComponent<DebugUI>();
        doorsUI = AddComponent<DoorsUI>();
        tasksUI = AddComponent<TasksUI>();
        protectUI = AddComponent<ProtectUI>();
        hostSettingsUI = AddComponent<HostSettingsUI>();
        gameButtonsUI = AddComponent<GameButtonsUI>();
        mainMenuUI = AddComponent<MainMenuUI>();
        inventoryOutfitsUI = AddComponent<InventoryOutfitsUI>();
        replayUI = AddComponent<ReplayUI>();
        chatLogUI = AddComponent<ChatLogUI>();
        windowScalesUI = AddComponent<WindowScalesUI>();
        keybindsUI = AddComponent<KeybindsUI>();
        StreamerMode.Instance = AddComponent<StreamerMode>();
        StreamerMode.Instance.enabled = false;   // only while it's on

        // Create the TextLogs folder (config/Malum/TextLogs) that the Chat Log feature exports to
        ChatLogRecorder.EnsureFolder();

        // Components
        keybindListener = AddComponent<KeybindListener>();

        // Disables Telemetry (haven't fully tested if it works, but according to Unity docs it should)
        if (noTelemetry.Value)
        {
            Analytics.enabled = false;
            Analytics.deviceStatsEnabled = false;
            PerformanceReporting.enabled = false;
        }

        // Initialize the multi-profile manager (creates config/Malum/Profiles, migrates the legacy
        // MalumProfile.txt in as "Default", and selects the current profile)
        ProfileManager.Initialize();

        // Auto load the current profile on start if needed
        if (autoLoadProfile.Value)
        {
            ProfileManager.LoadCurrent();
        }

        // Logging > Clear Logs On Startup (before either log is first read)
        if (clearLobbyLogOnStartup.Value) LobbyHistory.ClearOnStartup();
        if (clearPlayerLogOnStartup.Value) PlayerHistory.ClearOnStartup();

        SceneManager.add_sceneLoaded((Action<Scene, LoadSceneMode>) ((scene, _) =>
        {
            if (scene.name == "MainMenu")
            {
                // We've now left a lobby/game back to the menu. Only auto-close the Match Replay overlay and
                // both mod menus when the user has opted in (AutoCloseMenuOnMainMenu, default off - so by
                // default the menus stay open when leaving). Gated by sawGameSinceMenu so it never runs at
                // startup (the flag starts false), and the flag is always reset here regardless of the toggle.
                if (MenuUI.sawGameSinceMenu)
                {
                    if (autoCloseMenuOnMainMenu.Value)
                    {
                        CheatToggles.replay = false;
                        MenuUI.isGUIActive = false;
                        MenuUI.CloseHydraMenu();
                    }
                    MenuUI.sawGameSinceMenu = false;
                }

                // Warns about unsupported AU versions if enabled
                if (!isPanicked && showVersionWarning != null && showVersionWarning.Value && !supportedAU.Contains(Application.version))
                {
                    Utils.ShowPopup("\nThis version of MalumMenu and this version of Among Us are incompatible\n\nInstall the right version to avoid problems");
                }
            }
        }));

        PresenceTracker.Start();
    }

    public override bool Unload()
    {
        PresenceTracker.Stop();
        return base.Unload();
    }

    public void OnApplicationQuit()
    {
        // Auto-export the chat log if recording was left on, so the session isn't lost on exit
        if (CheatToggles.recordChat)
        {
            CheatToggles.recordChat = false; // avoid re-entrancy if anything else fires during shutdown
            ChatLogRecorder.ExportToFile();
        }

        PresenceTracker.Stop();
    }
}
