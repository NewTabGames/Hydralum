using System;
using UnityEngine;
using InnerNet;
using System.Linq;
using Il2CppSystem.Collections.Generic;
using System.IO;
using Hazel;
using System.Reflection;
using AmongUs.GameOptions;
using BepInEx;
using HarmonyLib;
using UnityEngine.SceneManagement;
using System.Runtime.CompilerServices;
using AmongUs.InnerNet.GameDataMessages;
using Il2CppInterop.Runtime.Injection;

namespace MalumMenu;

public static class Utils
{
    public static bool isPastingInput;
    public static ReferenceDataManager ReferenceDataManager => DestroyableSingleton<ReferenceDataManager>.Instance; // Useful for getting full lists of all the Among Us cosmetics IDs
    public static SabotageSystemType SabotageSystem => ShipStatus.Instance != null && ShipStatus.Instance.Systems != null && ShipStatus.Instance.Systems.TryGetValue(SystemTypes.Sabotage, out var s) ? s.Cast<SabotageSystemType>() : null;
    public static bool isShip => ShipStatus.Instance;
    public static bool isClient => AmongUsClient.Instance;
    public static bool isLobby => AmongUsClient.Instance && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Joined && !isFreePlay;
    public static bool isOnlineGame => AmongUsClient.Instance && AmongUsClient.Instance.NetworkMode == NetworkModes.OnlineGame;
    public static bool isLocalGame => AmongUsClient.Instance && AmongUsClient.Instance.NetworkMode == NetworkModes.LocalGame;
    public static bool isFreePlay => AmongUsClient.Instance && AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay;
    public static bool isPlayer => PlayerControl.LocalPlayer;
    public static bool isHost => AmongUsClient.Instance && AmongUsClient.Instance.AmHost;
    public static bool isInGame => AmongUsClient.Instance && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started && isPlayer;
    public static bool isMeeting => MeetingHud.Instance;
    public static bool isMeetingVoting => isMeeting && MeetingHud.Instance.resultsStartedAt <= 0f;
    public static bool isMeetingProceeding => isMeeting && MeetingHud.Instance.resultsStartedAt > 0f;
    public static bool isExiling => ExileController.Instance && !(isAirshipMap && SpawnInMinigame.Instance.isActiveAndEnabled);
    public static bool isAnySabotageActive => SabotageSystem != null && SabotageSystem.AnyActive;
    public static bool isNormalGame => GameOptionsManager.Instance != null && GameOptionsManager.Instance.CurrentGameOptions != null && GameOptionsManager.Instance.CurrentGameOptions.GameMode == GameModes.Normal;
    public static bool isHideNSeek => GameOptionsManager.Instance != null && GameOptionsManager.Instance.CurrentGameOptions != null && GameOptionsManager.Instance.CurrentGameOptions.GameMode == GameModes.HideNSeek;
    // We're the seeker in Hide and Seek
    public static bool isSeeker => isHideNSeek && isPlayer && PlayerControl.LocalPlayer.Data != null && PlayerControl.LocalPlayer.Data.Role != null && PlayerControl.LocalPlayer.Data.Role.IsImpostor;
    public static bool isSkeldMap => (MapNames)GetCurrentMapID() == MapNames.Skeld;
    public static bool isMiraHQMap => (MapNames)GetCurrentMapID() == MapNames.MiraHQ;
    public static bool isPolusMap => (MapNames)GetCurrentMapID() == MapNames.Polus;
    public static bool isDleksMap => (MapNames)GetCurrentMapID() == MapNames.Dleks;
    public static bool isAirshipMap => (MapNames)GetCurrentMapID() == MapNames.Airship;
    public static bool isFungleMap => (MapNames)GetCurrentMapID() == MapNames.Fungle;
    public const float DefaultSpeed = 2.5f;
    public const float DefaultGhostSpeed = 3f;

    // Checks if LocalPlayer's speed is at its default value
    public static bool IsSpeedDefault(bool forGhost = false)
    {
        return forGhost ? Mathf.Approximately(PlayerControl.LocalPlayer.MyPhysics.GhostSpeed, DefaultGhostSpeed) :
            Mathf.Approximately(PlayerControl.LocalPlayer.MyPhysics.Speed, DefaultSpeed);
    }

