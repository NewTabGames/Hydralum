using HarmonyLib;
using UnityEngine;

namespace MalumMenu;

public static class MalumColorSniper
{
    private static float _checkTimer = 0f;
    private static bool _claiming;

    public static void SetTargetColor(byte targetColor)
    {
        byte clamped = (byte)Mathf.Clamp(targetColor, 0, 17);
        CheatToggles.colorSniperTargetColor = clamped;
        if (MalumMenu.colorSniperTargetColor != null)
        {
            MalumMenu.colorSniperTargetColor.Value = clamped;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        CheatToggles.colorSniper = enabled;
        if (MalumMenu.colorSniperEnabled != null)
        {
            MalumMenu.colorSniperEnabled.Value = enabled;
        }
    }

    public static void Update()
    {
        if (!CheatToggles.colorSniper) return;

        _checkTimer += Time.deltaTime;
        if (_checkTimer >= 0.25f)
        {
            _checkTimer = 0f;
            TrySnipeColor();
        }
    }

    public static void TrySnipeColor()
    {
        if (_claiming || !CheatToggles.colorSniper) return;
        // "Lobby Only" mode: don't grab the color mid-game (which shows two of the same color); wait until
        // the round ends and we're back in the lobby, then take it.
        if (CheatToggles.colorSniperLobbyOnly && !Utils.isLobby) return;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;
        if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmConnected) return;

        var localData = PlayerControl.LocalPlayer.Data;
        if (localData.DefaultOutfit == null) return;

        byte target = CheatToggles.colorSniperTargetColor;

        // If we already have the target color, nothing to do
        if (localData.DefaultOutfit.ColorId == target) return;

        if (IsTaken(target)) return;

        // The color is free, immediately claim it. As host the game answers inside this same call, which can set off the
        // RpcSetColor patch below again, so it must not ask a second time from there.
        _claiming = true;
        try
        {
            PlayerControl.LocalPlayer.CmdCheckColor(target);
        }
        finally
        {
            _claiming = false;
        }
    }

    // Decided like PlayerControl.CheckColor does it: by the player data, which also has players without a character
    // (someone who dropped while joining). Otherwise a color that looks free here gets us a different one.
    private static bool IsTaken(byte color)
    {
        if (GameData.Instance == null) return true;     // leaving the lobby
        var players = GameData.Instance.AllPlayers;
        if (players == null) return true;

        byte me = PlayerControl.LocalPlayer.PlayerId;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || p.Disconnected || p.PlayerId == me || p.DefaultOutfit == null) continue;
            if (p.DefaultOutfit.ColorId == color) return true;
        }
        return false;
    }
}

// Harmony patch: Whenever any player's color changes, check if our target color was freed
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcSetColor))]
public static class PlayerControl_RpcSetColor_SniperPatch
{
    public static void Postfix()
    {
        MalumColorSniper.TrySnipeColor();
    }
}

// Harmony patch: Whenever a player leaves the lobby, check if our target color was freed
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.OnDestroy))]
public static class PlayerControl_OnDestroy_SniperPatch
{
    public static void Postfix()
    {
        MalumColorSniper.TrySnipeColor();
    }
}
