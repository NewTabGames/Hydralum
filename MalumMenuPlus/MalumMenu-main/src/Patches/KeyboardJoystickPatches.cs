using HarmonyLib;
using UnityEngine;

namespace MalumMenu;

// While you type in one of Malum's type-in fields, the game's keyboard controls (movement and the HUD keys like
// kill/use/report, all handled in KeyboardJoystick.Update) pause, so typing "w" doesn't walk you up.
[HarmonyPatch(typeof(KeyboardJoystick), nameof(KeyboardJoystick.Update))]
public static class KeyboardJoystick_Update
{
    public static bool Prefix(KeyboardJoystick __instance)
    {
        if (!HostSettingsUI.IsTyping && !GameButtonsUI.IsTyping && !MainMenuUI.IsTyping) return true;
        __instance.del = Vector2.zero; // stop any movement already in progress
        return false;
    }
}
