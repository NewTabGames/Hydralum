using HarmonyLib;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace MalumMenu;

[HarmonyPatch(typeof(EngineerRole), nameof(EngineerRole.FixedUpdate))]
public static class EngineerRole_FixedUpdate
{
    public static void Postfix(EngineerRole __instance)
    {
        try {
            if (__instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                MalumCheats.HandleEngineerCheats(__instance);
            }
        } catch { }
    }
}

[HarmonyPatch(typeof(ShapeshifterRole), nameof(ShapeshifterRole.FixedUpdate))]
public static class ShapeshifterRole_FixedUpdate
{
    public static void Postfix(ShapeshifterRole __instance)
    {
        try
        {
            if (__instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                MalumCheats.HandleShapeshifterCheats(__instance);
            }
        } catch { }
    }
}

[HarmonyPatch(typeof(ScientistRole), nameof(ScientistRole.Update))]
public static class ScientistRole_Update
{
    public static void Postfix(ScientistRole __instance)
    {
        try {
            if (__instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                MalumCheats.HandleScientistCheats(__instance);
            }
        } catch { }
    }
}

[HarmonyPatch(typeof(TrackerRole), nameof(TrackerRole.FixedUpdate))]
public static class TrackerRole_FixedUpdate
{
    public static void Postfix(TrackerRole __instance)
    {
        try {
            if (__instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                MalumCheats.HandleTrackerCheats(__instance);
            }
        } catch { }
    }
}

[HarmonyPatch(typeof(DetectiveRole), nameof(DetectiveRole.FixedUpdate))]
public static class DetectiveRole_FixedUpdate
{
    public static void Postfix(DetectiveRole __instance)
    {
        try {
            if (__instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                MalumCheats.HandleDetectiveCheats(__instance);
            }
        } catch { }
    }
}

[HarmonyPatch(typeof(DetectiveRole), nameof(DetectiveRole.SetCooldown))]
public static class DetectiveRole_SetCooldown
{
    // SetCooldown runs at role assignment (via Initialize) and after each interrogate. If we only
    // zeroed the cooldown in FixedUpdate, becoming Detective with the toggle already active could leave
    // the initial cooldown standing until the freshly-created component starts ticking FixedUpdate.
    // Skipping SetCooldown when the toggle is on means no cooldown is ever applied in the first place.
    public static bool Prefix(DetectiveRole __instance)
    {
        try {
            if (CheatToggles.noInterrogateCooldown && __instance != null && __instance.Player != null && __instance.Player.AmOwner)
            {
                __instance.cooldownSecondsRemaining = 0f;
                return false;
            }
        } catch { }
        return true;
    }
}

[HarmonyPatch(typeof(SpiritGuideRole), nameof(SpiritGuideRole.FixedUpdate))]
public static class SpiritGuideRole_FixedUpdate
{
    // Vanilla SpiritGuideRole.FixedUpdate throws a NullReferenceException every FixedUpdate when a
    // SpiritGuide (or its current target) disconnects during a meeting/exile - its target reference goes
    // null and the per-frame logic dereferences it, flooding the console with hundreds of bare NREs.
    // Swallow the exception so one bad frame can't spam the log; the role is only "broken" for the frames
    // where that player is already gone, so nothing useful is lost. (A finalizer returning null suppresses
    // the exception that the original method threw.)
    public static System.Exception Finalizer(System.Exception __exception) => null;
}

[HarmonyPatch(typeof(SpiritGuideRole), nameof(SpiritGuideRole.FindClosestTarget))]
public static class SpiritGuideRole_FindClosestTarget
{
    // Infinite reach: pick the closest LIVING player (the Influencer sends photos to the living) with no
    // distance limit, mirroring the other role reach patches.
    public static bool Prefix(ref PlayerControl __result)
    {
        if (!CheatToggles.spiritGuideReach) return true;

        var sorted = Utils.GetPlayersSortedByDistance();
        if (sorted == null) { __result = null; return false; }

        var local = PlayerControl.LocalPlayer;
        var playerList = sorted.Where(player => player != null && player.Data != null && !player.Data.IsDead
            && (local == null || player != local) && player.Collider != null && player.Collider.enabled).ToList();

        __result = playerList.Count > 0 ? playerList[0] : null;
        return false;
    }
}

