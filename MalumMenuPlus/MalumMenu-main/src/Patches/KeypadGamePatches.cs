using HarmonyLib;

namespace MalumMenu;

// Custom O2 Code: every player's own game makes up the code on the note and checks what you type against it, so it can
// be swapped as the keypad opens. Both keypads read the same task, so they show the same code.
[HarmonyPatch(typeof(KeypadGame), nameof(KeypadGame.Begin))]
public static class KeypadGame_Begin_CustomCode
{
    public static void Prefix(PlayerTask __0)
    {
        if (!CheatToggles.customO2Code || __0 == null) return;

        var o2Task = __0.TryCast<NoOxyTask>();
        if (o2Task != null) o2Task.targetNumber = CheatToggles.o2Code;
    }
}
