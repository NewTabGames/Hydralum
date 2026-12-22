using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MalumMenu;

// Auto Body Location (Roles > Detective): remembers where every player died and, when you're the Detective and
// open a new notes page for a victim, fills in the room they died in.
public static class DetectiveBodyLocationTracker
{
    private static readonly Dictionary<byte, Vector2> DeathPositions = new();

    public static void RecordDeath(PlayerControl victim)
    {
        if (victim == null || victim.Data == null || !victim.Data.IsDead) return;

        DeathPositions[victim.PlayerId] = victim.GetTruePosition();
    }

    public static void Clear()
    {
        DeathPositions.Clear();
    }

    public static void ApplyToNewNotesPage(DetectiveNotesMinigame notes, DetectiveRole detective, NetworkedPlayerInfo victim)
    {
        if (!CheatToggles.autoDetectiveLocation || notes == null || detective == null || victim == null) return;

        if (detective.Player == null || !detective.Player.AmOwner ||
            !DeathPositions.TryGetValue(victim.PlayerId, out var deathPosition))
        {
            return;
        }

        var room = Utils.GetNamedRoomNearPosition(deathPosition);
        var roomName = room != null ? Utils.GetRoomDisplayName(room.RoomId) : null;

        if (roomName == null && DetectiveLocationsController.Instance != null)
        {
            roomName = Utils.GetRoomDisplayName(DetectiveLocationsController.Instance.DefaultLocation);
        }

        if (roomName == null) return;

        var preposition = StringNames.DetectiveNotesPrepositionBy;
        var prepositionText = TranslationController.Instance.GetString(preposition, Il2CppSystem.Array.Empty<Il2CppSystem.Object>());

        var pageInfo = FindPageInfo(detective, victim);
        if (pageInfo != null)
        {
            pageInfo.SetLocation(roomName);
            pageInfo.SetPreposition(preposition);
        }

        if (notes.victimLocation != null) notes.victimLocation.text = roomName;
        if (notes.victimPreposition != null) notes.victimPreposition.text = prepositionText;
    }

    private static DetectiveNotesPageInfo FindPageInfo(DetectiveRole detective, NetworkedPlayerInfo victim)
    {
        if (detective.notesPageInfos == null) return null;

        for (var i = detective.notesPageInfos.Count - 1; i >= 0; i--)
        {
            var pageInfo = detective.notesPageInfos[i];
            if (pageInfo != null && pageInfo.victimPlayer != null && pageInfo.victimPlayer.PlayerId == victim.PlayerId)
            {
                return pageInfo;
            }
        }

        return null;
    }
}

[HarmonyPatch(typeof(DetectiveNotesMinigame), nameof(DetectiveNotesMinigame.GenerateNewPage))]
public static class DetectiveNotesMinigame_GenerateNewPage
{
    public static void Postfix(DetectiveNotesMinigame __instance, DetectiveRole detective, NetworkedPlayerInfo victimPlayer)
    {
        try { DetectiveBodyLocationTracker.ApplyToNewNotesPage(__instance, detective, victimPlayer); } catch { }
    }
}

// Every kill (on every client) records where the victim died.
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.MurderPlayer))]
public static class DetectiveBodyLocation_MurderPlayer
{
    public static void Postfix(PlayerControl target)
    {
        try { DetectiveBodyLocationTracker.RecordDeath(target); } catch { }
    }
}

// A new game starts with no deaths.
[HarmonyPatch(typeof(IntroCutscene), "CoBegin")]
public static class DetectiveBodyLocation_GameStart
{
    public static void Prefix()
    {
        DetectiveBodyLocationTracker.Clear();
    }
}
