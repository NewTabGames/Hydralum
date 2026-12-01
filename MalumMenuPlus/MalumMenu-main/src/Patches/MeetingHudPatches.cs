using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using Object = UnityEngine.Object;

namespace MalumMenu;

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
public static class MeetingHud_Start
{
    public static void Postfix()
    {
        MeetingHud_Update.votedPlayers.Clear();
        // A fresh meeting hud starting means the server now has a meeting running (used by Open Meeting).
        MalumCheats.isServerInMeeting = true;
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy))]
public static class MeetingHud_OnDestroy
{
    public static void Postfix()
    {
        MeetingHud_Update.votedPlayers.Clear();
        // The real meeting hud being destroyed means the meeting is fully over (used by Open Meeting).
        MalumCheats.NotifyMeetingEnded();
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update))]
public static class MeetingHud_Update
{
    public static List<int> votedPlayers = new List<int>();

    // Event-driven realtime votes (replaces the old per-frame Update prefix that rescanned every player and
    // re-enabled every vote sprite each frame). Called only when vote state actually changes - MeetingHud.CastVote
    // (host) and MeetingHud.Deserialize (non-host) - and bloops each NEWLY-voted player exactly once (votedPlayers
    // dedupes). A single BloopAVoteIcon persists for the rest of the meeting, so no per-frame re-enable is needed.
    public static void ScanAndBloopVotes(MeetingHud __instance)
    {
        if (!CheatToggles.revealVotes) return; // Only process when revealVotes is active

        try
        {
            if (__instance == null || __instance.playerStates == null || __instance.resultsStartedAt > 0f) return;

            // When the meeting is hidden via Close Meeting the hud GameObject is inactive, so blooping a vote icon
            // now would instantiate it unpositioned / un-animated and it'd show up misplaced when the meeting is
            // re-opened. Skip while hidden; OpenMeetingCheat re-runs this once the hud is active again, so any
            // votes cast while you were outside the meeting get blooped at the correct positions on reopen.
            if (!__instance.isActiveAndEnabled) return;

            foreach (var playerVoteArea in __instance.playerStates)
            {
                if (!playerVoteArea) continue;

                byte targetId = PlayerVoteAreaHelper.GetPlayerId(playerVoteArea);
                int votedFor = PlayerVoteAreaHelper.GetVotedFor(playerVoteArea);

                var playerData = GameData.Instance?.GetPlayerById(targetId);

                if (playerData != null && !playerData.Disconnected && votedFor != PlayerVoteAreaHelper.HasNotVoted && votedFor != PlayerVoteAreaHelper.MissedVote && votedFor != PlayerVoteAreaHelper.DeadVote && !votedPlayers.Contains(targetId))
                {
                    votedPlayers.Add(targetId);

                    bool bloopedOnPlayer = false;
                    if (votedFor != PlayerVoteAreaHelper.SkippedVote && votedFor != 253)
                    {
                        foreach (var votedForArea in __instance.playerStates)
                        {
                            if (votedForArea != null && PlayerVoteAreaHelper.GetPlayerId(votedForArea) == votedFor)
                            {
                                __instance.BloopAVoteIcon(playerData, 0, votedForArea.transform);
                                bloopedOnPlayer = true;
                                break;
                            }
                        }
                    }

                    if (!bloopedOnPlayer && __instance.SkippedVoting != null)
                    {
                        __instance.SkippedVoting.SetActive(true);
                        __instance.BloopAVoteIcon(playerData, 0, __instance.SkippedVoting.transform);
                    }
                }
            }
        }
        catch { }
    }

    public static void Postfix(MeetingHud __instance)
    {
        try
        {
            MalumESP.MeetingNametags(__instance);

            // Bugfix: NoClip staying active if meeting is called whilst climbing ladder
            if (PlayerControl.LocalPlayer)
            {
                PlayerControl.LocalPlayer.onLadder = false;
            }
        }
        catch { }
    }
}

// Event-driven realtime votes: bloop a voter's icon the moment their vote registers, instead of the old
// per-frame rescan. The host applies votes via MeetingHud.CastVote; non-hosts receive them via the serialized
// MeetingHud state (Deserialize). Both just re-run the deduped scan, which only bloops what's new.
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.CastVote))]
public static class MeetingHud_CastVote
{
    public static void Postfix(MeetingHud __instance)
    {
        MeetingHud_Update.ScanAndBloopVotes(__instance);
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Deserialize))]
public static class MeetingHud_Deserialize
{
    public static void Postfix(MeetingHud __instance)
    {
        MeetingHud_Update.ScanAndBloopVotes(__instance);
    }
}

[HarmonyPatch]
public static class MatchInfoGuide_Update
{
    public static System.Reflection.MethodBase TargetMethod()
    {
        return AccessTools.Method("MatchInfoGuide:Update");
    }

