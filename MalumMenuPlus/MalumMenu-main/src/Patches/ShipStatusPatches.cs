using HarmonyLib;

namespace MalumMenu;

[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.FixedUpdate))]
public static class ShipStatus_FixedUpdate
{
    public static void Postfix(ShipStatus __instance)
    {
        if (__instance == null) return;
        try
        {
            MalumSabotageCheats.Process(__instance);
            MalumCheats.OpenSabotageMapCheat();

            MalumCheats.TickMeetingWatchdog();
            MalumCheats.CloseMeetingCheat();
            MalumCheats.OpenMeetingCheat();
            MalumCheats.SkipMeetingCheat();
            MalumCheats.CallMeetingCheat();
            MalumCheats.KickVentsCheat();
            MalumCheats.DisableVentsCheat();

            MalumPPMCheats.ReportBodyPPM();

            if (__instance is FungleShipStatus fungle)
            {
                MalumSabotageCheats.ProcessFungle(fungle);
            }
        }
        catch { }
    }
}

// Fix: Oxygen sabotage flashing red with no "Oxygen depleted" entry in the task list.
//
// Vanilla LifeSuppSystemType.Deteriorate only adds the O2 task when HudManager.OxyFlash is null - it uses the
// red-flash coroutine as its "this player already has the task" check (Reactor checks for the task itself, so
// it doesn't have this bug). The flash is started by NoOxyTask.Initialize and stopped only by Deteriorate
// (when O2 goes inactive) or MeetingHud.Start. So if the NoOxyTask leaves the list while O2 is still active -
// NoOxyTask.FixedUpdate seeing a momentary "fixed" state during fast fix/re-sabotage spam, the task list being
// cleared or re-set (ghost role, Set/Clear Tasks), etc. - the flash keeps running, the check keeps failing,
// and the task never comes back for the rest of the sabotage.
// Self-heal: if O2 is active, the flash is running and we have no RestoreOxy task, stop the orphaned flash so
// the vanilla code right after this prefix re-adds the task (which restarts the flash) the normal way.
[HarmonyPatch(typeof(LifeSuppSystemType), nameof(LifeSuppSystemType.Deteriorate))]
public static class LifeSuppSystemType_Deteriorate_RestoreTask
{
    public static void Prefix(LifeSuppSystemType __instance)
    {
        try
        {
            if (__instance == null || !__instance.IsActive) return;

            var hud = HudManager.Instance;
            var lp = PlayerControl.LocalPlayer;
            if (hud == null || hud.OxyFlash == null || lp == null || lp.myTasks == null) return;

            foreach (var t in lp.myTasks)
                if (t != null && t.TaskType == TaskTypes.RestoreOxy) return;

            hud.StopOxyFlash();
        }
        catch { }
    }
}
