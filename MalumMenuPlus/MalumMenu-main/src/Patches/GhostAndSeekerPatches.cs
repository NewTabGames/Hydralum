using System;
using HarmonyLib;

namespace MalumMenu;

// Bypass Comms Sabotage: role abilities are blocked while this says comms are down. Only our own role is changed.
[HarmonyPatch(typeof(RoleBehaviour), nameof(RoleBehaviour.CommsSabotaged), MethodType.Getter)]
public static class RoleBehaviour_CommsSabotaged_Bypass
{
    public static void Postfix(RoleBehaviour __instance, ref bool __result)
    {
        if (!__result || !CheatToggles.bypassComms) return;
        if (__instance != null && __instance.Player != null && __instance.Player.AmOwner) __result = false;
    }
}

// Fix Sabotages While Dead: sabotage panels are marked "ignore ghosts". The mark is lifted only for our own check and
// put back after. Ghosts can still only use a panel they have a task for, so nothing else opens up.
[HarmonyPatch(typeof(Console), nameof(Console.CanUse))]
public static class Console_CanUse_GhostFixSabotage
{
    public static void Prefix(Console __instance, NetworkedPlayerInfo pc, out bool __state)
    {
        __state = false;
        if (!CheatToggles.ghostFixSabotage || __instance == null || !__instance.GhostsIgnored) return;
        if (pc == null || !pc.IsDead || pc.Object == null || !pc.Object.AmOwner) return;
        __instance.GhostsIgnored = false;
        __state = true;
    }

    public static void Postfix(Console __instance, bool __state)
    {
        if (__state) __instance.GhostsIgnored = true;
    }
}

// Vote While Dead (host): the vote buttons and Confirm all stop if we're dead, so each one sees us as alive just while
// it runs. The host also drops votes from a card marked dead, so our own card is unmarked while our vote is recorded.
// Only the host's copy of the votes counts, which is why this does nothing for a non-host.
public static class VoteWhileDead
{
    public static bool Confirming;

    public static bool Active => CheatToggles.voteWhileDead && Utils.isHost && !MalumMenu.isPanicked;

    // Returns true if we were dead and are now shown as alive; pass that to End.
    public static bool Begin()
    {
        if (!Active) return false;
        var data = PlayerControl.LocalPlayer != null ? PlayerControl.LocalPlayer.Data : null;
        if (data == null || !data.IsDead) return false;
        data.IsDead = false;
        return true;
    }

    public static void End(bool began)
    {
        if (!began) return;
        var data = PlayerControl.LocalPlayer != null ? PlayerControl.LocalPlayer.Data : null;
        if (data != null) data.IsDead = true;
    }

    public static PlayerVoteArea OwnCard(MeetingHud hud)
    {
        if (hud == null || hud.playerStates == null || PlayerControl.LocalPlayer == null) return null;
        foreach (var card in hud.playerStates)
        {
            if (card != null && PlayerVoteAreaHelper.GetPlayerId(card) == PlayerControl.LocalPlayer.PlayerId) return card;
        }
        return null;
    }
}

[HarmonyPatch(typeof(PlayerVoteArea), nameof(PlayerVoteArea.CanBeHighlighted))]
public static class PlayerVoteArea_CanBeHighlighted_VoteWhileDead
{
    public static void Prefix(out bool __state) => __state = VoteWhileDead.Begin();
    public static void Postfix(bool __state) => VoteWhileDead.End(__state);
}

[HarmonyPatch(typeof(PlayerVoteArea), nameof(PlayerVoteArea.Select))]
public static class PlayerVoteArea_Select_VoteWhileDead
{
    public static void Prefix(out bool __state) => __state = VoteWhileDead.Begin();
    public static void Postfix(bool __state) => VoteWhileDead.End(__state);
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Confirm))]
public static class MeetingHud_Confirm_VoteWhileDead
{
    public static void Prefix(out bool __state)
    {
        __state = VoteWhileDead.Begin();
        VoteWhileDead.Confirming = __state;
    }

    public static void Postfix(bool __state)
    {
        VoteWhileDead.Confirming = false;
        VoteWhileDead.End(__state);
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.CastVote))]
public static class MeetingHud_CastVote_VoteWhileDead
{
    public static void Prefix(MeetingHud __instance, out PlayerVoteArea __state)
    {
        __state = null;
        if (!VoteWhileDead.Confirming) return;

        // Our vote can end the meeting from inside this call, so we have to be dead again before it runs.
        VoteWhileDead.Confirming = false;
        VoteWhileDead.End(true);

        var card = VoteWhileDead.OwnCard(__instance);
        if (card == null || !card.AmDead) return;
        card.AmDead = false;
        __state = card;
    }

    public static void Postfix(PlayerVoteArea __state)
    {
        if (__state != null) __state.AmDead = true;
    }
}

// Keeps the Skip Vote button and the normal (not cracked) screen, which the game swaps out once you're dead.
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.SetForegroundForDead))]
public static class MeetingHud_SetForegroundForDead_VoteWhileDead
{
    public static bool Prefix() => !VoteWhileDead.Active;
}

// Always Show Seeker Map: the game only allows it in the final countdown, or never, depending on the lobby settings.
[HarmonyPatch(typeof(LogicGameFlowHnS), nameof(LogicGameFlowHnS.SeekerAdminMapEnabled))]
public static class LogicGameFlowHnS_SeekerAdminMapEnabled_Always
{
    public static void Postfix(PlayerControl __0, ref bool __result)
    {
        if (__result || !CheatToggles.seekerMap || !Utils.isSeeker) return;
        if (__0 != null && __0.AmOwner && !__0.inVent) __result = true;
    }
}

// Always Show Alert Pings: the pings normally start with the final countdown. This starts the same ping loop early, and
// stops it again if the toggle is turned off before the countdown.
[HarmonyPatch(typeof(LogicPingsHnS), nameof(LogicPingsHnS.FixedUpdate))]
public static class LogicPingsHnS_FixedUpdate_Always
{
    private static bool _startedEarly;

    public static void Postfix(LogicPingsHnS __instance)
    {
        try
        {
            if (__instance == null || __instance.Manager == null) return;

            if (CheatToggles.seekerPings && Utils.isSeeker && Utils.isInGame)
            {
                if (__instance.seekerPingCoroutine != null) return;
                __instance.seekerPingCoroutine = __instance.Manager.StartCoroutine(__instance.SeekerPing());
                _startedEarly = true;
            }
            else if (_startedEarly)
            {
                _startedEarly = false;
                if (__instance.seekerPingCoroutine == null) return;
                __instance.Manager.StopCoroutine(__instance.seekerPingCoroutine);
                __instance.seekerPingCoroutine = null; // the game starts it again itself if the countdown is on
                __instance.SetPingsInactive();
            }
        }
        catch (Exception ex)
        {
            _startedEarly = false;
            MalumMenu.Log.LogWarning($"Always Show Alert Pings: {ex.Message}");
        }
    }
}
