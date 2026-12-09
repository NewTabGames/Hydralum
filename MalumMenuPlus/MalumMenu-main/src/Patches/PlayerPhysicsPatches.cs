using System;
using HarmonyLib;
using UnityEngine;

namespace MalumMenu;

[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.LateUpdate))]
public static class PlayerPhysics_LateUpdate
{
    // This postfix runs once PER PLAYER per frame, but most of what it drives is global (vent ESP, the dead
    // body scan, PPM cheats, invert controls). Running that global work N times a frame meant e.g. ~15
    // FindGameObjectsWithTag + ~200 transform.Find calls every frame in a full lobby - steady garbage that
    // showed up as a GC hitch every second or two (worse at high FPS). Global work now runs once per frame.
    private static int _lastGlobalFrame = -1;

    public static void Postfix(PlayerPhysics __instance)
    {
        try
        {
            MalumESP.PlayerNametags(__instance);
            MalumESP.SeeGhostsCheat(__instance);
            MalumESP.SeeVanishedPhantomsCheat(__instance);
            TracersHandler.DrawPlayerTracer(__instance);

            if (__instance != null && __instance.AmOwner)
            {
                MalumCheats.NoClipCheat();
                MalumCheats.ProtectCheat();
                MalumCheats.KillAllCheat();
                MalumCheats.KillAllCrewCheat();
                MalumCheats.KillAllImpsCheat();
                MalumCheats.ForceStartGameCheat();
                MalumCheats.TeleportCursorCheat();
                MalumCheats.CompleteMyTasksCheat();
                MalumCheats.PlayAnimationCheat();
                MalumCheats.PlayScannerCheat();
                MalumCheats.HandAnimationCheat();
            }

            if (Time.frameCount == _lastGlobalFrame) return;
            _lastGlobalFrame = Time.frameCount;

            MalumESP.VentESPCheat();

            MalumPPMCheats.EjectPlayerPPM();
            MalumPPMCheats.SpectatePPM();
            MalumPPMCheats.KillPlayerPPM();
            MalumPPMCheats.TelekillPlayerPPM();
            MalumPPMCheats.TeleportPlayerPPM();

            // Before a new match, clear the role Set Fake Role cached last game so it can't carry over.
            if (Utils.isLobby || Utils.isFreePlay)
            {
                MalumPPMCheats.ClearFakeRoleCache();
            }

            MalumPPMCheats.SetFakeRolePPM();
            MalumPPMCheats.SetFakeAlivePPM();
            // MalumPPMCheats.ForceRolePPM();

            GameObject[] bodyObjects = GameObject.FindGameObjectsWithTag("DeadBody");
            foreach(GameObject bodyObject in bodyObjects) // Finds and loops through all dead bodies
            {
                DeadBody deadBody = bodyObject.GetComponent<DeadBody>();
                if (!deadBody) continue;

                TracersHandler.DrawBodyTracer(deadBody);

                if (CheatToggles.autoReportBodies)
                {
                    if (deadBody.Reported) continue;

                    if (PlayerControl.LocalPlayer != null && GameData.Instance != null)
                    {
                        var targetPlayer = GameData.Instance.GetPlayerById(deadBody.ParentId);
                        if (targetPlayer != null)
                        {
                            deadBody.Reported = true;
                            PlayerControl.LocalPlayer.CmdReportDeadBody(targetPlayer);
                        }
                    }
                }
            }

            try
            {
                if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.MyPhysics != null)
                {
                    if (CheatToggles.invertControls)
                    {
                        PlayerControl.LocalPlayer.MyPhysics.Speed = -Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.Speed);
                        PlayerControl.LocalPlayer.MyPhysics.GhostSpeed = -Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.GhostSpeed);
                    }
                    else
                    {
                        PlayerControl.LocalPlayer.MyPhysics.Speed = Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.Speed);
                        PlayerControl.LocalPlayer.MyPhysics.GhostSpeed = Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.GhostSpeed);
                    }
                }
            } catch { }
        }
        catch { }
    }
}

[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleAnimation))]
public static class PlayerPhysics_HandleAnimation
{
    // Prefix patch of PlayerPhysics.HandleAnimation to disable walking animation
    public static bool Prefix(PlayerPhysics __instance)
    {
        if (CheatToggles.moonWalk && __instance != null && __instance.AmOwner)
        {
            __instance.ResetAnimState();

            return false;
        }

        return true;
    }
}
