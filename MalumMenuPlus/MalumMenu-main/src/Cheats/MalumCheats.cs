using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AmongUs.GameOptions;
using AmongUs.InnerNet.GameDataMessages;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace MalumMenu;
public static class MalumCheats
{
    private static bool _isScanAnimActive;
    private static bool _isCamsAnimActive;
    private static float _handAnimTimer = 0f;
    private static bool _wasHandAnimActive = false;
    private static float _lastAutoCompleteTime = 0f;

    // === Open Meeting support ===
    // True while the SERVER still has a meeting running. Set from MeetingHud.Start, cleared the moment the
    // meeting is fully resolved (ExileController.WrapUp) or the real hud is destroyed (MeetingHud.OnDestroy).
    public static bool isServerInMeeting = false;

    // The MeetingHud we hid via Close Meeting. It is non-null ONLY after a Close Meeting click, and is dropped
    // again the instant the meeting is reopened or ends. So "Open Meeting" can only ever restore a meeting the
    // user closed themselves, never open one out of nowhere.
    private static MeetingHud _meetingHudInstance;

    // Called when the meeting is fully over, from MeetingHud.OnDestroy / ExileController.WrapUp. Drops the
    // stashed hud so Open Meeting can't resurrect a meeting that's no longer live.
    public static void NotifyMeetingEnded()
    {
        isServerInMeeting = false;
        _meetingHudInstance = null;
        SetMeetingHiddenFlag(false);
    }

    // Publishes whether a meeting is currently HIDDEN by Close Meeting (hud alive but MeetingHud.Instance nulled)
    // to a shared AppDomain key, so the Hydra plugin's anticheat can tell a hidden-but-live meeting apart from
    // "no meeting at all" and not false-flag players who legitimately chat during it. Fails safe: if this ever
    // sticks true, the worst case is Hydra under-detects mid-game chat, never a false positive.
    private static void SetMeetingHiddenFlag(bool hidden)
    {
        try { System.AppDomain.CurrentDomain.SetData("HydralumMeetingHidden", hidden); } catch { }
    }

    // Runs every frame (from ShipStatus.FixedUpdate). If we stashed a hidden meeting hud via Close Meeting and
    // the server resolved that meeting WHILE it was hidden, the hud's own Update never ran to spawn the exile or
    // destroy itself - so ExileController.WrapUp / MeetingHud.OnDestroy never fired and the "meeting is live"
    // gate would never clear. The VotingComplete RPC DOES reach the inactive netobject though, setting
    // resultsStartedAt > 0, so we detect the resolved-while-hidden case here and tear the orphan down. This stops
    // Open Meeting from ever resurrecting a dead meeting (and from stranding the player in a frozen ghost hud).
    public static void TickMeetingWatchdog()
    {
        var stash = _meetingHudInstance;
        if (stash == null) return;

        // The meeting resolved while hidden -> tear the orphan down (can't reopen a dead meeting).
        if (stash.resultsStartedAt > 0f)
        {
            NotifyMeetingEnded();
            try { Object.Destroy(stash.gameObject); } catch { }
            return;
        }

        // Keep the discussion/voting timer advancing in real time while the hud is hidden. The hidden hud is an
        // inactive GameObject, so its own Update is frozen and the timer would otherwise STALL - re-opening would
        // then resume a stale meeting out of sync with the server, and the user couldn't vote normally. Advancing
        // it by real elapsed time keeps it in lockstep with the server, so re-opening drops you into the meeting
        // at the correct phase (discussion/voting) with the right time left, and voting works as normal.
        try { stash.discussionTimer += Time.fixedDeltaTime; } catch { }
    }

    public static void CloseMeetingCheat()
    {
        if (!CheatToggles.closeMeeting) return;

        if (Utils.isMeeting) // Closes MeetingHud window if it's open
        {

            // Hide (don't destroy) the MeetingHud and stash it so "Open Meeting" can restore it while the
            // server still has the meeting running. Nulling the static handle makes the rest of the client
            // (and Utils.isMeeting) treat the meeting as closed locally; the netobject stays alive so it keeps
            // receiving vote updates in the background and can be re-shown intact.
            _meetingHudInstance = MeetingHud.Instance;
            _meetingHudInstance.gameObject.SetActive(false);
            MeetingHud.Instance = null;
            SetMeetingHiddenFlag(true); // tell Hydra's anticheat a meeting is live but hidden (don't false-flag chat)

            // Gameplay must be reenabled
            DestroyableSingleton<HudManager>.Instance.StartCoroutine(DestroyableSingleton<HudManager>.Instance.CoFadeFullScreen(Color.black, Color.clear, 0.2f, false));
            PlayerControl.LocalPlayer.SetKillTimer(GameManager.Instance.LogicOptions.GetKillCooldown());
            ShipStatus.Instance.EmergencyCooldown = GameManager.Instance.LogicOptions.GetEmergencyCooldown();
            var closeCam = Camera.main;
            if (closeCam != null)
            {
                var closeFollower = closeCam.GetComponent<FollowerCamera>();
                if (closeFollower != null) closeFollower.Locked = false;
            }
            if (DestroyableSingleton<HudManager>.Instance != null)
            {
                var method = typeof(HudManager).GetMethod("SetMapAndInfoButtonsEnabled");
                if (method != null)
                {
                    try { method.Invoke(DestroyableSingleton<HudManager>.Instance, new object[] { true }); } catch { }
                }
                else if (DestroyableSingleton<HudManager>.Instance.MapButton != null && DestroyableSingleton<HudManager>.Instance.MapButton.gameObject != null)
                {
                    DestroyableSingleton<HudManager>.Instance.MapButton.gameObject.SetActive(true);
                }
                DestroyableSingleton<HudManager>.Instance.SetHudActive(true);
            }
            ControllerManager.Instance.CloseAndResetAll();

        }
        else if (ExileController.Instance) // Ends exile cutscene if it's playing
        {
            ExileController.Instance.ReEnableGameplay();
            ExileController.Instance.WrapUp();
        }

        CheatToggles.closeMeeting = false;
    }

