using UnityEngine;

namespace MalumMenu;

public class ESPTab : ITab
{
    public string name => "ESP";

    public void Draw()
    {
        GUILayout.BeginHorizontal();

        GUILayout.BeginVertical(GUILayout.Width(MenuUI.windowWidth * 0.425f));

        DrawGeneral();

        GUILayout.Space(15);

        DrawCamera();
        
        GUILayout.EndVertical();

        GUILayout.BeginVertical();

        DrawTracers();

        GUILayout.Space(15);

        DrawMinimap();

        GUILayout.Space(15);

        DrawRadar();
        
        GUILayout.Space(15);
        DrawReplay();
        
        GUILayout.Space(15); // Padding for bottom of scroll view

        GUILayout.EndVertical();

        GUILayout.EndHorizontal();
        
        GUILayout.Space(15); // Extra padding for the whole tab
    }

    private void DrawGeneral()
    {
        GUILayout.Label("Players", GUIStylePreset.TabSubtitle);

        CheatToggles.seePlayerInfo = GUILayout.Toggle(CheatToggles.seePlayerInfo, " See Player Info");
        CheatToggles.seeRoles = GUILayout.Toggle(CheatToggles.seeRoles, " See Roles");
        CheatToggles.showFriendCode = GUILayout.Toggle(CheatToggles.showFriendCode, " See Friend Code");
        CheatToggles.nameTagColors = GUILayout.Toggle(CheatToggles.nameTagColors, " Name Tag Colors");
        // Shown only to the dev: hides their own [DEV] tag on this client only (for recording). No effect
        // on what anyone else sees.
        if (PresenceTracker.IsLocalDev())
            CheatToggles.hideMyDevTag = GUILayout.Toggle(CheatToggles.hideMyDevTag, " Hide My [DEV] Tag (local only)");
        CheatToggles.seeGhosts = GUILayout.Toggle(CheatToggles.seeGhosts, " See Ghosts");
        CheatToggles.seeVanishedPhantoms = GUILayout.Toggle(CheatToggles.seeVanishedPhantoms, " See Vanished Phantoms");
        CheatToggles.chatColorTags = GUILayout.Toggle(CheatToggles.chatColorTags, " Chat Color Tags");
        CheatToggles.revealVotes = GUILayout.Toggle(CheatToggles.revealVotes, " Reveal Votes");
        CheatToggles.visionRangeEsp = GUILayout.Toggle(CheatToggles.visionRangeEsp, " Vision Range");
        if (CheatToggles.visionRangeEsp)
        {
            GUILayout.Label($"<size=11><color=#888888>Blue = crewmate, red = impostor. Opacity: {CheatToggles.visionRangeOpacity}%</color></size>");
            CheatToggles.visionRangeOpacity = Mathf.RoundToInt(GUILayout.HorizontalSlider(CheatToggles.visionRangeOpacity, 5f, 100f));
        }

        GUILayout.Space(10);
        GUILayout.Label("Cooldowns", GUIStylePreset.TabSubtitle);

        CheatToggles.killCooldownEsp = GUILayout.Toggle(CheatToggles.killCooldownEsp, " Impostor Kill");
        CheatToggles.gaProtectCooldownEsp = GUILayout.Toggle(CheatToggles.gaProtectCooldownEsp, " Guardian Angel Protect");
        CheatToggles.advancedRoleCooldownEsp = GUILayout.Toggle(CheatToggles.advancedRoleCooldownEsp, " Advanced Role Cooldown");
        GUILayout.Label("<size=11><color=#888888>Per-role ability cooldowns, colour-coded (kill, Viper, shapeshift, disappear, engineer vent). Takes over the Impostor Kill line while on.</color></size>");

        GUILayout.Space(10);
        GUILayout.Label("World", GUIStylePreset.TabSubtitle);

        CheatToggles.taskArrows = GUILayout.Toggle(CheatToggles.taskArrows, " Task Arrows");
        CheatToggles.ventEsp = GUILayout.Toggle(CheatToggles.ventEsp, " Vent ESP");
        CheatToggles.noShadows = GUILayout.Toggle(CheatToggles.noShadows, " No Shadows");

        GUILayout.Space(10);
        GUILayout.Label("Overlay", GUIStylePreset.TabSubtitle);

        CheatToggles.seeLobbyInfo = GUILayout.Toggle(CheatToggles.seeLobbyInfo, " See Lobby Info");
        CheatToggles.showPing = GUILayout.Toggle(CheatToggles.showPing, " Show Ping");
        CheatToggles.showFps = GUILayout.Toggle(CheatToggles.showFps, " Show FPS");
        CheatToggles.showClock = GUILayout.Toggle(CheatToggles.showClock, " Show Clock (Time/Date)");
    }