    public static void Postfix(object __instance)
    {
        try
        {
            if (__instance == null) return;

            // Allow closing via Escape key (prevents softlocks if opened during meetings or gameplay)
            if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.Escape))
            {
                var closeMethod = __instance.GetType().GetMethod("Close");
                closeMethod?.Invoke(__instance, null);
            }
        }
        catch { }
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.PopulateResults))]
public static class MeetingHud_PopulateResults
{
    // Prefix patch of MeetingHud.PopulateResults to clear all vote icons before repopulating them for final results
    public static void Prefix(MeetingHud __instance)
    {
        try
        {
            if (__instance == null) return;

            if (__instance.playerStates != null)
            {
                foreach (var votedForArea in __instance.playerStates)
                {
                    if (!votedForArea) continue;

                    var voteSpreader = votedForArea.transform.GetComponent<VoteSpreader>();
                    if (!voteSpreader || voteSpreader.Votes == null) continue;

                    var length = voteSpreader.Votes.Count;
                    if (length == 0) continue;

                    foreach (var spriteRenderer in voteSpreader.Votes)
                    {
                        if (spriteRenderer != null) Object.DestroyImmediate(spriteRenderer);
                    }

                    voteSpreader.Votes.Clear();
                }
            }

            if (__instance.SkippedVoting != null)
            {
                var voteSpreader = __instance.SkippedVoting.transform.GetComponent<VoteSpreader>();
                if (voteSpreader != null && voteSpreader.Votes != null)
                {
                    foreach (var spriteRenderer in voteSpreader.Votes)
                    {
                        if (spriteRenderer != null) Object.DestroyImmediate(spriteRenderer);
                    }

                    voteSpreader.Votes.Clear();
                }
            }

            MeetingHud_Update.votedPlayers.Clear();
        }
        catch { }
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.CheckForEndVoting))]
public static class MeetingHud_CheckForEndVoting
{
    // Prefix patch of MeetingHud.CheckForEndVoting to make the local player immune to being voted out
    public static bool Prefix(MeetingHud __instance)
    {
        if (!CheatToggles.voteImmune) return true; // We don't need to check whether we are host because this method only runs on the host's side

        try
        {
            if (__instance == null || __instance.playerStates == null || !__instance.playerStates.All(ps => ps != null && (ps.AmDead || ps.DidVote))) return true;

            var max = __instance.CalculateVotes().MaxPair(out var tie);
            var allPlayers = GameData.Instance?.AllPlayers?.ToArray();
            var exiled = allPlayers?.FirstOrDefault(v => !tie && v.PlayerId == max.Key);

            bool wasOverruled = false;
            ushort overruleNonce = 0;

            try
            {
                var tryOverruleMethod = typeof(MeetingHud).GetMethod("TryGetWinningOverrule");
                if (tryOverruleMethod != null)
                {
                    object[] overruleArgs = new object[3];
                    var hasWinningOverrule = (bool)tryOverruleMethod.Invoke(__instance, overruleArgs);
                    if (hasWinningOverrule && overruleArgs[0] != null)
                    {
                        wasOverruled = true;
                        var judgeOverrule = overruleArgs[0];
                        var p1 = overruleArgs[1] as NetworkedPlayerInfo;
                        var p2 = overruleArgs[2] as NetworkedPlayerInfo;

                        var nonceProp = judgeOverrule.GetType().GetProperty("OverruleNonce");
                        if (nonceProp != null)
                        {
                            var nVal = nonceProp.GetValue(judgeOverrule);
                            if (nVal is ushort us) overruleNonce = us;
                        }

                        if (p2 != null && p2.Role != null && p2.Role.TeamType == RoleTeamTypes.Impostor)
                        {
                            var ovProp = judgeOverrule.GetType().GetProperty("OverruledPlayerId");
                            if (ovProp != null)
                            {
                                var ovVal = ovProp.GetValue(judgeOverrule);
                                if (ovVal is byte bId) exiled = GameData.Instance?.GetPlayerById(bId);
                            }
                        }
                        else
                        {
                            exiled = p1;
                        }
                    }
                }
            }
            catch { }

            // This is the only change from the original method - make sure local player is not exiled
            if (exiled != null && PlayerControl.LocalPlayer != null && exiled == PlayerControl.LocalPlayer.Data)
            {
                exiled = null;
            }

            var states = new MeetingHud.VoterState[__instance.playerStates.Length];

            for (var index = 0; index < __instance.playerStates.Length; ++index)
            {
                var playerState = __instance.playerStates[index];
                if (playerState != null)
                {
                    states[index] = new MeetingHud.VoterState
                    {
                        VoterId = PlayerVoteAreaHelper.GetPlayerId(playerState),
                        VotedForId = (byte)PlayerVoteAreaHelper.GetVotedFor(playerState)
                    };
                }
            }

            var rpcMethod = typeof(MeetingHud).GetMethod(nameof(MeetingHud.RpcVotingComplete));
            if (rpcMethod != null)
            {
                var pars = rpcMethod.GetParameters();
                if (pars.Length >= 5)
                {
                    rpcMethod.Invoke(__instance, new object[] { states, exiled, tie, wasOverruled, overruleNonce });
                }
                else
                {
                    rpcMethod.Invoke(__instance, new object[] { states, exiled, tie });
                }
            }

            return false;
        }
        catch
        {
            return true;
        }
    }
}

// Vanilla MeetingHud.MarkPlayerAsHasVoted throws a NullReferenceException when a vote RPC arrives for a
// player whose vote area / state is already gone (e.g. they disconnected mid-meeting). Routed through
// PlayerControl.HandleRpc, this surfaces as a bare NRE on every such RPC and floods the console. Swallow it:
// the vote for a now-absent player can't be marked anyway, so nothing useful is lost. (A finalizer returning
// null suppresses the exception the original method threw.)
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.MarkPlayerAsHasVoted))]
public static class MeetingHud_MarkPlayerAsHasVoted
{
    public static Exception Finalizer(Exception __exception) => null;
}