    public static void OpenMeetingCheat()
    {
        if (!CheatToggles.openMeeting) return;

        // Re-open ONLY a meeting that we closed ourselves with Close Meeting, and ONLY while one is still
        // active on the server:
        //   _meetingHudInstance != null  -> the user used Close Meeting (nothing else ever stashes it)
        //   isServerInMeeting            -> the server still has that meeting running
        //   !Utils.isMeeting             -> we don't already have a meeting open locally
        // If there's no meeting in progress, nothing happens.
        // resultsStartedAt <= 0f means the stashed meeting is still in discussion/voting (not yet resolved). If it
        // has resolved while hidden, the watchdog will have already torn it down - this is a belt-and-suspenders
        // guard against the single-frame race so we never re-show a meeting that's already into results/exile.
        if (!Utils.isMeeting && isServerInMeeting && _meetingHudInstance != null && _meetingHudInstance.resultsStartedAt <= 0f)
        {
            MeetingHud.Instance = _meetingHudInstance;
            _meetingHudInstance.gameObject.SetActive(true);
            _meetingHudInstance = null; // reopened; it's the live meeting again (close again to re-stash)
            SetMeetingHiddenFlag(false); // meeting is visible again

            // Re-sync the real-time vote reveal: any votes cast while the meeting was hidden weren't blooped (the
            // hud was inactive), so bloop them now that it's visible and laid out, at the correct positions.
            try { MeetingHud_Update.ScanAndBloopVotes(MeetingHud.Instance); } catch { }

            // Re-lock the camera and hide the gameplay HUD, mirroring a real meeting. We deliberately do NOT
            // touch the Map / Match Info buttons: this fork force-keeps them enabled during meetings
            // (HudManager_SetMapAndInfoButtonsEnabled), so leave them to that patch.
            var cam = Camera.main;
            if (cam != null)
            {
                var follower = cam.GetComponent<FollowerCamera>();
                if (follower != null) follower.Locked = true;
            }
            if (DestroyableSingleton<HudManager>.Instance != null)
            {
                DestroyableSingleton<HudManager>.Instance.SetHudActive(false);
            }
        }

        CheatToggles.openMeeting = false;
    }

    public static void SkipMeetingCheat()
    {
        if (!CheatToggles.skipMeeting) return;

        // Host-only: ending the meeting for everyone is a host action. A non-host sending this would just be
        // an invalid host-only RPC (rejected, and a kick risk under anticheat), so we don't send it.
        if (Utils.isHost && Utils.isMeeting && MeetingHud.Instance != null)
        {
            // End the meeting for EVERYONE with no ejection by firing the vanilla CloseMeeting RPC
            // (MeetingHud.RpcClose), which runs each client's own MeetingHud.Close() and returns them to
            // gameplay. We intentionally do NOT force RpcVotingComplete: resolving the vote spawned the
            // exile / "no one ejected" cutscene, which was leaving clients stuck on a black screen.
            try { MeetingHud.Instance.RpcClose(); } catch { }
        }

        CheatToggles.skipMeeting = false;
    }

    public static void CallMeetingCheat()
    {
        if (!CheatToggles.callMeeting) return;

        if (Utils.isHost)
        {
            // Same as PlayerControl.ReportDeadBody but without additional checks
            MeetingRoomManager.Instance.AssignSelf(PlayerControl.LocalPlayer, null);
            DestroyableSingleton<HudManager>.Instance.OpenMeetingRoom(PlayerControl.LocalPlayer);
            PlayerControl.LocalPlayer.RpcStartMeeting(null);
        }
        else
        {
            PlayerControl.LocalPlayer.CmdReportDeadBody(null);
        }

        CheatToggles.callMeeting = false;
    }

    public static void ForceStartGameCheat()
    {
        if (!CheatToggles.forceStartGame) return;

        if (Utils.isHost && Utils.isLobby)
        {
            AmongUsClient.Instance.SendStartGame();
        }

        CheatToggles.forceStartGame = false;
    }

    public static void CompleteMyTasksCheat()
    {
        if (CheatToggles.completeMyTasks)
        {
            foreach (var task in PlayerControl.LocalPlayer.myTasks)
            {
                Utils.CompleteTask(task);
            }

            CheatToggles.completeMyTasks = false;
        }
        
        if (CheatToggles.autoCompleteTasks && Utils.isInGame && PlayerControl.LocalPlayer != null)
        {
            if (MeetingHud.Instance != null) return; // Do not auto-complete during meetings
            
            if (CheatToggles.autoCompleteNoAlwaysUpdates && GameOptionsManager.Instance != null && GameOptionsManager.Instance.CurrentGameOptions != null)
            {
                if (GameOptionsManager.Instance.CurrentGameOptions.GetInt(Int32OptionNames.TaskBarMode) == 0) // Normal/Always
                {
                    return;
                }
            }
            
            // Get time elapsed since game started
            float gameTimeElapsed = Time.time - GameData.TimeGameStarted;
            if (gameTimeElapsed >= CheatToggles.autoCompleteDelay)
            {
                if (Time.time - _lastAutoCompleteTime >= CheatToggles.autoCompleteInterval) // Smart interval
                {
                    foreach (var task in PlayerControl.LocalPlayer.myTasks)
                    {
                        if (!task.IsComplete)
                        {
                            Utils.CompleteTask(task);
                            _lastAutoCompleteTime = Time.time;
                            break; // Only complete one task at a time
                        }
                    }
                }
            }
        }
    }

    public static void OpenSabotageMapCheat()
    {
        if (!CheatToggles.sabotageMap) return;

        DestroyableSingleton<HudManager>.Instance.ToggleMapVisible(new MapOptions
        {
            Mode = MapOptions.Modes.Sabotage
        });

        CheatToggles.sabotageMap = false;
    }

