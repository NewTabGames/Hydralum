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
    private static float _bodiesOffSince = -1f;
    private static bool _invertWasOn;

    // Bodies are searched for 10 times a second; their lines still move every frame
    private const float BodySearchInterval = 0.1f;
    private static float _nextBodySearch;
    private static readonly System.Collections.Generic.List<DeadBody> _bodies = new();

    public static void Postfix(PlayerPhysics __instance)
    {
        try
        {
            MalumESP.PlayerNametags(__instance);   // rebuilt 10 times a second per player
            MalumESP.SeeGhostsCheat(__instance);   // every frame: the game re-hides ghosts every frame
            MalumESP.SeeVanishedPhantomsCheat(__instance);
            TracersHandler.DrawPlayerTracer(__instance);

            if (__instance != null && __instance.AmOwner)
            {
                MalumCheats.NoClipCheat();
                MalumCheats.ProtectCheat();
                MalumCheats.TeleportCursorCheat();
                MalumCheats.CompleteMyTasksCheat();
                MalumCheats.PlayAnimationCheat();
                MalumCheats.PlayScannerCheat();
                MalumCheats.HandAnimationCheat();
            }

            if (Time.frameCount == _lastGlobalFrame) return;
            _lastGlobalFrame = Time.frameCount;

            MalumESP.VentESPCheat();

            MalumPPMCheats.SpectatePPM();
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

            // Searching for bodies every frame makes memory; skip it once body tracers and auto-report have been
            // off for a second (long enough to clear any body line that was showing)
            if (CheatToggles.tracersBodies || CheatToggles.autoReportBodies) _bodiesOffSince = -1f;
            else if (_bodiesOffSince < 0f) _bodiesOffSince = Time.unscaledTime;
            bool scanBodies = _bodiesOffSince < 0f || Time.unscaledTime - _bodiesOffSince < 1f;

            if (!scanBodies)
            {
                if (_bodies.Count > 0) _bodies.Clear();
            }
            else if (Time.unscaledTime >= _nextBodySearch)
            {
                _nextBodySearch = Time.unscaledTime + BodySearchInterval;
                _bodies.Clear();
                foreach (GameObject bodyObject in GameObject.FindGameObjectsWithTag("DeadBody"))
                {
                    DeadBody found = bodyObject.GetComponent<DeadBody>();
                    if (found) _bodies.Add(found);
                }
            }

            foreach (DeadBody deadBody in _bodies)
            {
                if (!deadBody) continue;   // removed since the last search

                TracersHandler.DrawBodyTracer(deadBody);

                if (CheatToggles.autoReportBodies)
                {
                    if (deadBody.Reported || !deadBody.gameObject.activeInHierarchy) continue;

                    // Dead players can't report bodies
                    if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null && !PlayerControl.LocalPlayer.Data.IsDead && GameData.Instance != null)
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
                // Only touch the speeds while Invert Controls is on, plus once after it turns off
                bool invert = CheatToggles.invertControls;
                if ((invert || _invertWasOn) && PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.MyPhysics != null)
                {
                    _invertWasOn = invert;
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
