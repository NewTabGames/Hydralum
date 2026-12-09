using System.Reflection;
using HarmonyLib;

namespace MalumMenu;

// When "Enable Judge Overrule (No Tasks)" is on, the Judge can overrule regardless of task completion by
// forcing JudgeRole.IsBlockedByTasks to return false.
//
// Patched via reflection: the strongly-typed JudgeRole isn't present in the game libs we build against
// (Malum already accesses Judge internals reflectively elsewhere), so we resolve the target at runtime and
// simply skip the patch if this game build doesn't have it.
[HarmonyPatch]
public static class JudgeTasksPatch
{
    private static MethodBase _target;
    private static bool _resolved;

    // JudgeRole lives in the game's own assembly (next to PlayerControl), so look there directly, once.
    // AccessTools.TypeByName scans every loaded assembly, and three of the game's interop assemblies can't be
    // fully read - that scan is what filled the startup log with HarmonyX "GetTypesFromAssembly" warnings.
    private static MethodBase ResolveTarget()
    {
        if (_resolved) return _target;
        _resolved = true;
        var judgeType = typeof(PlayerControl).Assembly.GetType("JudgeRole");
        if (judgeType == null) return null;
        _target = AccessTools.Method(judgeType, "IsBlockedByTasks")
            ?? AccessTools.PropertyGetter(judgeType, "IsBlockedByTasks");
        return _target;
    }

    public static bool Prepare() => ResolveTarget() != null;

    public static MethodBase TargetMethod() => ResolveTarget();

    public static void Postfix(ref bool __result)
    {
        if (CheatToggles.judgeNoTasks) __result = false;
    }
}