    public static void HandleEngineerCheats(EngineerRole engineerRole)
    {
        if (CheatToggles.endlessVentTime)
        {
            // Makes vent time incredibly long (float.MaxValue) so that it never ends
            engineerRole.inVentTimeRemaining = float.MaxValue;
        }
        else if (engineerRole.inVentTimeRemaining > engineerRole.GetCooldown())
        {
            // Vent time is reset to normal value after the cheat is disabled
            engineerRole.inVentTimeRemaining = engineerRole.GetCooldown();
        }

        if (CheatToggles.noVentCooldown)
        {
            if (engineerRole.cooldownSecondsRemaining > 0f)
            {
                engineerRole.cooldownSecondsRemaining = 0f;

                DestroyableSingleton<HudManager>.Instance.AbilityButton.ResetCoolDown();
                DestroyableSingleton<HudManager>.Instance.AbilityButton.SetCooldownFill(0f);
            }
        }
    }

    public static void HandleShapeshifterCheats(ShapeshifterRole shapeshifterRole)
    {
        // Shapeshift cooldown is client-side: CmdCheckShapeshift carries no cooldown/timing field for the
        // server to validate against (unlike Phantom's CmdCheckVanish(maxDuration)), so zeroing it is safe.
        if (CheatToggles.noShapeshiftCooldown)
        {
            shapeshifterRole.cooldownSecondsRemaining = 0f;

            DestroyableSingleton<HudManager>.Instance.AbilityButton.ResetCoolDown();
            DestroyableSingleton<HudManager>.Instance.AbilityButton.SetCooldownFill(0f);
        }

        if (CheatToggles.endlessSsDuration)
        {
            // Makes shapeshift duration so incredibly long (float.MaxValue) so that it never ends
            shapeshifterRole.durationSecondsRemaining = float.MaxValue;
        }
        else if (shapeshifterRole.durationSecondsRemaining > GameManager.Instance.LogicOptions.GetRoleFloat(FloatOptionNames.ShapeshifterDuration))
        {
            // Shapeshift duration is reset to normal value after the cheat is disabled
            shapeshifterRole.durationSecondsRemaining = GameManager.Instance.LogicOptions.GetRoleFloat(FloatOptionNames.ShapeshifterDuration);

        }
    }

    public static void HandleScientistCheats(ScientistRole scientistRole)
    {
        if (CheatToggles.noVitalsCooldown)
        {
            scientistRole.currentCooldown = 0f;
        }

        if (CheatToggles.endlessBattery)
        {
            // Makes vitals battery so incredibly long (float.MaxValue) so that it never ends
            scientistRole.currentCharge = float.MaxValue;
        }
        else if (scientistRole.currentCharge > scientistRole.RoleCooldownValue)
        {
            // Battery charge is reset to normal value after the cheat is disabled
            scientistRole.currentCharge = scientistRole.RoleCooldownValue;
        }
    }

    public static void HandleTrackerCheats(TrackerRole trackerRole)
    {
        if (CheatToggles.noTrackingCooldown)
        {
            trackerRole.cooldownSecondsRemaining = 0f;
            trackerRole.delaySecondsRemaining = 0f;

            DestroyableSingleton<HudManager>.Instance.AbilityButton.ResetCoolDown();
            DestroyableSingleton<HudManager>.Instance.AbilityButton.SetCooldownFill(0f);
        }

        if (CheatToggles.noTrackingDelay && MapBehaviour.Instance != null)
        {
            MapBehaviour.Instance.trackedPointDelayTime = GameManager.Instance.LogicOptions.GetRoleFloat(FloatOptionNames.TrackerDelay);
        }

        if (CheatToggles.endlessTracking)
        {
            // Makes vitals battery so incredibly long (float.MaxValue) so that it never ends
            trackerRole.durationSecondsRemaining = float.MaxValue;
        }
        else if (trackerRole.durationSecondsRemaining > GameManager.Instance.LogicOptions.GetRoleFloat(FloatOptionNames.TrackerDuration))
        {
            // Battery charge is reset to normal value after the cheat is disabled
            trackerRole.durationSecondsRemaining = GameManager.Instance.LogicOptions.GetRoleFloat(FloatOptionNames.TrackerDuration);
        }
    }

    public static void HandleDetectiveCheats(DetectiveRole detectiveRole)
    {
        // Interrogate is a purely client-side action (DetectiveRole.Interrogate is a private local method with
        // no server Check RPC), so zeroing the client cooldown is safe - no anticheat gate, unlike Phantom.
        if (CheatToggles.noInterrogateCooldown)
        {
            detectiveRole.cooldownSecondsRemaining = 0f;

            DestroyableSingleton<HudManager>.Instance.AbilityButton.ResetCoolDown();
            DestroyableSingleton<HudManager>.Instance.AbilityButton.SetCooldownFill(0f);
        }
    }

    private static bool _seekerVentShown;

    public static void UseVentCheat(HudManager hudManager)
    {
        // Guard every dereference instead of relying on a blanket try-catch. This runs every frame from
        // HudManager.Update, and in several states - most notably the horse (NormalFools) event, and any
        // time before the role is assigned - LocalPlayer.Data.Role is null. Walking the whole chain blindly
        // threw a caught NRE *every frame*, which was harmless to gameplay but flooded the first-chance
        // exception machinery (and the log, under diagnostics). Bail quietly when anything isn't ready.
        var local = PlayerControl.LocalPlayer;
        if (local == null) return;

        var data = local.Data;
        if (data == null || data.Role == null) return;

        // Engineers & Impostors don't need this cheat so it is disabled for them.
        // Ghost venting causes issues so it is also disabled.
        if (!data.Role.CanVent && !data.IsDead
            && hudManager != null
            && hudManager.ImpostorVentButton != null
            && hudManager.ImpostorVentButton.gameObject != null)
        {
            hudManager.ImpostorVentButton.gameObject.SetActive(CheatToggles.unlockVents);
        }

        // Hide and Seek hides the seeker's vent button, so show it only while the cheat is on and hide it again after.
        if (Utils.isSeeker && !data.IsDead && (CheatToggles.seekerVent || _seekerVentShown)
            && hudManager != null
            && hudManager.ImpostorVentButton != null
            && hudManager.ImpostorVentButton.gameObject != null)
        {
            hudManager.ImpostorVentButton.gameObject.SetActive(CheatToggles.seekerVent);
            _seekerVentShown = CheatToggles.seekerVent;
        }
    }