[HarmonyPatch(typeof(PhantomRole), nameof(PhantomRole.IsValidTarget))]
public static class PhantomRole_IsValidTarget
{
    // Postfix patch of PhantomRole.IsValidTarget to allow killing while invisible
    public static void Postfix(NetworkedPlayerInfo target, ref bool __result)
    {
        if (CheatToggles.killVanished)
        {
            __result = Utils.IsValidTarget(target);
        }
    }
}

[HarmonyPatch(typeof(ImpostorRole), nameof(ImpostorRole.IsValidTarget))]
public static class ImpostorRole_IsValidTarget
{
    // Postfix patch of ImpostorRole.IsValidTarget to allow forbidden kill targets for killAnyone cheat
    // Allows killing ghosts (with seeGhosts), impostors, players in vents, etc...
    public static void Postfix(NetworkedPlayerInfo target, ref bool __result)
    {
        if (CheatToggles.killAnyone)
        {
           __result = Utils.IsValidTarget(target);
        }
    }
}

[HarmonyPatch(typeof(ImpostorRole), nameof(ImpostorRole.FindClosestTarget))]
public static class ImpostorRole_FindClosestTarget
{
    // Prefix patch of ImpostorRole.FindClosestTarget to allow for infinite kill reach
    public static bool Prefix(ImpostorRole __instance, ref PlayerControl __result)
    {
        if (!CheatToggles.killReach) return true;

        var sorted = Utils.GetPlayersSortedByDistance();
        if (sorted == null) { __result = null; return false; }

        var playerList = sorted.Where(player => player != null && player.Data != null && __instance.IsValidTarget(player.Data) && player.Collider != null && player.Collider.enabled).ToList();

        __result = playerList.Count > 0 ? playerList[0] : null;

        return false;
    }
}

[HarmonyPatch(typeof(DetectiveRole), nameof(DetectiveRole.FindClosestTarget))]
public static class DetectiveRole_FindClosestTarget
{
    // Prefix patch of DetectiveRole.FindClosestTarget to allow for infinite interrogate reach
    public static bool Prefix(DetectiveRole __instance, ref PlayerControl __result)
    {
        if (!CheatToggles.interrogateReach) return true;

        var sorted = Utils.GetPlayersSortedByDistance();
        if (sorted == null) { __result = null; return false; }

        var playerList = sorted.Where(player => player != null && player.Data != null && __instance.IsValidTarget(player.Data) && player.Collider != null && player.Collider.enabled).ToList();

        __result = playerList.Count > 0 ? playerList[0] : null;

        return false;
    }
}

[HarmonyPatch(typeof(TrackerRole), nameof(TrackerRole.FindClosestTarget))]
public static class TrackerRole_FindClosestTarget
{
    // Prefix patch of TrackerRole.FindClosestTarget to allow for infinite track reach
    public static bool Prefix(TrackerRole __instance, ref PlayerControl __result)
    {
        if (!CheatToggles.trackReach) return true;

        var sorted = Utils.GetPlayersSortedByDistance();
        if (sorted == null) { __result = null; return false; }

        var playerList = sorted.Where(player => player != null && player.Data != null && __instance.IsValidTarget(player.Data) && player.Collider != null && player.Collider.enabled).ToList();

        __result = playerList.Count > 0 ? playerList[0] : null;

        return false;
    }
}

// Guardian Angel No Protect Cooldown: zero the protect cooldown each tick (and clear the ability
// button's cooldown fill) so the Guardian Angel can protect on demand. Purely client-side and not
// host-only - GuardianAngelRole.cooldownSecondsRemaining is a local field read by the IsCoolingDown
// gate, and RpcProtectPlayer isn't cooldown-validated by the server - so it only touches our own GA
// (AmOwner). Same mechanism as the Influencer's No Message Cooldown above. Postfix runs after the
// role's own UpdateCooldown so our zero is what sticks for the frame.
[HarmonyPatch(typeof(GuardianAngelRole), nameof(GuardianAngelRole.FixedUpdate))]
public static class GuardianAngelRole_FixedUpdate_NoCooldown
{
    public static void Postfix(GuardianAngelRole __instance)
    {
        if (!CheatToggles.gaNoCooldown) return;

        try
        {
            if (__instance == null || __instance.Player == null || !__instance.Player.AmOwner) return;

            __instance.cooldownSecondsRemaining = 0f;

            var hud = HudManager.Instance;
            if (hud != null && hud.AbilityButton != null)
            {
                ((ActionButton)hud.AbilityButton).ResetCoolDown();
                ((ActionButton)hud.AbilityButton).SetCooldownFill(0f);
            }
        }
        catch { }
    }

