using System.Collections.Generic;
using AmongUs.GameOptions;
using HarmonyLib;

namespace MalumMenu;

// Role Assign in Hide and Seek (host). RoleManager.SelectRoles gives out the seeker first and then makes everyone else
// an Engineer, one RpcSetRole per player, and a player's first role is the one that sticks. So the role is swapped as
// each one goes out:
//   - Anyone picked as Seeker: exactly those players are seekers, instead of the game's own choice.
//   - Only Hiders picked: the game's seeker stays, unless it's one of them, then a random other player takes over.
public static class SeekerAssign
{
    private static readonly System.Random _random = new();
    private static readonly HashSet<byte> _seekers = new();
    private static List<PlayerControl> _players = new();
    private static bool _active;
    private static bool _seekersPicked;

    public static void Begin()
    {
        _seekers.Clear();
        _active = Utils.isHost && Utils.isHideNSeek && MalumRoleAssign.CountChosenHns() > 0;
        if (!_active) return;

        _players = MalumRoleAssign.CollectPlayers();
        foreach (var player in _players)
        {
            // Someone has to hide, or the game ends right away
            if (_seekers.Count >= _players.Count - 1) break;
            if (MalumRoleAssign.GetChosenHns(player.PlayerId) == true) _seekers.Add(player.PlayerId);
        }

        _seekersPicked = _seekers.Count > 0;
        if (_seekersPicked) MalumMenu.Log?.LogInfo($"[RoleAssign] {_seekers.Count} picked seeker(s).");
    }

    public static void End() => _active = false;

    public static void OnSetRole(PlayerControl player, ref RoleTypes role)
    {
        if (!_active || player == null) return;

        if (_seekers.Contains(player.PlayerId))
        {
            role = RoleTypes.Impostor;
            return;
        }
        if (!MalumRoleAssign.IsImpostorRole(role)) return;

        // The game chose this player as the seeker
        if (_seekersPicked)
        {
            role = RoleTypes.Engineer;
        }
        else if (MalumRoleAssign.GetChosenHns(player.PlayerId) == false)
        {
            var others = _players.FindAll(p => p != null && !_seekers.Contains(p.PlayerId) && MalumRoleAssign.GetChosenHns(p.PlayerId) != false);
            if (others.Count == 0) return; // everyone is picked as a Hider, but someone has to seek

            _seekers.Add(others[_random.Next(others.Count)].PlayerId);
            role = RoleTypes.Engineer;
        }
    }
}

[HarmonyPatch(typeof(RoleManager), nameof(RoleManager.SelectRoles))]
public static class RoleManager_SelectRoles_SeekerAssign
{
    public static void Prefix() => SeekerAssign.Begin();
    public static void Postfix() => SeekerAssign.End();
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetRole))]
public static class PlayerControl_RpcSetRole_SeekerAssign
{
    public static void Prefix(PlayerControl __instance, ref RoleTypes roleType) => SeekerAssign.OnSetRole(__instance, ref roleType);
}