    public static void KickVentsCheat()
    {
        if (!CheatToggles.kickVents) return;

        // Boot the local player first (before setting the flag that would block it)
        if (!CheatToggles.ventsExcludeSelf
            && PlayerControl.LocalPlayer != null
            && PlayerControl.LocalPlayer.inVent)
        {
            int vId = Vent.currentVent != null ? Vent.currentVent.Id : 0;
            PlayerControl.LocalPlayer.MyPhysics.RpcExitVent(vId);
        }

        // Boot everyone else
        CheatToggles.isCheatBootingVents = true;
        foreach(var vent in ShipStatus.Instance.AllVents)
        {
            VentilationSystem.Update(VentilationSystem.Operation.BootImpostors, vent.Id);
        }
        CheatToggles.isCheatBootingVents = false;

        CheatToggles.kickVents = false;
    }

    private static float _localVentEntryTime;
    private static float _pendingRemoteBootTime;
    private static bool _pendingRemoteBoot;

    /// <summary>
    /// Called from the Vent.EnterVent RPC patch. Schedules a delayed boot
    /// so the VentilationSystem has time to register the player first.
    /// </summary>
    public static void OnPlayerEnteredVent(PlayerControl pc)
    {
        if (!CheatToggles.disableVents) return;
        if (pc == null) return;
        if (pc.AmOwner) return; // Local player handled separately with delay
        if (CheatToggles.ventsExcludeSelf && pc.AmOwner) return;

        // Schedule a boot 1 second from now so the VentilationSystem update
        // has time to register this player in the vent
        _pendingRemoteBoot = true;
        _pendingRemoteBootTime = Time.time;
    }

    public static void DisableVentsCheat()
    {
        if (!CheatToggles.disableVents)
        {
            _pendingRemoteBoot = false;
            _localVentEntryTime = 0f;
            return;
        }

        // === Handle local player exit with delay for animation ===
        if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.inVent)
        {
            if (_localVentEntryTime == 0f) _localVentEntryTime = Time.time;

            if (!CheatToggles.ventsExcludeSelf && Time.time - _localVentEntryTime > 1.2f)
            {
                // Boot ourselves out with RpcExitVent - the exact self-exit mechanism Kick All uses, which
                // works reliably. BootImpostors on our own vent does NOT actually eject the local player,
                // which is why Disable Vents previously appeared to skip us.
                int vId = Vent.currentVent != null ? Vent.currentVent.Id : 0;
                if (PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.MyPhysics != null)
                {
                    PlayerControl.LocalPlayer.MyPhysics.RpcExitVent(vId);
                }
                _localVentEntryTime = Time.time + 999f;
            }
        }
        else
        {
            _localVentEntryTime = 0f;
        }

