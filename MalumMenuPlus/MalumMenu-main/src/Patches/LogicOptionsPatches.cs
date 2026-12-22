using AmongUs.GameOptions;
using HarmonyLib;

namespace MalumMenu;

[HarmonyPatch(typeof(LogicOptions), nameof(LogicOptions.GetAnonymousVotes))]
public static class LogicOptions_GetAnonymousVotes
{
    // Postfix patch of LogicOptions.GetAnonymousVotes to disable anonymous votes for revealVotes cheat
    public static void Postfix(ref bool __result)
    {
        if (CheatToggles.revealVotes)
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(LogicOptionsNormal), nameof(LogicOptionsNormal.GetAnonymousVotes))]
public static class LogicOptionsNormal_GetAnonymousVotes
{
    // Postfix patch of LogicOptionsNormal.GetAnonymousVotes to disable anonymous votes for revealVotes cheat
    public static void Postfix(ref bool __result)
    {
        if (CheatToggles.revealVotes)
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(LogicOptions), nameof(LogicOptions.GetRoleFloat))]
public static class LogicOptions_GetRoleFloat_MaxSuspects
{
    // Max Suspect Limit: the Detective's notes read this setting on our own screen when adding suspects. 4 is the
    // highest the lobby setting goes and what the notes page has room for.
    public static void Postfix(FloatOptionNames __0, ref float __result)
    {
        if (CheatToggles.maxSuspects && __0 == FloatOptionNames.DetectiveSuspectLimit) __result = 4f;
    }
}