    // Snaps LocalPlayer's speed to the default if within snapRange
    public static void SnapSpeedToDefault(float snapRange, bool forGhost = false)
    {
        if (forGhost)
        {
            PlayerControl.LocalPlayer.MyPhysics.GhostSpeed = Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.GhostSpeed - DefaultGhostSpeed)
                                                             < snapRange ? DefaultGhostSpeed : PlayerControl.LocalPlayer.MyPhysics.GhostSpeed;
        }
        else
        {
            PlayerControl.LocalPlayer.MyPhysics.Speed = Mathf.Abs(PlayerControl.LocalPlayer.MyPhysics.Speed - DefaultSpeed)
                                                        < snapRange ? DefaultSpeed : PlayerControl.LocalPlayer.MyPhysics.Speed;
        }
    }

    // Gets a player's real name, display name, and whether they are disguised or not
    public static (string realName, string displayName, bool isDisguised) GetPlayerIdentity(PlayerControl player)
    {
        if (player == null || player.Data == null) return ("", "", false);

        var realName = $"<color=#{ColorUtility.ToHtmlStringRGB(player.Data.Color)}>{player.Data.PlayerName}</color>";
        int colorId = (player.CurrentOutfit != null && player.CurrentOutfit.ColorId >= 0 && player.CurrentOutfit.ColorId < Palette.PlayerColors.Length)
            ? player.CurrentOutfit.ColorId
            : 0;
        string outfitName = player.CurrentOutfit != null ? player.CurrentOutfit.PlayerName : player.Data.PlayerName;
        var displayName = $"<color=#{ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[colorId])}>{outfitName}</color>";
        var isDisguised = outfitName != player.Data.PlayerName;

        return (realName, displayName, isDisguised);
    }

    // Checks if player is currently vanished
    public static bool IsVanished(NetworkedPlayerInfo playerInfo)
    {
        PhantomRole phantomRole = playerInfo.Role as PhantomRole;

        if (phantomRole != null)
        {
            return phantomRole.fading || phantomRole.isInvisible;
        }

        return false;
    }

    public static List<NetworkedPlayerInfo> GetAllPlayerData()
    {
        var playerDataList = new List<NetworkedPlayerInfo>();
        if (PlayerControl.AllPlayerControls == null) return playerDataList;
        foreach (var player in PlayerControl.AllPlayerControls)
        {
            if (player != null && player.Data != null)
            {
                playerDataList.Add(player.Data);
            }
        }

        return playerDataList;
    }

    // Adjusts HUD resolution
    // Used to fix UI problems when zooming out
    public static void AdjustResolution()
    {
        if (Screen.height <= 0) return;
        ResolutionManager.ResolutionChanged.Invoke((float)Screen.width / Screen.height, Screen.width, Screen.height, Screen.fullScreen);
    }

    // Gets RoleBehaviour from a RoleType
    public static RoleBehaviour GetBehaviourByRoleType(RoleTypes roleType)
    {
        if (RoleManager.Instance == null || RoleManager.Instance.AllRoles == null) return null;
        return RoleManager.Instance.AllRoles.ToArray().FirstOrDefault(r => r != null && r.Role == roleType);
    }

    // Resolves a RoleType to its in-game display name (e.g. SpiritGuide -> "Influencer"), read live from
    // the game each call. Falls back to the enum's codename if the game can't provide a name yet, so a
    // newly added role shows its codename instead of a bare number and needs no hardcoding here.
    public static string GetRoleDisplayName(RoleTypes roleType)
    {
        try
        {
            var behaviour = GetBehaviourByRoleType(roleType);
            var nice = behaviour != null ? behaviour.NiceName : null;
            // Skip the game's "STRMISS" placeholder, which comes back for newer/prototype roles
            // whose display-name string isn't loaded in this context (e.g. Judge, SpiritGuide).
            if (!string.IsNullOrWhiteSpace(nice) && !nice.StartsWith("STRMISS")) return nice;
        }
        catch { }

        // Fallback names for roles the game won't name here, so the role picker shows something
        // readable instead of "STRMISS" or a raw enum value.
        switch ((int)roleType)
        {
            case 19: return "Judge";
            case 21: return "Influencer"; // SpiritGuide
        }

        return roleType.ToString();
    }

    // Gets RoleBehaviour from a TeamType
    public static RoleBehaviour GetBehaviourByTeamType(RoleTeamTypes roleTeamType)
    {
        RoleTypes roleType = (RoleTypes)Enum.Parse(typeof(RoleTypes), roleTeamType.ToString(), true);
        RoleBehaviour role = GetBehaviourByRoleType(roleType);

        return role;
    }

    public static void ForceSetScanner(PlayerControl player, bool toggle)
    {
        // Ghost scan: the SetScanner RPC is ignored for a dead player, so if we're a ghost in a
        // host-authoritative lobby (no server anticheat) briefly mark ourselves alive around the scanner -
        // all in ONE GameData message so every client processes alive -> scan -> dead in order - and the
        // medbay animation plays for everyone even though we're dead. Funny.
        if (player == PlayerControl.LocalPlayer && player.Data != null && player.Data.IsDead && !IsAnticheatPresent())
        {
            ForceSetScannerWhileDead(player, toggle);
            return;
        }

        var count = ++player.scannerCount;
        player.SetScanner(toggle, count);
        RpcSetScannerMessage rpcMessage = new(player.NetId, toggle, count);
        AmongUsClient.Instance.LateBroadcastReliableMessage(Unsafe.As<IGameDataMessage>(rpcMessage));
    }

    // Broadcasts, in a single GameData message: DataFlag (we're alive) -> SetScanner RPC -> DataFlag (we're
    // dead again). Our local Data.IsDead ends back at true, so we stay a ghost; only the brief "alive" window
    // inside the message lets the scanner animation through on every client. Host-authoritative lobbies only.
    private static void ForceSetScannerWhileDead(PlayerControl player, bool toggle)
    {
        if (AmongUsClient.Instance == null) return;

        var data = player.Data;
        var count = ++player.scannerCount;

        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.StartMessage((byte)Tags.GameData);
        writer.Write(AmongUsClient.Instance.GameId);

        // Mark alive, apply the scanner locally while "alive", and broadcast the alive state.
        data.IsDead = false;
        player.SetScanner(toggle, count);

        writer.StartMessage(1); // 1 = DataFlag (NetworkedPlayerInfo update)
        writer.WritePacked(data.NetId);
        data.Serialize(writer, false);
        writer.EndMessage();

        // The scanner RPC itself.
        writer.StartMessage(2); // 2 = RpcFlag
        writer.WritePacked(player.NetId);
        writer.Write((byte)RpcCalls.SetScanner);
        writer.Write(toggle);
        writer.Write(count);
        writer.EndMessage();

        // Restore dead and broadcast it so we stay a ghost everywhere.
        data.IsDead = true;

        writer.StartMessage(1); // DataFlag
        writer.WritePacked(data.NetId);
        data.Serialize(writer, false);
        writer.EndMessage();

        writer.EndMessage();
        AmongUsClient.Instance.SendOrDisconnect(writer);
        writer.Recycle();
    }

    public static void ForcePlayAnimation(byte animationType)
    {
        // PlayerControl.LocalPlayer.RpcPlayAnimation(1) wouldn't work if visual tasks are turned off
        // The below way makes sure it works regardless of visual task settings

        PlayerControl.LocalPlayer.PlayAnimation(animationType);
        RpcPlayAnimationMessage rpcMessage = new(PlayerControl.LocalPlayer.NetId, animationType);
        AmongUsClient.Instance.LateBroadcastUnreliableMessage(Unsafe.As<IGameDataMessage>(rpcMessage));
    }

    // Coroutine to teleport the LocalPlayer to a position after a delay
    public static System.Collections.IEnumerator DelayedSnapTo(Vector2 position, float delay = 0.25f)
    {
        yield return new WaitForSeconds(delay);
        PlayerControl.LocalPlayer.NetTransform.RpcSnapTo(position);
    }

    // Kills any player using RPC calls
    public static void MurderPlayer(PlayerControl target, MurderResultFlags result)
    {
        if (target == null) return;

        if (isFreePlay)
        {

            PlayerControl.LocalPlayer.MurderPlayer(target, MurderResultFlags.Succeeded);
            return;

        }

        if (PlayerControl.LocalPlayer != null)
        {
            try
            {
                PlayerControl.LocalPlayer.MurderPlayer(target, result);
            }
            catch { }
        }

        // The murder was already applied on OUR client above (LocalPlayer.MurderPlayer). A MurderPlayer RPC
        // addressed to our OWN client id loops back through the server and applies the kill a SECOND time -
        // that is the "double kill": two kill animations fire, and the second one re-snaps us onto the victim
        // AFTER DelayedSnapTo has already run, which is why the killer never returns to its previous spot.
        // Only notify the OTHER clients; skip any character owned by us.
        int localClientId = AmongUsClient.Instance.GetClientIdFromCharacter(PlayerControl.LocalPlayer);

        foreach (var item in PlayerControl.AllPlayerControls)
        {
            if (item == null || AmongUsClient.Instance.GetClientIdFromCharacter(item) == localClientId) continue;

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)RpcCalls.MurderPlayer, SendOption.Reliable, AmongUsClient.Instance.GetClientIdFromCharacter(item));
            writer.WriteNetObject(target);
            writer.Write((int)result);
            AmongUsClient.Instance.FinishRpcImmediately(writer);
        }
    }

    public static void CompleteTask(PlayerTask task)
    {
        // An Impostor's "tasks" are fake. Completing one sends a CompleteTask RPC that anticheats (and the server)
        // flag, so Complete My Tasks / Auto Complete Tasks do nothing as an Impostor - except as host with
        // Roles > Impostor > Allow Tasks on, same rule as the RpcCompleteTask patch.
        var me = PlayerControl.LocalPlayer;
        if (!isFreePlay && me != null && me.Data != null && me.Data.Role != null && me.Data.Role.IsImpostor
            && !(CheatToggles.impostorTasks && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost))
        {
            return;
        }

        if (isFreePlay)
        {
            PlayerControl.LocalPlayer.RpcCompleteTask(task.Id);
            return;
        }

        var hostData = AmongUsClient.Instance.GetHost();
        if (hostData == null || hostData.Character.Data.Disconnected) return;

        if (task.IsComplete) return;
        foreach (var item in PlayerControl.AllPlayerControls)
        {
            var messageWriter = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)RpcCalls.CompleteTask, SendOption.Reliable, AmongUsClient.Instance.GetClientIdFromCharacter(item));
            messageWriter.WritePacked(task.Id);
            AmongUsClient.Instance.FinishRpcImmediately(messageWriter);
        }
    }

    // Opens Chat UI
    public static void OpenChat()
    {
        if (!DestroyableSingleton<HudManager>.Instance.Chat.IsOpenOrOpening)
        {
            DestroyableSingleton<HudManager>.Instance.Chat.chatScreen.SetActive(true);
            PlayerControl.LocalPlayer.NetTransform.Halt();
            DestroyableSingleton<HudManager>.Instance.Chat.StartCoroutine(DestroyableSingleton<HudManager>.Instance.Chat.CoOpen());
            if (DestroyableSingleton<FriendsListManager>.InstanceExists)
            {
                DestroyableSingleton<FriendsListManager>.Instance.SetFriendButtonColor(true);
            }
            if (DestroyableSingleton<HudManager>.Instance.Chat.chatNotification.gameObject.activeSelf)
			{
				DestroyableSingleton<HudManager>.Instance.Chat.chatNotification.Close();
			}
        }

    }

    // Lines that already have their width and material (by Unity instance id)
    private static readonly System.Collections.Generic.HashSet<int> _tracersSetUp = new();

    // Draws a tracer line between two GameObjects
    public static void DrawTracer(GameObject sourceObject, GameObject targetObject, Color color)
    {
        var lineRenderer = sourceObject.GetComponent<LineRenderer>();

        if (!lineRenderer)
        {
            lineRenderer = sourceObject.AddComponent<LineRenderer>();
        }

        // The width and material never change, so they're only set the first time
        int id = lineRenderer.GetInstanceID();
        if (!_tracersSetUp.Contains(id))
        {
            lineRenderer.SetVertexCount(2);
            lineRenderer.SetWidth(0.02F, 0.02F);

            // I just picked an already existing material from the game
            lineRenderer.material = DestroyableSingleton<HatManager>.Instance.PlayerMaterial;

            if (_tracersSetUp.Count > 1000) _tracersSetUp.Clear();   // lines from old games
            _tracersSetUp.Add(id);
        }

        lineRenderer.SetColors(color, color);

        lineRenderer.SetPosition(0, sourceObject.transform.position);
        lineRenderer.SetPosition(1, targetObject.transform.position);
    }

    // Returns whether the ChatUI should be active or not
    public static bool IsChatUiActive()
    {
        try
        {
            return CheatToggles.enableChat || MeetingHud.Instance || !ShipStatus.Instance || PlayerControl.LocalPlayer.Data.IsDead;
        }
        catch
        {
            return false;
        }
    }

    // Returns the max number of nested RPCs that can be in a GameData message
    // without getting kicked by AC
    public static int GetMaxRpcPackingLimit()
    {
        int num = 0;

        if (isClient && AmongUsClient.Instance.AmHost)
        {
            num = GameManager.Instance.LogicOptions.MaxPlayers * 2;
        }

        return 10 + num;
    }

    // A message in the game's notification list, or on the overlay while Streamer Mode is on
    public static void Notify(string message)
    {
        if (StreamerMode.IsOn) StreamerMode.ShowMessage(message);
        else HudManager.Instance?.Notifier?.AddDisconnectMessage(message);
    }

    // Closes Chat UI
    public static void CloseChat()
    {
        if (DestroyableSingleton<HudManager>.Instance.Chat.IsOpenOrOpening)
        {
            DestroyableSingleton<HudManager>.Instance.Chat.ForceClosed();
        }
    }

    // Gets the distance between two players
    public static float GetDistanceBetween(PlayerControl source, PlayerControl target)
    {

        Vector2 vector = target.GetTruePosition() - source.GetTruePosition();
		float magnitude = vector.magnitude;

        return magnitude;

    }

    // Returns a list of all the players in the game ordered from closest to farthest (from LocalPlayer by default)
    public static System.Collections.Generic.List<PlayerControl> GetPlayersSortedByDistance(PlayerControl source = null)
    {

        if (source == null)
        {
            source = PlayerControl.LocalPlayer;
        }

        System.Collections.Generic.List<PlayerControl> outputList = new System.Collections.Generic.List<PlayerControl>();

        outputList.Clear();

        var allPlayers = GameData.Instance?.AllPlayers;
        if (allPlayers != null)
        {
            foreach (var playerInfo in allPlayers)
            {
                if (playerInfo != null && playerInfo.Object != null)
                {
                    outputList.Add(playerInfo.Object);
                }
            }
        }

        if (source != null)
        {
            outputList = outputList.OrderBy(target => GetDistanceBetween(source, target)).ToList();
        }

        return outputList;
    }

    // Returns current map ID if available
    public static byte GetCurrentMapID()
    {
        // Works for the tutorial
        if (isFreePlay)
        {
            return (byte)AmongUsClient.Instance.TutorialMapId;
        }

        // Works for local / online games
        if (GameOptionsManager.Instance?.currentGameOptions != null)
        {
            return GameOptionsManager.Instance.currentGameOptions.MapId;
        }

        // Defaults to byte.MaxValue if the current map ID is unavailable
        return byte.MaxValue;
    }

    // Gets SystemType of the room the player is currently in
    public static SystemTypes GetCurrentRoom()
    {
        return HudManager.Instance.roomTracker.LastRoom.RoomId;
    }

    // Gets the PlainShipRoom of room that overlaps specified position
    public static PlainShipRoom GetRoomFromPosition(Vector2 position)
    {
        return ShipStatus.Instance == null ? null : ShipStatus.Instance.AllRooms.FirstOrDefault(
            room => room != null && room.roomArea != null && room.roomArea.OverlapPoint(position));
    }

    // The room at a position, or (when the position is in a hallway / outside every room) the nearest real room.
    // Used by the Detective auto body location to name where a body lies.
    public static PlainShipRoom GetNamedRoomNearPosition(Vector2 position)
    {
        if (ShipStatus.Instance == null || ShipStatus.Instance.AllRooms == null) return null;

        var inside = GetRoomFromPosition(position);
        if (inside != null && inside.RoomId != SystemTypes.Hallway) return inside;

        PlainShipRoom best = null;
        float bestDist = float.MaxValue;
        foreach (var room in ShipStatus.Instance.AllRooms)
        {
            if (room == null || room.roomArea == null || room.RoomId == SystemTypes.Hallway) continue;
            float d = Vector2.Distance(position, room.roomArea.bounds.center);
            if (d < bestDist) { bestDist = d; best = room; }
        }
        return best;
    }

    // Translated display name of a room, or null if the game has no name for it.
    public static string GetRoomDisplayName(SystemTypes room)
    {
        try
        {
            var tc = DestroyableSingleton<TranslationController>.Instance;
            if (tc == null) return null;
            string name = tc.GetString(room);
            return string.IsNullOrEmpty(name) || name == "STRMISS" ? null : name;
        }
        catch { return null; }
    }

    // Returns colored ping text for PingTracker
    public static string GetColoredPingText(string pingText, int ping)
    {
        return ping switch
        {
            < 1 => $"<color=#b8b8b8>{pingText}</color>", // Grey for ping < 1
            < 100 => $"<color=#00ff00ff>{pingText}</color>", // Green for ping < 100
            < 400 => $"<color=#ffff00ff>{pingText}</color>", // Yellow for 100 < ping < 400
            _ => $"<color=#ff0000ff>{pingText}</color>" // Red for ping > 400
        };
    }

    // Smoothed FPS: instead of 1/deltaTime every frame (which jitters, e.g. 99/100/101 at a 100 cap), we
    // count real frames over a short window and only refresh the displayed value ~twice a second, showing
    // the average. That keeps the number steady and readable instead of rapidly flickering.
    private static int _fpsDisplay = 60;
    private static int _fpsFrames;
    private static float _fpsElapsed;
    private static int _fpsLastFrame = -1;

    public static int GetFps()
    {
        int frame = Time.frameCount;
        if (frame != _fpsLastFrame) // count each render frame at most once, even if called multiple times
        {
            _fpsLastFrame = frame;
            _fpsFrames++;
            _fpsElapsed += Time.unscaledDeltaTime;

            if (_fpsElapsed >= 0.5f)
            {
                _fpsDisplay = Mathf.Max(1, Mathf.RoundToInt(_fpsFrames / _fpsElapsed));
                _fpsFrames = 0;
                _fpsElapsed = 0f;
            }
        }

        return _fpsDisplay;
    }

    // Gets a UnityEngine.KeyCode from a string
    private static string _lastKeyString;
    private static KeyCode _lastKeyCode;

    public static KeyCode StringToKeycode(string keyCodeStr)
    {
        // Asked for the menu key every frame, so remember the last answer
        if (keyCodeStr != null && keyCodeStr == _lastKeyString) return _lastKeyCode;

        KeyCode result = ParseKeycode(keyCodeStr);
        _lastKeyCode = result;
        _lastKeyString = keyCodeStr;
        return result;
    }

    private static KeyCode ParseKeycode(string keyCodeStr)
    {

        if(!string.IsNullOrEmpty(keyCodeStr)) // Empty strings are automatically invalid
        {
            try
            {
                // Case-insensitive parse of UnityEngine.KeyCode to check if string is valid
                KeyCode keyCode = (KeyCode)Enum.Parse(typeof(KeyCode), keyCodeStr, true);

                return keyCode;

            }

            catch { }
        }

        return KeyCode.Delete; // If string is invalid, return Delete as the default key
    }

    // Gets a platform type from a string
    public static bool StringToPlatformType(string platformStr, out Platforms? platform)
    {
        if (!string.IsNullOrEmpty(platformStr)) // Empty strings are automatically invalid
        {
            try
            {
                // Case-insensitive parse of Platforms from string (if it valid)
                platform = (Platforms)Enum.Parse(typeof(Platforms), platformStr, true);

                return true; // If platform type is valid, return false
            }catch{}
        }

        platform = null;
        return false; // If platform type is invalid, return false
    }

    // Whether the current lobby enforces server-side anticheat. True on vanilla online lobbies (net
    // objects owned by the server), false on local, freeplay, and modded lobbies.
    public static bool IsAnticheatPresent()
    {
        if (Constants.IsVersionModded() || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null)
            return false;

        // -2 is the host owner id; a NetworkedPlayerInfo owned by anything else (e.g. -4 server) means
        // the backend is authoritative, i.e. a real anticheat is present.
        return PlayerControl.LocalPlayer.Data.OwnerId != -2;
    }

    public static string PlatformTypeToString(Platforms platform, bool shortFormat = false)
    {
        if (shortFormat)
        {
            return platform switch
            {
                Platforms.StandaloneEpicPC => "Epic",
                Platforms.StandaloneSteamPC => "Steam",
                Platforms.StandaloneMac => "Mac",
                Platforms.StandaloneWin10 => "MS Store",
                Platforms.StandaloneItch => "Itch",
                Platforms.IPhone => "iOS",
                Platforms.Android => "Android",
                Platforms.Switch => "Switch",
                Platforms.Xbox => "Xbox",
                Platforms.Playstation => "PS",
                (Platforms)112 => "Starlight",
                _ => "Unknown"
            };
        }

        return platform switch
        {
            Platforms.StandaloneEpicPC => "Epic Games",
            Platforms.StandaloneSteamPC => "Steam",
            Platforms.StandaloneMac => "Mac",
            Platforms.StandaloneWin10 => "Microsoft Store",
            Platforms.StandaloneItch => "Itch.io",
            Platforms.IPhone => "iPhone / iPad",
            Platforms.Android => "Android",
            Platforms.Switch => "Nintendo Switch",
            Platforms.Xbox => "Xbox",
            Platforms.Playstation => "PlayStation",
            (Platforms)112 => "Starlight",
            _ => "Unknown"
        };
    }

    // Gets the name for a specified player's role as a string
    // Strings are automatically translated
    public static string GetRoleName(NetworkedPlayerInfo playerData)
    {
        if (playerData == null || playerData.Role == null) return "Unknown";
        try
        {
            var tc = DestroyableSingleton<TranslationController>.Instance;
            if (tc != null)
            {
                var translatedRole = tc.GetString(playerData.Role.StringName, Il2CppSystem.Array.Empty<Il2CppSystem.Object>());
                if (translatedRole != "STRMISS" && !string.IsNullOrEmpty(translatedRole)) return translatedRole;

                translatedRole = tc.GetString(GetBehaviourByTeamType(playerData.Role.TeamType).StringName, Il2CppSystem.Array.Empty<Il2CppSystem.Object>());
                if (translatedRole != "STRMISS" && !string.IsNullOrEmpty(translatedRole)) return translatedRole;
            }
        }
        catch { }

        return playerData.Role.Role.ToString();
    }

    // Gets the appropriate nametag for a player
    public static string GetNameTag(NetworkedPlayerInfo playerInfo, string playerName, bool isChat = false)
    {
        var nameTag = playerName;

        if (playerInfo == null || playerInfo.Disconnected) return nameTag;

        try
        {
            // Name Tag Colors ESP: paint the player's own name in their body colour. Wrapping only the
            // name (not the whole tag) means TMP's nested-colour stack keeps this colour on the name
            // while any surrounding role/level/platform text below keeps its own colour.
            if (CheatToggles.nameTagColors)
            {
                string bodyHex = GetPlayerColorHex(playerInfo);
                if (!string.IsNullOrEmpty(bodyHex)) nameTag = $"<color=#{bodyHex}>{nameTag}</color>";
            }

            var client = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromPlayerInfo(playerInfo) : null;
            var host = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetHost() : null;
            var level = playerInfo.PlayerLevel + 1;

            bool isDev = PresenceTracker.IsDevUser(playerInfo);

            // Local-only convenience: let the dev hide their OWN [DEV] tag on this client (e.g. while
            // recording a video). This only changes what this client renders - everyone else still sees it.
            if (StreamerMode.IsOn) isDev = false;
            else if (isDev && CheatToggles.hideMyDevTag && PlayerControl.LocalPlayer != null
                && playerInfo == PlayerControl.LocalPlayer.Data)
            {
                isDev = false;
            }

            // The dev keeps a gold [DEV] tag above their name, visible to everyone. No other name markers.
            string devTop = "";
            string devInline = "";
            if (isDev)
            {
                devTop = "<color=#FFD700>[DEV]</color>\r\n";
                devInline = "<color=#FFD700>[DEV]</color> ";
            }

            var platform = "Unknown";
            if (!isLocalGame && client != null && client.PlatformData != null)
            {
                try { platform = PlatformTypeToString(client.PlatformData.Platform, isChat); } catch { }
            }

            var hostString = (client != null && host != null && client == host) ? "Host - " : "";

            var role = playerInfo.Role;
            var roleColor = "ffffff";
            var roleName = "Unknown";

            if (role != null)
            {
                roleColor = ColorUtility.ToHtmlStringRGB(role.TeamColor);
                roleName = GetRoleName(playerInfo);
            }

            if (CheatToggles.seeRoles)
            {
                if (CheatToggles.seePlayerInfo)
                {
                    if (isChat)
                    {
                        return $"{devInline}<color=#{roleColor}>{nameTag} <size=65%>{roleName}</size></color> <size=65%><color=#fb0>{hostString}Lv:{level} - {platform}</color></size>";
                    }

                    return $"{devTop}<size=70%><color=#fb0>{hostString}Lv:{level} - {platform}</color></size>\r\n<color=#{roleColor}><size=70%>{roleName}</size>\r\n{nameTag}</color>";
                }
                else
                {
                    if (isChat)
                    {
                        return $"{devInline}<color=#{roleColor}>{nameTag} <size=70%>{roleName}</size></color>";
                    }

                    return $"{devTop}<color=#{roleColor}><size=70%>{roleName}</size>\r\n{nameTag}</color>";
                }
            }
            else
            {
                // See Roles OFF: no role/team colouring at all. The old "same team" colouring tinted only
                // your OWN team's names and left the other team uncoloured - which (in chat) fell through to
                // the black base (the "impostors show black" bug) AND leaked who was on which team. Removing
                // it is the whole fix: names keep whatever colour Name Tag Colors / vanilla give them, so the
                // Name Tag Colors toggle is respected and no team can be inferred. Role reveal stays under
                // "See Roles". (nameTag was already body-coloured above iff Name Tag Colors is on.)
                if (CheatToggles.seePlayerInfo)
                {
                    if (isChat)
                    {
                        return $"{devInline}{nameTag} <size=70%><color=#fb0>{hostString}Lv:{level} - {platform}</color></size>";
                    }

                    return $"{devTop}<size=70%><color=#fb0>{hostString}Lv:{level} - {platform}</color></size>\r\n{nameTag}";
                }

                if (isChat)
                {
                    return $"{devInline}{nameTag}";
                }
                return $"{devTop}{nameTag}";
            }
        }
        catch { }

        return nameTag;
    }

    // Friend Code ESP line, stacked above a player's world/meeting nametag when "See Friend Code"
    // is enabled. Returns "" when the toggle is off or the player has no friend code (e.g. guests).
    public static string GetFriendCodeTag(NetworkedPlayerInfo playerInfo)
    {
        if (!CheatToggles.showFriendCode || playerInfo == null || string.IsNullOrEmpty(playerInfo.FriendCode)) return "";
        return $"<size=55%><color=#4169E1>{playerInfo.FriendCode}</color></size>";
    }

    // Name Tag Colors ESP: returns the RGB hex ("RRGGBB") of a player's body colour, or null when
    // it can't be resolved. Uses the currently-displayed outfit colour so it matches disguises,
    // falling back to the default outfit.
    public static string GetPlayerColorHex(NetworkedPlayerInfo playerInfo)
    {
        if (playerInfo == null) return null;

        try
        {
            if (Palette.PlayerColors == null) return null;

            // Try, in order: the current outfit (so it matches shapeshift/disguises), then the default
            // outfit. A dead/ghost player's CurrentOutfit can briefly carry an out-of-range ColorId, which
            // is what made the colour "sometimes" drop on dead players - so we fall through a bad value to
            // the stable default outfit instead of giving up on the first one.
            var pc = playerInfo.Object;
            int current = (pc != null && pc.CurrentOutfit != null) ? pc.CurrentOutfit.ColorId : -1;
            int fallback = playerInfo.DefaultOutfit != null ? playerInfo.DefaultOutfit.ColorId : -1;

            foreach (int colorId in new[] { current, fallback })
            {
                if (colorId >= 0 && colorId < Palette.PlayerColors.Length)
                    return ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[colorId]);
            }
        }
        catch { }

        return null;
    }

    // Extra chat-only tags (Tasks / Votekick count / Friend Code), appended after the chat name.
    // Role / Level / Platform / HOST are already shown via the ESP tab's "See Roles" / "See Player
    // Info" toggles inside GetNameTag, so they are intentionally not duplicated here.
    public static string GetChatExtras(NetworkedPlayerInfo playerInfo)
    {
        if (playerInfo == null) return "";

        string extras = "";
        try
        {
            if (CheatToggles.chatShowTasks)
            {
                int totalTasks = 0;
                int compTasks = 0;
                var tasks = playerInfo.Tasks;
                if (tasks != null)
                {
                    for (int i = 0; i < tasks.Count; i++)
                    {
                        totalTasks++;
                        if (tasks[i] != null && tasks[i].Complete) compTasks++;
                    }
                }
                extras += $" <size=65%><color=#00FF00>Tasks:{compTasks}/{totalTasks}</color></size>";
            }

            if (CheatToggles.chatShowVK)
            {
                int vkCount = 0;
                if (VoteBanSystem.Instance != null && VoteBanSystem.Instance.Votes != null
                    && VoteBanSystem.Instance.Votes.ContainsKey(playerInfo.ClientId))
                {
                    vkCount = VoteBanSystem.Instance.Votes[playerInfo.ClientId].Count;
                }
                extras += $" <size=65%><color=#FFA500>VK:{vkCount}/3</color></size>";
            }

            if (CheatToggles.chatShowFriendCode && !string.IsNullOrEmpty(playerInfo.FriendCode))
            {
                extras += $" <size=65%><color=#4169E1>{playerInfo.FriendCode}</color></size>";
            }
        }
        catch { }

        return extras;
    }

    // Returns a player's NetworkedPlayerInfo from their client ID
    public static NetworkedPlayerInfo GetPlayerDataFromClientId(int clientId)
    {
        var players = PlayerControl.AllPlayerControls.ToArray();

        for (int i = 0; i < players.Count; i++)
		{   NetworkedPlayerInfo playerData = players[i].Data;

			if (playerData.ClientId == clientId)
			{
				return playerData;
			}
		}

        return null; // Returns null if no matching player is found
    }

    // Returns a random 1 - 12 characters long name
    public static string GetRandomName()
    {
        var length = UnityEngine.Random.Range(1, 13);
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        return new string(Enumerable.Repeat(chars, length).Select(s => s[UnityEngine.Random.Range(0, s.Length)]).ToArray());
    }

    // Returns current AmongUsClient ping in ms
    public static int GetPing()
    {
        if (isClient && AmongUsClient.Instance.AmClient)
        {
            return AmongUsClient.Instance.Ping;
        }
        else
        {
            return 0; // Returns 0 if not connected to a game
        }
    }

    // Shows a custom popup ingame
    // Found here: https://github.com/NuclearPowered/Reactor/blob/6eb0bf19c30733b78532dada41db068b2b247742/Reactor/Networking/Patches/HttpPatches.cs
    public static void ShowPopup(string text)
    {
        try
        {
            if (DiscordManager.Instance == null || DiscordManager.Instance.discordPopup == null || Camera.main == null) return;
            var popup = UnityEngine.Object.Instantiate(DiscordManager.Instance.discordPopup, Camera.main.transform);
            if (popup == null) return;

            var bgTrans = popup.transform.Find("Background");
            if (bgTrans != null)
            {
                var background = bgTrans.GetComponent<SpriteRenderer>();
                if (background != null)
                {
                    var size = background.size;
                    size.x *= 2.5f;
                    background.size = size;
                }
            }

            if (popup.TextAreaTMP != null) popup.TextAreaTMP.fontSizeMin = 2;
            popup.Show(text);
        }
        catch { }
    }

    public static void ShowNewPopup(string text)
    {
        try
        {
            if (DestroyableSingleton<DisconnectPopup>.Instance != null)
            {
                DestroyableSingleton<DisconnectPopup>.Instance.ShowCustom(text);
            }
        }
        catch { }
    }

    // Loads sprites from manifest resources
    // Found here: https://github.com/Loonie-Toons/TOHE-Restored/blob/TOHE/Modules/Utils.cs
    public static Dictionary<string, Sprite> CachedSprites = new();
    public static Sprite LoadSprite(string path, float pixelsPerUnit = 1f)
    {
        try
        {
            if (CachedSprites.TryGetValue(path + pixelsPerUnit, out var sprite)) return sprite;

            Texture2D texture = LoadTextureFromResources(path);
            sprite = Sprite.Create(texture, new(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
            sprite.hideFlags |= HideFlags.HideAndDontSave | HideFlags.DontSaveInEditor;

            return CachedSprites[path + pixelsPerUnit] = sprite;
        }
        catch
        {
            MalumMenu.Log.LogError($"Failed to read Texture: {path}");
        }
        return null;
    }

    // Loads textures from manifest resources
    // Found here: https://github.com/Loonie-Toons/TOHE-Restored/blob/TOHE/Modules/Utils.cs
    public static Texture2D LoadTextureFromResources(string path)
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
            if (stream == null) return null;
            var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            using MemoryStream ms = new();

            stream.CopyTo(ms);
            ImageConversion.LoadImage(texture, ms.ToArray(), false);
            return texture;
        }
        catch
        {
            MalumMenu.Log.LogError($"Failed to read Texture: {path}");
        }
        return null;
    }

    // Opens the config file in the default text editor
    public static void OpenConfigFile()
    {
        var configFilePath = MalumMenu.Plugin.Config.ConfigFilePath;
        var configEditor = MalumMenu.configEditor.Value;

        if (!string.IsNullOrWhiteSpace(configEditor))
        {
            if (File.Exists(configFilePath))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = configEditor,
                        Arguments = configFilePath,
                        UseShellExecute = true
                        //Verb = "edit"
                    });
                }
                catch (Exception ex)
                {
                    MalumMenu.Log.LogError(ex.Message);
                }
            }
            else
            {
                MalumMenu.Log.LogError("Configuration file does not exist");
            }
        }
        else
        {
            MalumMenu.Log.LogError("Configuration editor not specified");
        }
    }

    public class PanicCleaner : MonoBehaviour
    {
        // Creates a PanicCleaner to unpatch Harmony
        public static void Create()
        {
            ClassInjector.RegisterTypeInIl2Cpp<PanicCleaner>();
            var go = new GameObject("MalumMenu_PanicCleaner");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<PanicCleaner>();
        }

        // Unpatching Harmony in handled in the next frame after creation
        // This allows some patches to run for a last time and finish properly
        private void LateUpdate()
        {
            try { Harmony.UnpatchID(MalumMenu.Id); } catch { }
            Destroy(gameObject);
        }
    }

    public static void Eject() => Panic();

    public static void Panic()
    {
        if (MalumMenu.isPanicked) return;
        MalumMenu.isPanicked = true;
        GameButtonText.Tick();   // puts the game's own text back
        MainMenuLook.Tick();

        StreamerMode.Panic();
        CheatToggles.DisableAll();

        var stamp = ModManager.Instance.ModStamp;
        if (stamp) stamp.enabled = false;

        Scene scene = SceneManager.GetActiveScene();

        if (scene.name == "MainMenu" || scene.name == "MatchMaking")
        {
            SceneManager.LoadScene(scene.name);
        }

        // Hide the scripting console add-on and stop its scripts before the menu that drives it is destroyed.
        ScriptingAddon.Panic();

        UnityEngine.Object.Destroy(MalumMenu.menuUI);

        UnityEngine.Object.Destroy(MalumMenu.consoleUI);
        UnityEngine.Object.Destroy(MalumMenu.doorsUI);
        UnityEngine.Object.Destroy(MalumMenu.tasksUI);
        UnityEngine.Object.Destroy(MalumMenu.protectUI);
        // UnityEngine.Object.Destroy(MalumMenu.rolesUI);

        UnityEngine.Object.Destroy(MalumMenu.keybindListener);

        // Eject HydraMenu simultaneously if present
        try
        {
            System.Type hydraType = null;
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name == "HydraMenu")
                {
                    hydraType = asm.GetType("HydraMenu.Hydra");
                    if (hydraType != null) break;
                }
            }
            if (hydraType != null)
            {
                var ejectMethod = hydraType.GetMethod("Eject", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                ejectMethod?.Invoke(null, null);
            }
        }
        catch { }

        PanicCleaner.Create();
    }
}