        // === Handle remote player boot (delayed from EnterVent RPC) ===
        if (_pendingRemoteBoot && Time.time - _pendingRemoteBootTime > 0.3f)
        {
            _pendingRemoteBoot = false;

            CheatToggles.isCheatBootingVents = true;
            foreach (var vent in ShipStatus.Instance.AllVents)
            {
                VentilationSystem.Update(VentilationSystem.Operation.BootImpostors, vent.Id);
            }
            CheatToggles.isCheatBootingVents = false;
        }
    }

    // Vent Network: while inside any vent, press the Right arrow to hop to the next vent and the
    // Left arrow for the previous one, cycling through EVERY vent on the map, not just physically
    // connected ones.
    // The normal directional arrows are left completely untouched, so the real connected-vent paths
    // still show and stay clickable; this only layers a keyboard shortcut on top. Vents are visited
    // in a nearest-neighbour order (each step is the closest not-yet-visited vent) so the cycle
    // sweeps the map in short hops instead of jumping around at random. The hop reuses the game's own
    // connected-vent move by briefly pointing the current vent's arrow at the target, so it travels
    // exactly like a normal vent-to-vent move. Poll this from a per-frame Update (GetKeyDown).
    public static string VentNetworkLabel = "";
    public static string VentNetworkLabelShadow = "";
    private static List<Vent> _cachedTour = new List<Vent>();
    private static int _cachedTourHash = -1;

    public static void VentNetworkInput()
    {
        var local = PlayerControl.LocalPlayer;
        if (!CheatToggles.ventNetwork || local == null || ShipStatus.Instance == null)
        {
            VentNetworkLabel = "";
            VentNetworkLabelShadow = "";
            ClearVentTracers();
            return;
        }

        var current = Vent.currentVent;
        if (current == null || !local.inVent)
        {
            // Not in a vent yet: allow a left-click on a nearby vent to ENTER it (within our interaction
            // range), so entering works the same way hopping does. This makes the vent click consistent
            // everywhere and lets it pair with Hydra's Move In Vents (walk up to a vent, click to enter).
            VentNetworkLabel = "";
            VentNetworkLabelShadow = "";
            ClearVentTracers();
            TryClickEnterVent(local);
            return;
        }

        // The vent we're in already knows where its arrows go (rewired into the vent chain by the
        // SetButtons patch). Draw a green tracer to each vent those arrows can reach - no on-screen label,
        // no separate "previous" colour; every vent you can hop to from here is just green.
        VentNetworkLabel = "";
        VentNetworkLabelShadow = "";

        // Guide lines are optional: when "Hide Guide Lines" is on we still hop exactly the same (the hop
        // logic reads current.Left/Right/Center directly), we just draw every tracer clear so nothing shows.
        bool showLines = !CheatToggles.ventNetworkHideLines;
        foreach (var v in ShipStatus.Instance.AllVents)
        {
            if (v == null) continue;
            bool reachable = showLines && v.Id != current.Id &&
                ((current.Left != null && v.Id == current.Left.Id)
                 || (current.Right != null && v.Id == current.Right.Id)
                 || (current.Center != null && v.Id == current.Center.Id));
            Utils.DrawTracer(v.gameObject, local.gameObject, reachable ? Color.green : Color.clear);
        }

        // Arrow keys typed into the scripting editor shouldn't hop vents.
        if (MenuUI.TextInputActive) return;

        var forward = Input.GetKeyDown(KeyCode.RightArrow);
        var backward = Input.GetKeyDown(KeyCode.LeftArrow);
        
        Vent target = null;

        if (forward || backward)
        {
            // Arrow keys hop along the vent's own connections, matching the on-screen arrows.
            target = forward ? current.Right : current.Left;
        }
        else if (Input.GetMouseButtonDown(0) && Camera.main != null && !MalumESP.IsMouseOverActiveMenuGUI())
        {
            Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Input.mousePosition);

            // The game's HUD buttons are pinned to the screen in the same world space the camera renders,
            // so a HUD button (e.g. the minimap button in a corner) can sit right on top of a vent's
            // on-screen position. Don't let a click that's really on a game button fall through and hop
            // the vent network - that teleported players who were just trying to open the map.
            if (!IsMouseOverGameButton(mouseWorld))
            {
                float closestDist = VentClickRadius;

                // Note: the current vent is intentionally NOT excluded. With Move In Vents you can walk
                // away from the vent you entered, so clicking it should snap you back onto it.
                foreach (var v in ShipStatus.Instance.AllVents)
                {
                    if (v == null) continue;
                    float dist = Vector2.Distance(mouseWorld, v.transform.position);
                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        target = v;
                    }
                }
            }
        }

        if (target == null) return;

        try
        {
            if (target.Id == current.Id)
            {
                // Clicking the vent we're currently in (after walking off it with Move In Vents) teleports
                // us back onto it rather than hopping to a different vent.
                MalumTeleport.TeleportTo((Vector2)(current.transform.position + current.Offset));
            }
            else
            {
                var original = current.Right;
                current.Right = target;
                current.ClickRight();
                current.Right = original;
            }
        }
        catch { }
    }

    // How close (world units) a click must land to a vent's centre to count as clicking that vent.
    private const float VentClickRadius = 1.1f;

    // Left-click a nearby vent to enter it when we're not already in one. Gated to roles that can vent
    // (or Unlock Vents), and only fires if we're actually within our (possibly extended) interaction
    // range of that vent - so it mirrors the game's own "stand near a vent and press Vent" rule and pairs
    // with the Vent Interaction Range option to let you enter from a distance.
    private static void TryClickEnterVent(PlayerControl local)
    {
        if (local == null || local.Data == null || local.Data.IsDead) return;
        if (!Input.GetMouseButtonDown(0) || Camera.main == null) return;
        if (MalumESP.IsMouseOverActiveMenuGUI()) return;
        if (MeetingHud.Instance != null || !local.CanMove) return;

        bool canVent = (local.Data.Role != null && local.Data.Role.CanVent) || CheatToggles.unlockVents;
        if (!canVent) return;

        Vector2 mouseWorld = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        if (IsMouseOverGameButton(mouseWorld)) return;

        Vent target = null;
        float closest = VentClickRadius;
        foreach (var v in ShipStatus.Instance.AllVents)
        {
            if (v == null) continue;
            float dist = Vector2.Distance(mouseWorld, (Vector2)v.transform.position);
            if (dist < closest) { closest = dist; target = v; }
        }
        if (target == null) return;

        // Must be within our (possibly extended) interaction range of the vent to enter it.
        float playerDist = Vector2.Distance(local.GetTruePosition(), (Vector2)target.transform.position);
        float maxDist = target.UsableDistance * (CheatToggles.ventRange ? Mathf.Max(1f, CheatToggles.ventRangeMult) : 1f);
        if (playerDist > maxDist) return;

        try
        {
            // Entering a vent doesn't move you to it, so a far / click-selected vent would leave you
            // standing in the open while "inside" a vent. Teleport onto the vent first so entering it from
            // range actually puts you in it - this is what makes extended / infinite range usable by click.
            MalumTeleport.TeleportTo((Vector2)(target.transform.position + target.Offset));
            local.MyPhysics.RpcEnterVent(target.Id);
        }
        catch { }
    }

    // True when the world point sits on a game HUD button (minimap, chat, settings, ability buttons, ...),
    // so the vent-network click can defer to the button instead of teleporting through it. Vents are
    // deliberately excluded - they are the legitimate click targets for the vent network.
    private static bool IsMouseOverGameButton(Vector2 world)
    {
        try
        {
            var hits = Physics2D.OverlapPointAll(world);
            if (hits == null) return false;

            foreach (var col in hits)
            {
                if (col == null) continue;
                if (col.GetComponentInParent<PassiveButton>() == null) continue;
                if (col.GetComponentInParent<Vent>() != null) continue; // a vent is a valid target, not a blocker
                return true;
            }
        }
        catch { }

        return false;
    }

    private static void ClearVentTracers()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || ShipStatus.Instance == null) return;
        foreach (var v in ShipStatus.Instance.AllVents)
        {
            if (v != null) Utils.DrawTracer(v.gameObject, local.gameObject, Color.clear);
        }
    }

    // Orders every vent into a nearest-neighbour tour: start from the first vent, then repeatedly
    // walk to the closest vent not yet visited. Consecutive entries are physically close, so cycling
    // through the tour feels like short hops around the map rather than random teleports. Recomputed
    // on demand (deterministic from vent positions, so the order stays stable between presses).
    internal static List<Vent> BuildNearestVentTour()
    {
        if (ShipStatus.Instance == null || ShipStatus.Instance.AllVents == null) return new List<Vent>();
        int hash = ShipStatus.Instance.AllVents.Length;
        if (_cachedTour != null && _cachedTour.Count > 0 && _cachedTourHash == hash && _cachedTour[0] != null) return _cachedTour;

        _cachedTourHash = hash;
        var remaining = new List<Vent>();
        foreach (var vent in ShipStatus.Instance.AllVents)
        {
            if (vent != null) remaining.Add(vent);
        }

        var tour = new List<Vent>();
        if (remaining.Count == 0) return tour;

        var currentVent = remaining[0];
        remaining.RemoveAt(0);
        tour.Add(currentVent);

        while (remaining.Count > 0)
        {
            var here = (Vector2)currentVent.transform.position;
            var bestIndex = 0;
            var bestDistance = float.MaxValue;

            for (var i = 0; i < remaining.Count; i++)
            {
                var distance = ((Vector2)remaining[i].transform.position - here).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestIndex = i;
                }
            }

            currentVent = remaining[bestIndex];
            remaining.RemoveAt(bestIndex);
            tour.Add(currentVent);
        }

        _cachedTour = tour;
        return tour;
    }

    public static void KillAllCheat()
    {
        if (!CheatToggles.killAll) return;

        if (Utils.isLobby)
        {
            HudManager.Instance.Notifier.AddDisconnectMessage("Killing in lobby disabled for being too buggy");
        }
        else
        {
            // Kill all players by sending a successful MurderPlayer RPC call
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.Data == null) continue;

                Utils.MurderPlayer(player, MurderResultFlags.Succeeded);
            }
        }

        CheatToggles.killAll = false;
    }

    public static void KillAllCrewCheat()
    {
        if (!CheatToggles.killAllCrew) return;

        if (Utils.isLobby)
        {
            HudManager.Instance.Notifier.AddDisconnectMessage("Killing in lobby disabled for being too buggy");
        }
        else
        {
            // Kill all crewmates by sending a successful MurderPlayer RPC call
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.Data == null) continue;

                if (player.Data.Role != null && player.Data.Role.TeamType == RoleTeamTypes.Crewmate)
                {
                    Utils.MurderPlayer(player, MurderResultFlags.Succeeded);
                }
            }
        }

        CheatToggles.killAllCrew = false;
    }

    public static void KillAllImpsCheat()
    {
        if (!CheatToggles.killAllImps) return;

        if (Utils.isLobby)
        {
            HudManager.Instance.Notifier.AddDisconnectMessage("Killing in lobby disabled for being too buggy");
        }
        else
        {
            // Kill all impostors by sending a successful MurderPlayer RPC call
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.Data == null) continue;

                if (player.Data.Role != null && player.Data.Role.TeamType == RoleTeamTypes.Impostor)
                {
                    Utils.MurderPlayer(player, MurderResultFlags.Succeeded);
                }
            }
        }

        CheatToggles.killAllImps = false;
    }

    public static void ProtectCheat()
    {
        if (!Utils.isHost || Utils.isLobby) return;

        foreach (var player in ProtectUI.playersToProtect)
        {
            if (player.protectedByGuardianId == -1) // -1 means no protection is currently active
            {
                //PlayerControl.LocalPlayer.TurnOnProtection(true, PlayerControl.LocalPlayer.cosmetics.ColorId, PlayerControl.LocalPlayer.PlayerId);
                PlayerControl.LocalPlayer.RpcProtectPlayer(player, PlayerControl.LocalPlayer.cosmetics.ColorId);
            }
        }
    }

    private static float _lastRightClickTpTime = 0f;

    public static void TeleportCursorCheat()
    {
        if (PlayerControl.LocalPlayer?.NetTransform == null || Camera.main == null) return;
        if (!CheatToggles.teleportCursor) return;

        // Prevent TPing when clicking over active menu GUI
        if (MalumESP.IsMouseOverActiveMenuGUI()) return;

        // Teleport player to cursor's in-world position on right-click with rate limit to prevent RPC spam kick
        if (Input.GetMouseButtonDown(1))
        {
            if (Time.time - _lastRightClickTpTime < 0.15f) return;
            _lastRightClickTpTime = Time.time;

            Vector3 mousePos = Input.mousePosition;
            Vector2 worldPos = Camera.main.ScreenToWorldPoint(mousePos);

            MalumTeleport.TeleportTo(worldPos, quick: true);
        }
    }

    public static void NoClipCheat()
    {
        try
        {

            PlayerControl.LocalPlayer.Collider.enabled = !(CheatToggles.noClip || PlayerControl.LocalPlayer.onLadder);

        } catch { }
    }

    public static void PlayScannerCheat()
    {
        if (CheatToggles.animMedScan && !_isScanAnimActive)
        {
            Utils.ForceSetScanner(PlayerControl.LocalPlayer, true);
            _isScanAnimActive = true;
        }
        else if (!CheatToggles.animMedScan && _isScanAnimActive)
        {
            Utils.ForceSetScanner(PlayerControl.LocalPlayer, false);
            _isScanAnimActive = false;
        }
    }

    public static void PlayAnimationCheat()
    {
        if (CheatToggles.animPet && Utils.isPlayer && PlayerControl.LocalPlayer.cosmetics != null && PlayerControl.LocalPlayer.cosmetics.CurrentPet != null)
        {
            // Don't move LocalPlayer, just send the RPC so others see the petting animation
            RpcPetMessage rpcMessage = new(PlayerControl.LocalPlayer.MyPhysics.NetId,
                PlayerControl.LocalPlayer.cosmetics.CurrentPet.PettingPlayerPosition,
                PlayerControl.LocalPlayer.cosmetics.CurrentPet.transform.position);
            AmongUsClient.Instance.LateBroadcastReliableMessage(Unsafe.As<IGameDataMessage>(rpcMessage));
            CheatToggles.animPet = false;
        }
        byte mapId = Utils.GetCurrentMapID();

        if (mapId == byte.MaxValue) return;

        var map = (MapNames)mapId;

        if (CheatToggles.animShields)
        {
            if (map is MapNames.Skeld or MapNames.Dleks)
            {
                Utils.ForcePlayAnimation((byte)TaskTypes.PrimeShields);
            }
            CheatToggles.animShields = false;
        }

        if (CheatToggles.animAsteroids)
        {
            if (map is MapNames.Skeld or MapNames.Dleks or MapNames.Polus)
            {
                Utils.ForcePlayAnimation((byte)TaskTypes.ClearAsteroids);
            }
            else
            {
                CheatToggles.animAsteroids = false;
            }
        }

        if (CheatToggles.animEmptyGarbage)
        {
            if (map is MapNames.Skeld or MapNames.Dleks)
            {
                Utils.ForcePlayAnimation((byte)TaskTypes.EmptyGarbage);
            }

            CheatToggles.animEmptyGarbage = false;
        }

        if (map is not (MapNames.MiraHQ or MapNames.Fungle))
        {
            if (CheatToggles.animCamsInUse && !_isCamsAnimActive)
            {
                // ShipStatus.Instance.UpdateSystem(SystemTypes.Security, PlayerControl.LocalPlayer, (byte)(CheatToggles.animCamsInUse ? 1 : 0));
                ShipStatus.Instance.RpcUpdateSystem(SystemTypes.Security, 1);
                _isCamsAnimActive = true;
            }
            else if (!CheatToggles.animCamsInUse && _isCamsAnimActive)
            {
                // Turn off cams if the cheat was used before and is now disabled
                ShipStatus.Instance.RpcUpdateSystem(SystemTypes.Security, 0);
                _isCamsAnimActive = false;
            }
        }
        else
        {
            CheatToggles.animCamsInUse = false;
        }
    }

    public static void StopShipAnimCheats()
    {
        CheatToggles.animShields = false;
        CheatToggles.animAsteroids = false;
        CheatToggles.animEmptyGarbage = false;
        CheatToggles.animMedScan = false;
        CheatToggles.animCamsInUse = false;

        // This ensures cams and scan animations don't remain marked as active if the player
        // disconnects while the toggles are on (as this may cause unusual RPCs in lobbies)

        _isCamsAnimActive = false;
        _isScanAnimActive = false;
    }

    public static void HandAnimationCheat()
    {
        bool isDead = PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null && PlayerControl.LocalPlayer.Data.IsDead;
        if (CheatToggles.handAnimEnabled && Utils.isPlayer && PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.MyPhysics != null && !isDead)
        {
            PlayerControl target = PlayerControl.LocalPlayer;
            if (CheatToggles.handAnimTargetId != 255)
            {
                foreach (var p in PlayerControl.AllPlayerControls)
                {
                    if (p.PlayerId == CheatToggles.handAnimTargetId)
                    {
                        target = p;
                        break;
                    }
                }
            }

            Vector2 playerPos = target.GetTruePosition();
            bool isFlipped = target.MyPhysics.FlipX;
            float facing = isFlipped ? -1f : 1f;

            float speed = Mathf.Max(0.1f, CheatToggles.handAnimSpeed);
            float radius = Mathf.Max(0.1f, CheatToggles.handAnimRadius);
            float t = Time.time * speed * 2.5f;

            Vector2 handPos = playerPos;
            int pattern = Mathf.Clamp(CheatToggles.handAnimPattern, 0, 12);

            switch (pattern)
            {
                case 0: // Goon (Forward petting hand with stroke length/travel distance scaled by radius)
                    float strokeLength = 0.18f * radius;
                    float gOsc = Mathf.Sin(t * 2.5f) * strokeLength;
                    handPos.x = playerPos.x + (0.35f * facing) + (gOsc * facing);
                    handPos.y = playerPos.y + 0.22f;
                    break;

                case 1: // Orbit (Circle around player)
                    handPos.x = playerPos.x + Mathf.Cos(t) * radius;
                    handPos.y = playerPos.y + 0.36f + Mathf.Sin(t) * radius;
                    break;

                case 2: // Figure 8 (Infinity loop)
                    handPos.x = playerPos.x + Mathf.Sin(t) * radius;
                    handPos.y = playerPos.y + 0.36f + Mathf.Sin(2f * t) * (radius * 0.5f);
                    break;

                case 3: // Halo (Floating ring above head)
                    handPos.x = playerPos.x + Mathf.Cos(t) * (radius * 0.45f);
                    handPos.y = playerPos.y + 0.85f + Mathf.Sin(t) * (radius * 0.18f);
                    break;

                case 4: // Wiper Wave (Arc swing in front of bean)
                    float arc = Mathf.Sin(t * 1.5f) * 0.8f;
                    handPos.x = playerPos.x + (Mathf.Sin(arc) * radius * facing) + (0.35f * facing);
                    handPos.y = playerPos.y + 0.36f + Mathf.Cos(arc) * (radius * 0.45f);
                    break;

                case 5: // Head Pat (Up and down bounce on head)
                    float bounce = Mathf.Abs(Mathf.Sin(t * 2.5f)) * 0.35f;
                    handPos.x = playerPos.x + (0.05f * facing);
                    handPos.y = playerPos.y + 0.65f + bounce;
                    break;

                case 6: // Shield (High-speed barrier spin)
                    float fastT = Time.time * speed * 6.5f;
                    handPos.x = playerPos.x + Mathf.Cos(fastT) * (radius * 0.85f);
                    handPos.y = playerPos.y + 0.36f + Mathf.Sin(fastT) * (radius * 0.85f);
                    break;

                case 7: // Heart (Love pattern)
                    float ht = t * 1.3f;
                    float hx = Mathf.Pow(Mathf.Sin(ht), 3);
                    float hy = (13f * Mathf.Cos(ht) - 5f * Mathf.Cos(2f * ht) - 2f * Mathf.Cos(3f * ht) - Mathf.Cos(4f * ht)) / 16f;
                    handPos.x = playerPos.x + hx * (radius * 0.9f);
                    handPos.y = playerPos.y + 0.45f + hy * (radius * 0.7f);
                    break;

                case 8: // Boomerang (Throws forward away from player, curves up in an arc, and returns)
                    float bT = t * 1.8f;
                    float forwardReach = (1f - Mathf.Cos(bT)) * (radius * 1.25f);
                    float arcHeight = Mathf.Sin(bT) * (radius * 0.65f);
                    handPos.x = playerPos.x + (forwardReach * facing);
                    handPos.y = playerPos.y + 0.40f + arcHeight;
                    break;

                case 9: // Barrage (Rapid punches in front)
                    float pSpeed = t * 3.5f;
                    float pDist = 0.35f + Mathf.PingPong(pSpeed, 0.45f * radius);
                    float pY = Mathf.Sin(pSpeed * 2.2f) * 0.15f;
                    handPos.x = playerPos.x + (pDist * facing);
                    handPos.y = playerPos.y + 0.35f + pY;
                    break;

                case 10: // Spiral (Expanding and contracting vortex)
                    float sRadius = radius * (0.3f + Mathf.PingPong(t * 0.4f, 1.1f));
                    handPos.x = playerPos.x + Mathf.Cos(t * 1.6f) * sRadius;
                    handPos.y = playerPos.y + 0.36f + Mathf.Sin(t * 1.6f) * sRadius;
                    break;

                case 11: // Tornado (Vertical corkscrew spiral)
                    float vert = Mathf.Sin(t * 0.8f);
                    float tRadius = radius * (0.35f + (vert + 1f) * 0.3f);
                    handPos.x = playerPos.x + Mathf.Cos(t * 2.8f) * tRadius;
                    handPos.y = playerPos.y + 0.35f + vert * 0.45f;
                    break;

                case 12: // Foot Tickle (Directly touching the bean's feet with high-frequency flutter)
                    float tickleVibeX = Mathf.Sin(t * 10f) * (0.15f * radius);
                    float tickleVibeY = Mathf.Abs(Mathf.Sin(t * 16f)) * 0.06f;
                    handPos.x = playerPos.x + tickleVibeX;
                    handPos.y = playerPos.y + 0.08f + tickleVibeY;
                    break;

                default:
                    handPos.x = playerPos.x + Mathf.Cos(t) * radius;
                    handPos.y = playerPos.y + 0.36f + Mathf.Sin(t) * radius;
                    break;
            }

            try
            {
                if (PlayerControl.LocalPlayer.cosmetics?.PettingHand != null)
                {
                    var hand = PlayerControl.LocalPlayer.cosmetics.PettingHand;
                    hand.gameObject.SetActive(true);
                    hand.transform.position = new Vector3(handPos.x, handPos.y, -3.0f);

                    if (hand.HandSprite != null)
                    {
                        hand.HandSprite.enabled = true;
                        hand.HandSprite.gameObject.SetActive(true);
                        hand.HandSprite.color = Color.white;
                        if (pattern == 8)
                        {
                            hand.HandSprite.flipX = Mathf.Sin(t * 1.8f) < 0 ? (facing > 0) : (facing < 0);
                        }
                        else
                        {
                            hand.HandSprite.flipX = handPos.x < playerPos.x;
                        }
                        hand.HandSprite.maskInteraction = SpriteMaskInteraction.None;

                        var bodyRenderer = PlayerControl.LocalPlayer.cosmetics?.currentBodySprite?.BodySprite;
                        if (bodyRenderer != null)
                        {
                            hand.HandSprite.sortingLayerID = bodyRenderer.sortingLayerID;
                            hand.HandSprite.sortingLayerName = bodyRenderer.sortingLayerName;
                            hand.HandSprite.sortingOrder = bodyRenderer.sortingOrder + 1000;
                        }
                        else
                        {
                            hand.HandSprite.sortingOrder = 32767;
                        }
                    }

                    if (hand.HandSpriteAnim != null && hand.PetClip != null)
                    {
                        if (!hand.HandSpriteAnim.Playing || !_wasHandAnimActive)
                        {
                            hand.HandSpriteAnim.Play(hand.PetClip, 1f);
                        }
                    }
                    else if (PlayerControl.LocalPlayer.cosmetics?.currentPet != null && !_wasHandAnimActive)
                    {
                        hand.StartPet(PlayerControl.LocalPlayer.cosmetics.currentPet);
                    }
                }
            }
            catch { }

            // Broadcast RPC so peers in the lobby see the animated hand path smoothly
            _handAnimTimer += Time.deltaTime;
            if (!_wasHandAnimActive || _handAnimTimer >= 0.08f)
            {
                _handAnimTimer = 0f;
                try
                {
                    if (AmongUsClient.Instance != null && PlayerControl.LocalPlayer.MyPhysics != null)
                    {
                        Vector2 myPos = PlayerControl.LocalPlayer.GetTruePosition();
                        // Send-only pet message: peers still see the animated hand, but the petting is NOT
                        // executed on our own client, so the local player never drops into the petting pose
                        // (which was freezing movement every ~0.08s and making walking stutter).
                        RpcPetMessage petMsg = new(PlayerControl.LocalPlayer.MyPhysics.NetId, myPos, handPos);
                        AmongUsClient.Instance.LateBroadcastReliableMessage(Unsafe.As<IGameDataMessage>(petMsg));
                    }
                }
                catch { }
            }
            _wasHandAnimActive = true;
        }
        else if (_wasHandAnimActive)
        {
            _wasHandAnimActive = false;
            _handAnimTimer = 0f;
            try
            {
                if (PlayerControl.LocalPlayer?.cosmetics?.PettingHand != null)
                {
                    var hand = PlayerControl.LocalPlayer.cosmetics.PettingHand;
                    hand.StopPetting();
                    if (hand.HandSprite != null) hand.HandSprite.enabled = false;
                    hand.gameObject.SetActive(false);
                }
                if (AmongUsClient.Instance != null && PlayerControl.LocalPlayer?.MyPhysics != null)
                {
                    PlayerControl.LocalPlayer.MyPhysics.RpcCancelPet();
                }
            }
            catch { }
        }
    }
}
