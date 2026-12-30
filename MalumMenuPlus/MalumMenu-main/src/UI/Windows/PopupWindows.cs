using UnityEngine;

namespace MalumMenu;

// Switches each pop-up window's component off while it's closed. Unity calls OnGUI several times a frame on every
// enabled component, even one that returns straight away. Each window keeps its own check in OnGUI, so closing
// still hides it at once; this only stops the calls from the next frame.
public static class PopupWindows
{
    private sealed class State { public bool Enabled = true; }

    private static readonly State _console = new(), _debug = new(), _doors = new(), _tasks = new(), _protect = new(),
        _host = new(), _wardrobe = new(), _chatLog = new(), _scales = new(), _keybinds = new(), _buttons = new(), _mainMenu = new();

    // Called every frame from MenuUI.Update
    public static void Sync()
    {
        bool allowed = !MalumMenu.isPanicked && (MenuUI.isGUIActive || (MalumMenu.menuKeepSubwindowsOpen?.Value ?? false));

        Set(MalumMenu.consoleUI, _console, allowed && CheatToggles.showConsole, ConsoleUI.windowRect);
        Set(MalumMenu.debugUI, _debug, allowed && CheatToggles.showDebugConsole, DebugUI.windowRect);
        Set(MalumMenu.doorsUI, _doors, allowed && CheatToggles.showDoorsMenu, DoorsUI.windowRect);
        Set(MalumMenu.tasksUI, _tasks, allowed && CheatToggles.showTasksMenu, TasksUI.windowRect);
        Set(MalumMenu.protectUI, _protect, allowed && CheatToggles.showProtectMenu, ProtectUI.windowRect);
        Set(MalumMenu.chatLogUI, _chatLog, allowed && CheatToggles.showChatLog, ChatLogUI.windowRect);
        Set(MalumMenu.windowScalesUI, _scales, allowed && CheatToggles.showWindowScales, WindowScalesUI.windowRect);

        // These capture key presses: a window that closes mid-capture must let go of the keyboard
        bool host = allowed && CheatToggles.showHostSettings;
        Set(MalumMenu.hostSettingsUI, _host, host, HostSettingsUI.windowRect);
        if (!host) HostSettingsUI.StopTyping();

        bool buttons = allowed && CheatToggles.showGameButtons;
        Set(MalumMenu.gameButtonsUI, _buttons, buttons, GameButtonsUI.windowRect);
        if (!buttons) GameButtonsUI.StopTyping();

        bool mainMenu = allowed && CheatToggles.showMainMenuLook;
        Set(MalumMenu.mainMenuUI, _mainMenu, mainMenu, MainMenuUI.windowRect);
        if (!mainMenu) MainMenuUI.StopTyping();

        bool keybinds = allowed && CheatToggles.showKeybindSettings;
        Set(MalumMenu.keybindsUI, _keybinds, keybinds, KeybindsUI.windowRect);
        if (!keybinds) KeybindsUI.StopListening();

        // The wardrobe overlay shows with the game's customization menu, not with ours
        bool wardrobe = !MalumMenu.isPanicked && CheatToggles.showWardrobeOverlay && PlayerCustomizationMenu.Instance != null;
        Set(MalumMenu.inventoryOutfitsUI, _wardrobe, wardrobe, InventoryOutfitsUI.windowRect);

        // Work that carries on while the window is closed
        if (MalumMenu.doorsUI != null) MalumMenu.doorsUI.Tick();
        if (MalumMenu.inventoryOutfitsUI != null) MalumMenu.inventoryOutfitsUI.Tick();
    }

    private static void Set(MonoBehaviour window, State state, bool open, Rect windowRect)
    {
        if (state.Enabled == open) return;
        // Start places the window and only runs while the component is on, so leave it on until that has happened
        if (!open && windowRect.width <= 0f) return;
        if (window == null) return;
        window.enabled = open;
        state.Enabled = open;
    }
}
