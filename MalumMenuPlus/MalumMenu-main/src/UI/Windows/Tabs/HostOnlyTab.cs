using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;

namespace MalumMenu;

public class HostOnlyTab : ITab
{
    public string name => "Host";

    public void Draw()
    {
        var players = MalumRoleAssign.CollectPlayers();

        GUILayout.Label("All the other host features were moved to Hydra's Host tab (a few are in its Roles, Players and Troll tabs).", GUIStylePreset.Hint);

        GUILayout.Space(10);

        DrawLobby();

        GUILayout.Space(15);

        DrawRoleAssignControls(players);

        GUILayout.Space(8);

        DrawRoleAssignPlayerList(players);
    }

    private void DrawLobby()
    {
        GUILayout.Label("Lobby", GUIStylePreset.TabSubtitle);

        GUILayout.BeginHorizontal();

        // Opens the Host Lobby Settings window (No Options Limits is toggled inside it)
        CheatToggles.showHostSettings = GUILayout.Toggle(CheatToggles.showHostSettings, " Host Lobby Settings", GUILayout.Width(210f));

        CheatToggles.showProtectMenu = GUILayout.Toggle(CheatToggles.showProtectMenu, " Show Protect Menu", GUILayout.Width(210f));

        GUILayout.EndHorizontal();
    }

    // ---- Role Assign ------------------------------------------------------------------------------
    // Pick each player's role before the match; everyone left on Random is filled in normally. The
    // assignment runs in RoleManager.SelectRoles as host (see MalumRoleAssign / RoleAssignPatches).

    private void DrawRoleAssignControls(List<PlayerControl> players)
    {
        GUILayout.BeginHorizontal();

        GUILayout.Label("Role Assign", GUIStylePreset.TabSubtitle, GUILayout.Width(200f), GUILayout.Height(24f));

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("Clear All (Random)", GUIStylePreset.NormalButton, GUILayout.Width(160f), GUILayout.Height(24f)))
            MalumRoleAssign.ClearAll();

        GUILayout.EndHorizontal();

        if (Utils.isHost || Utils.isFreePlay)
            GUILayout.Label("<color=#88ff88>Active as host - pick each player's role below.</color>", GUIStylePreset.Hint);
        else
            GUILayout.Label("<color=#ffcc55>You must be the host for this to take effect.</color>", GUIStylePreset.Hint);

        DrawRoleAssignSummary(players);
    }

    private void DrawRoleAssignSummary(List<PlayerControl> players)
    {
        if (Utils.isHideNSeek)
        {
            int seekers = 0, picked = 0;
            foreach (var player in players)
            {
                var pick = MalumRoleAssign.GetChosenHns(player.PlayerId);
                if (pick != null) picked++;
                if (pick == true) seekers++;
            }

            GUILayout.Label($"<color=#888888>Players: {players.Count}   Assigned: {picked}</color>   Chosen seekers: <color=#88ff88>{(seekers == 0 ? "Random" : seekers.ToString())}</color>");
            if (seekers > 0 && seekers >= players.Count)
                GUILayout.Label("<color=#ffcc55>Someone has to hide, so the last player in the list will.</color>", GUIStylePreset.Hint);
            return;
        }

        int maxImps = MalumRoleAssign.GetMaxImpostorAmount(players.Count);
        int chosenImps = MalumRoleAssign.CountChosenImpostors();
        int chosen = MalumRoleAssign.CountChosen();
        string impColor = chosenImps > maxImps ? "#ff6666" : "#88ff88";

        GUILayout.Label($"<color=#888888>Players: {players.Count}   Assigned: {chosen}</color>   Chosen impostors: <color={impColor}>{chosenImps}</color> / max {maxImps}");
        if (chosenImps > maxImps)
            GUILayout.Label("<color=#ffcc55>More impostors chosen than the cap - they'll all still be forced.</color>", GUIStylePreset.Hint);
    }

    private void DrawRoleAssignPlayerList(List<PlayerControl> players)
    {
        if (players.Count == 0)
        {
            GUILayout.Label("Join a lobby to assign roles.");
            return;
        }

        int hostId = AmongUsClient.Instance != null ? AmongUsClient.Instance.HostId : -1;
        bool hideNSeek = Utils.isHideNSeek;

        foreach (var player in players)
        {
            var data = player.Data;
            if (data == null) continue;

            byte playerId = data.PlayerId;
            string label = hideNSeek ? HnsLabel(MalumRoleAssign.GetChosenHns(playerId)) : RoleLabel(MalumRoleAssign.GetChosen(playerId));

            // data.Color indexes Palette.PlayerColors[ColorId] with no bounds check, so a player with an
            // out-of-range ColorId (mid-join, bot, or a color-spoofing modded client) throws
            // IndexOutOfRangeException - which would crash the whole Host tab render. Resolve it safely.
            var colorHex = Utils.GetPlayerColorHex(data) ?? "FFFFFF";
            string hostTag = player.OwnerId == hostId ? " <color=#ffcc00>(Host)</color>" : "";
            string youTag = player.AmOwner ? " <color=#00d0ff>(You)</color>" : "";

            GUILayout.BeginHorizontal();

            GUILayout.Label($"<color=#{colorHex}>{data.PlayerName}</color>{youTag}{hostTag}",
                GUIStylePreset.RowLabel, GUILayout.Width(MenuUI.windowWidth * 0.40f), GUILayout.Height(24f));

            GUILayout.FlexibleSpace();

            if (GUILayout.Button("<", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(24f)))
                CyclePick(playerId, -1, hideNSeek);

            GUILayout.Label(label, GUIStylePreset.RowValue, GUILayout.Width(130f), GUILayout.Height(24f));

            if (GUILayout.Button(">", GUIStylePreset.NormalButton, GUILayout.Width(28f), GUILayout.Height(24f)))
                CyclePick(playerId, 1, hideNSeek);

            GUILayout.EndHorizontal();
            GUILayout.Space(2f);
        }
    }

    private static void CyclePick(byte playerId, int dir, bool hideNSeek)
    {
        if (hideNSeek) MalumRoleAssign.CycleHns(playerId, dir);
        else MalumRoleAssign.CycleRole(playerId, dir);
    }

    private static string HnsLabel(bool? seeker)
    {
        if (seeker == null) return "<color=#888888><b>Random</b></color>";
        return seeker.Value ? "<color=#ff6666><b>Seeker</b></color>" : "<color=#55ddff><b>Hider</b></color>";
    }

    // Colored label for the chosen role: red for impostor-side, cyan for special crew, gray for
    // plain Crewmate / Random.
    private static string RoleLabel(RoleTypes? chosen)
    {
        if (chosen == null) return "<color=#888888><b>Random</b></color>";

        var role = chosen.Value;
        string name = Utils.GetRoleDisplayName(role);

        bool impostor = role == RoleTypes.Impostor || role == RoleTypes.Shapeshifter
            || role == RoleTypes.Phantom || role == RoleTypes.Viper;

        string color = impostor ? "#ff6666" : (role == RoleTypes.Crewmate ? "#dddddd" : "#55ddff");
        return $"<color={color}><b>{name}</b></color>";
    }
}
