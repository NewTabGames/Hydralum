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