    // True when No Protect Cooldown is on and the GA's current target still has a shield up.
    //
    // Why this matters: every protect starts its OWN expiry timer on the target (TurnOnProtection runs a
    // Wait(ProtectionDuration) -> RemoveProtection coroutine on every client, host included), and nothing
    // cancels an earlier timer when a new protect lands. Vanilla never hits this because the protect
    // cooldown is longer than the shield, but with no cooldown, re-protecting a shielded player leaves the
    // OLD timer pending - it fires later and strips the NEW shield early on the host, so the impostor's
    // kill goes through even though the button "worked". Only re-shielding once the current shield is gone
    // avoids stacking those stale timers. (Not a host check: the host's CheckProtect doesn't validate the
    // cooldown at all, so this works as a non-host.)
    public static bool TargetStillShielded(GuardianAngelRole ga)
    {
        if (!CheatToggles.gaNoCooldown || ga == null) return false;
        var target = ga.currentTarget;
        return target != null && target.protectedByGuardianId != -1;
    }
}

[HarmonyPatch(typeof(GuardianAngelRole), nameof(GuardianAngelRole.UseAbility))]
public static class GuardianAngelRole_UseAbility_NoStacking
{
    public static bool Prefix(GuardianAngelRole __instance)
    {
        try { return !GuardianAngelRole_FixedUpdate_NoCooldown.TargetStillShielded(__instance); }
        catch { return true; }
    }
}

[HarmonyPatch(typeof(GuardianAngelRole), nameof(GuardianAngelRole.SetPlayerTarget))]
public static class GuardianAngelRole_SetPlayerTarget_NoStacking
{
    // Grey the protect button out while the target is still shielded, so it's clear why pressing does nothing.
    public static void Postfix(GuardianAngelRole __instance)
    {
        try
        {
            if (__instance == null || __instance.Player == null || !__instance.Player.AmOwner) return;
            if (!GuardianAngelRole_FixedUpdate_NoCooldown.TargetStillShielded(__instance)) return;

            var hud = HudManager.Instance;
            if (hud != null && hud.AbilityButton != null) ((ActionButton)hud.AbilityButton).SetDisabled();
        }
        catch { }
    }
}

[HarmonyPatch(typeof(GuardianAngelRole), nameof(GuardianAngelRole.FindClosestTarget))]
public static class GuardianAngelRole_FindClosestTarget
{
    // Prefix patch of GuardianAngelRole.FindClosestTarget for two Guardian Angel settings:
    //   Infinite Protection Range: choose the closest living player with no distance limit (like the
    //     other role "reach" patches; GuardianAngelRole exposes no range value of its own).
    //   Ignore Impostors: skip impostor-role players when picking who to protect.
    // (GuardianAngelRole has no IsValidTarget of its own, so we validate targets ourselves: living,
    // not the local player, with an active collider.)
    public static bool Prefix(GuardianAngelRole __instance, ref PlayerControl __result)
    {
        if (!CheatToggles.gaInfiniteRange && !CheatToggles.gaIgnoreImpostors) return true;

        var sorted = Utils.GetPlayersSortedByDistance();
        if (sorted == null) { __result = null; return false; }

        var local = PlayerControl.LocalPlayer;

        // Ignore Impostors on its own must keep the role's normal reach - only Infinite Protection Range
        // removes the distance limit.
        float maxDistance = float.MaxValue;
        if (!CheatToggles.gaInfiniteRange && __instance != null && local != null)
        {
            try { maxDistance = __instance.GetAbilityDistance(); } catch { }
        }

        var playerList = sorted.Where(player =>
            player != null && player.Data != null && !player.Data.IsDead &&
            (local == null || player != local) &&
            player.Collider != null && player.Collider.enabled &&
            (maxDistance == float.MaxValue || Utils.GetDistanceBetween(local, player) <= maxDistance) &&
            (!CheatToggles.gaIgnoreImpostors || player.Data.Role == null || !player.Data.Role.IsImpostor)).ToList();

        __result = playerList.Count > 0 ? playerList[0] : null;

        return false;
    }
}