    private void DrawCamera()
    {
        GUILayout.Label("Camera", GUIStylePreset.TabSubtitle);

        CheatToggles.zoomOut = GUILayout.Toggle(CheatToggles.zoomOut, " Zoom Out");

        CheatToggles.spectate = GUILayout.Toggle(CheatToggles.spectate, " Spectate");

        CheatToggles.freecam = GUILayout.Toggle(CheatToggles.freecam, " Freecam");
    }

    private void DrawTracers()
    {
        GUILayout.Label("Tracers", GUIStylePreset.TabSubtitle);

        CheatToggles.tracersCrew = GUILayout.Toggle(CheatToggles.tracersCrew, " Crewmates");

        CheatToggles.tracersImps = GUILayout.Toggle(CheatToggles.tracersImps, " Impostors");

        CheatToggles.tracersGhosts = GUILayout.Toggle(CheatToggles.tracersGhosts, " Ghosts");

        CheatToggles.tracersBodies = GUILayout.Toggle(CheatToggles.tracersBodies, " Dead Bodies");

        CheatToggles.colorBasedTracers = GUILayout.Toggle(CheatToggles.colorBasedTracers, " Color-based");

        CheatToggles.distanceBasedTracers = GUILayout.Toggle(CheatToggles.distanceBasedTracers, " Distance-based");

        CheatToggles.hideTracersInLobby = GUILayout.Toggle(CheatToggles.hideTracersInLobby, " Hide Tracers in Lobby");
    }

    private void DrawMinimap()
    {
        GUILayout.Label("Minimap", GUIStylePreset.TabSubtitle);

        CheatToggles.mapCrew = GUILayout.Toggle(CheatToggles.mapCrew, " Crewmates");

        CheatToggles.mapImps = GUILayout.Toggle(CheatToggles.mapImps, " Impostors");

        CheatToggles.mapGhosts = GUILayout.Toggle(CheatToggles.mapGhosts, " Ghosts");

        CheatToggles.colorBasedMap = GUILayout.Toggle(CheatToggles.colorBasedMap, " Color-based");
    }

    private void DrawRadar()
    {
        GUILayout.Label("Radar", GUIStylePreset.TabSubtitle);

        CheatToggles.radar = GUILayout.Toggle(CheatToggles.radar, " Show Radar");
        CheatToggles.radarBodies = GUILayout.Toggle(CheatToggles.radarBodies, " Bodies on Radar");
        CheatToggles.radarGhosts = GUILayout.Toggle(CheatToggles.radarGhosts, " Ghosts on Radar");
        CheatToggles.radarDoors = GUILayout.Toggle(CheatToggles.radarDoors, " Doors on Radar");

        GUILayout.Label("<size=11><color=#888888>Right-click radar = teleport. Door: click=shut, double-click=pin, click=unpin.</color></size>");
        GUILayout.Label("<size=10><color=#888888>Size & opacity: Config → Pop-up Window Scales</color></size>");
    }

    private void DrawReplay()
    {
        GUILayout.Label("Replay Console", GUIStylePreset.TabSubtitle);

        CheatToggles.replay = GUILayout.Toggle(CheatToggles.replay, " Show Replay");
        CheatToggles.replayRecording = GUILayout.Toggle(CheatToggles.replayRecording, " Record");
        CheatToggles.replayClearAfterMeeting = GUILayout.Toggle(CheatToggles.replayClearAfterMeeting, " Clear After Meeting");

        GUILayout.Label("<size=10><color=#888888>Size & opacity: Config → Pop-up Window Scales</color></size>");
    }
}