public static class PlayerVoteAreaHelper
{
    private static readonly System.Reflection.PropertyInfo PlayerIdProp = typeof(PlayerVoteArea).GetProperty("PlayerId") ?? typeof(PlayerVoteArea).GetProperty("TargetPlayerId");
    private static readonly System.Reflection.PropertyInfo VotedForProp = typeof(PlayerVoteArea).GetProperty("VotedForId") ?? typeof(PlayerVoteArea).GetProperty("VotedFor");

    public const byte HasNotVoted = 254;
    public const byte SkippedVote = 253;
    public const byte MissedVote = 252;
    public const byte DeadVote = 255;

    public static byte GetPlayerId(PlayerVoteArea area)
    {
        if (area == null) return 255;
        try
        {
            if (PlayerIdProp != null)
            {
                object val = PlayerIdProp.GetValue(area);
                return ExtractByte(val, 255);
            }
        }
        catch { }
        return 255;
    }

    public static int GetVotedFor(PlayerVoteArea area)
    {
        if (area == null) return HasNotVoted;
        try
        {
            if (VotedForProp != null)
            {
                object val = VotedForProp.GetValue(area);
                return ExtractByte(val, HasNotVoted);
            }
        }
        catch { }
        return HasNotVoted;
    }

    private static byte ExtractByte(object val, byte fallback)
    {
        if (val == null) return fallback;
        if (val is byte b) return b;
        if (val is sbyte sb) return (byte)sb;
        if (val is int i) return (byte)i;

        try
        {
            var valField = val.GetType().GetField("Value", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (valField != null)
            {
                var fv = valField.GetValue(val);
                if (fv is byte fb) return fb;
                if (fv is sbyte fsb) return (byte)fsb;
                if (fv is int fi) return (byte)fi;
            }
        }
        catch { }

        try
        {
            string s = val.ToString();
            if (byte.TryParse(s, out byte pb)) return pb;
        }
        catch { }

        try
        {
            return System.Convert.ToByte(val);
        }
        catch
        {
            return fallback;
        }
    }
}

