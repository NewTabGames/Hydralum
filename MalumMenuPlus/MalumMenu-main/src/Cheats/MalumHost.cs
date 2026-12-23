using System.Collections;
using AmongUs.GameOptions;
using BepInEx.Unity.IL2CPP.Utils;
using Hazel;
using InnerNet;
using UnityEngine;

namespace MalumMenu;

// Host-authoritative one-shot actions.
// Called directly from HostOnlyTab buttons (no persisted toggle needed).
public static class MalumHost
{
    // These powers are only honoured from the host (or a freeplay session, where you are effectively
    // the host). Running them as a non-host either does nothing or gets you kicked by the anticheat.
    private static bool IsHostLike => Utils.isHost || Utils.isFreePlay;

    private static void Notify(string message)
    {
        try { HudManager.Instance.Notifier.AddDisconnectMessage(message); } catch { }
    }

    // ---- Game end -------------------------------------------------------------------------------

    private static void ForceVictory(GameOverReason reason)
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to force a victory");
            return;
        }

        if (!Utils.isShip)
        {
            Notify("A game must be in progress to force a victory");
            return;
        }

        // The Level loop holding the game open would immediately veto the end criteria, so clear it first.
        MalumLevelLoop.blockGameEnd = false;

        GameManager.Instance.RpcEndGame(reason, false);
    }

    public static void ForceCrewmateVictory()
    {
        ForceVictory(GameOverReason.CrewmatesByTask);
    }

    public static void ForceImpostorVictory()
    {
        ForceVictory(GameOverReason.ImpostorsByKill);
    }

    // ---- Shapeshift controls --------------------------------------------------------------------

    public static void ShapeshiftAllIntoMe()
    {
        StartShapeshiftAll(PlayerControl.LocalPlayer);
    }

    public static void ShapeshiftAllIntoRandom()
    {
        var target = MalumTroll.GetRandomPlayer();
        if (target != null) StartShapeshiftAll(target);
    }

    private static void StartShapeshiftAll(PlayerControl target)
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to shapeshift players");
            return;
        }

        if (!Utils.isShip || target == null) return;

        AmongUsClient.Instance.StartCoroutine(ShapeshiftAllRoutine(target));
    }

    // Shapeshift every player into the target, one at a time with a small gap. RpcShapeshift can fire
    // a lot of reliable messages at once, so the delay avoids a self-kick from flooding the host link.
    // Note: in vanilla server-authoritative lobbies the anticheat may reject shapeshifting a non-
    // shapeshifter (Hydra warns of the same); this is intended for the host of a private/local lobby.
    private static IEnumerator ShapeshiftAllRoutine(PlayerControl target)
    {
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player == null || player == target) continue;
            if (player.shapeshiftTargetPlayerId == target.PlayerId) continue;

            try { player.RpcShapeshift(target, true); } catch { }

            yield return new WaitForSeconds(0.05f);
        }
    }

    public static void RevertAllShapeshifts()
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to revert shapeshifts");
            return;
        }

        if (!Utils.isShip) return;

        AmongUsClient.Instance.StartCoroutine(RevertAllShapeshiftsRoutine());
    }

    // Shapeshifting a player into themselves reverts their disguise (same trick Hydra uses).
    private static IEnumerator RevertAllShapeshiftsRoutine()
    {
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player == null || player.shapeshiftTargetPlayerId == -1) continue;

            try { player.RpcShapeshift(player, true); } catch { }

            yield return new WaitForSeconds(0.05f);
        }
    }

    // ---- Map spawner ----------------------------------------------------------------------------

    public static void SpawnMap(byte mapId)
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to spawn a map");
            return;
        }

        if (mapId >= AmongUsClient.Instance.ShipPrefabs.Count)
        {
            Notify("That map is not available");
            return;
        }

        AmongUsClient.Instance.StartCoroutine(SpawnMapRoutine(mapId));
    }

    private static IEnumerator SpawnMapRoutine(byte mapId)
    {
        // Instantiate the map prefab asynchronously, then spawn it over the network as the host.
        // Hydra creates a raw spawn message; in 2026.6.5 CreateSpawnMessage is gone, so we use the
        // InnerNetClient.Spawn helper (inherited by AmongUsClient) instead.
        var handle = AmongUsClient.Instance.ShipPrefabs[mapId].InstantiateAsync(null, false);

        while (!handle.IsDone) yield return null;

        var ship = handle.Result.GetComponent<ShipStatus>();
        if (ship == null) yield break;

        AmongUsClient.Instance.Spawn(ship, -2, SpawnFlags.None);

        Notify($"Spawned {(MapNames)mapId}");
    }

    public static void DespawnMap()
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to despawn the map");
            return;
        }

        if (ShipStatus.Instance != null)
        {
            ShipStatus.Instance.Despawn();
            Notify("Despawned the current map");
        }
        else
        {
            Notify("The map is already despawned");
        }
    }

    public static void SpawnLobby()
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to spawn the lobby");
            return;
        }

        // Find the LobbyBehaviour prefab among the non-addressable spawnables (matching by component
        // type is version-robust - no need for the SpawnType enum value).
        InnerNetObject prefab = null;
        foreach (var obj in AmongUsClient.Instance.NonAddressableSpawnableObjects)
        {
            if (obj != null && obj.TryCast<LobbyBehaviour>() != null)
            {
                prefab = obj;
                break;
            }
        }

        if (prefab == null)
        {
            Notify("Could not find the lobby prefab");
            return;
        }

        var lobby = Object.Instantiate(prefab).Cast<LobbyBehaviour>();
        AmongUsClient.Instance.Spawn(lobby, -2, SpawnFlags.None);

        Notify("Spawned a new lobby");
    }

    public static void DespawnLobby()
    {
        if (!IsHostLike)
        {
            Notify("You must be the host to despawn the lobby");
            return;
        }

        if (LobbyBehaviour.Instance != null)
        {
            LobbyBehaviour.Instance.Despawn();
            Notify("Despawned the lobby");
        }
        else
        {
            Notify("The lobby is already despawned");
        }
    }

    // ---- Assign roles for next round ------------------------------------------------------------

    // The role you get assigned at the start of the next round (see the AssignRolesFromList patch).
    // Mirrors Hydra's role list; kept here so the UI slider and the patch share one source of truth.
    public static readonly RoleTypes[] AssignableRoles =
    {
        RoleTypes.Crewmate,
        RoleTypes.Impostor,
        RoleTypes.Scientist,
        RoleTypes.Engineer,
        RoleTypes.GuardianAngel,
        RoleTypes.Shapeshifter,
        RoleTypes.Noisemaker,
        RoleTypes.Phantom,
        RoleTypes.Tracker,
        RoleTypes.Detective,
        RoleTypes.Viper,
        (RoleTypes)19,
        (RoleTypes)21, // SpiritGuide (aka Influencer) - crewmate ghost role added in the 2026-09 update; not named in the pinned GameLibs yet
        RoleTypes.CrewmateGhost,
        RoleTypes.ImpostorGhost
    };
}
