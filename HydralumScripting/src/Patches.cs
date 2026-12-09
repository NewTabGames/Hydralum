using HarmonyLib;
using UnityEngine;

namespace HydralumScripting;

// While you type in the code editor, the game's keyboard controls (movement and the HUD keys like kill/use/report,
// all handled in KeyboardJoystick.Update) are paused, so typing "w" doesn't walk you up.
[HarmonyPatch(typeof(KeyboardJoystick), nameof(KeyboardJoystick.Update))]
internal static class KeyboardJoystickPatch
{
    public static bool Prefix(KeyboardJoystick __instance)
    {
        if (!ScriptingConsoleUI.IsTyping) return true;
        __instance.del = Vector2.zero; // stop any movement already in progress
        return false;
    }
}
