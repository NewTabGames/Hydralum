using HarmonyLib;
using AmongUs.Data;
using AmongUs.Data.Player;
using AmongUs.GameOptions;
using UnityEngine;
using System;
using System.Security.Cryptography;
using InnerNet;
using System.Collections.Generic;

namespace MalumMenu;

// Platform spoofer. Mirrors Hydra's SpoofDevice: it isn't enough to set Platform + a name - each
// platform must carry the platform-specific fields (PlatformName / XboxPlatformId / PsnPlatformId)
// the server's anticheat validates. Sending only Platform (with XUID/PSID left at 0 and the wrong
// name) makes the platform data invalid, and the server kicks you for it (e.g. when venting).
public static class PlatformSpoofHelper
{
    // True when a valid spoof platform is configured; outputs it.
    public static bool TryGetSpoofPlatform(out Platforms platform)
    {
        platform = default;
        if (!Utils.StringToPlatformType(MalumMenu.spoofPlatform.Value, out Platforms? parsed) || parsed == null)
            return false;
        platform = (Platforms)parsed;
        return true;
    }

    // Applies the spoofed platform and the matching platform-specific fields the server expects.
    public static void Apply(PlatformSpecificData data, Platforms platform)
    {
        if (data == null) return;

        data.Platform = platform;

        switch (platform)
        {
            case Platforms.StandaloneWin10:
                data.PlatformName = "TESTNAME";
                data.XboxPlatformId = 2584878536129841;
                data.PsnPlatformId = 0;
                break;

            case Platforms.Xbox:
                // Xbox requires a real-looking gamertag (3-16 chars) and a valid XUID.
                data.PlatformName = "Major Nelson";
                data.XboxPlatformId = 2584878536129841;
                data.PsnPlatformId = 0;
                break;

            case Platforms.Playstation:
                data.PlatformName = "";
                data.XboxPlatformId = 0;
                // A real PSN account id is 14-20 digits; 0 got caught as a spoof (BetterAmongUs checks the length,
                // and Hydra's own check wants it non-zero)
                data.PsnPlatformId = 8203594176452839017;
                break;

            case Platforms.Switch:
                data.PlatformName = "Sus";
                data.XboxPlatformId = 0;
                data.PsnPlatformId = 0;
                break;

            default:
                // PC / mobile / Starlight send no additional platform-specific data.
                data.PlatformName = "TESTNAME";
                data.XboxPlatformId = 0;
                data.PsnPlatformId = 0;
                break;
        }
    }
}

[HarmonyPatch(typeof(Constants), nameof(Constants.GetPlatformData))]
public static class Constants_GetPlatformData
{
    // Primary hook: GetPlatformData is the source the game reads the local platform from when it
    // builds the data it sends. A fresh object is returned so toggling the spoof off restores the
    // real platform instead of leaving a mutated cached instance behind.
    public static void Postfix(ref PlatformSpecificData __result)
    {
        if (!PlatformSpoofHelper.TryGetSpoofPlatform(out Platforms platform)) return;

        var data = new PlatformSpecificData();
        PlatformSpoofHelper.Apply(data, platform);
        __result = data;
    }
}

[HarmonyPatch(typeof(PlatformSpecificData), nameof(PlatformSpecificData.Serialize))]
public static class PlatformSpecificData_Serialize_Spoof
{
    // Belt-and-suspenders: also cover the serialize path in case the game serializes a
    // PlatformSpecificData that didn't come through GetPlatformData.
    public static void Prefix(PlatformSpecificData __instance)
    {
        if (!PlatformSpoofHelper.TryGetSpoofPlatform(out Platforms platform)) return;

        PlatformSpoofHelper.Apply(__instance, platform);
    }
}

[HarmonyPatch(typeof(AmongUs.InnerNet.GameDataMessages.RpcSetLevelMessage), nameof(AmongUs.InnerNet.GameDataMessages.RpcSetLevelMessage.SerializeRpcValues))]
public static class RpcSetLevelMessage_SerializeRpcValues
{
    // Prefix patch of RpcSetLevelMessage.SerializeRpcValues to spoof player level from Malum config
    public static bool Prefix(Hazel.MessageWriter msg)
    {
        if (uint.TryParse(MalumMenu.spoofLevel.Value, out uint level) && level >= 1 && level <= 100001)
        {
            msg.WritePacked(level - 1);
            if (PlayerControl.LocalPlayer != null)
            {
                PlayerControl.LocalPlayer.SetLevel(level - 1);
            }
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Start))]
public static class PlayerControl_Start_LevelSpoof
{
    public static void Postfix(PlayerControl __instance)
    {
        if (__instance != null && __instance.AmOwner)
        {
            if (uint.TryParse(MalumMenu.spoofLevel.Value, out uint level) && level >= 1 && level <= 100001)
            {
                __instance.SetLevel(level - 1);
                if (__instance.Data != null)
                {
                    __instance.Data.PlayerLevel = level - 1;
                }
            }
        }
    }
}

[HarmonyPatch(typeof(FreeChatInputField), nameof(FreeChatInputField.UpdateCharCount))]
public static class FreeChatInputField_UpdateCharCount
{
    // Postfix patch of FreeChatInputField.UpdateCharCount to change how charCountText displays
    public static void Postfix(FreeChatInputField __instance)
    {
        if (__instance == null || __instance.textArea == null || __instance.textArea.text == null || __instance.charCountText == null) return;

        // Update charCountText to account for the raised (120) characterLimit
        int length = __instance.textArea.text.Length;
        __instance.charCountText.SetText($"{length}/{__instance.textArea.characterLimit}");
        UpdateColor(__instance);
    }

    // Also called while the chat is open, so switching Dark Mode Chat changes it right away
    public static void UpdateColor(FreeChatInputField __instance)
    {
        if (__instance == null || __instance.textArea == null || __instance.textArea.text == null || __instance.charCountText == null) return;

        int length = __instance.textArea.text.Length;
        if (length < 90) // Under 75%
        {
            __instance.charCountText.color = CheatToggles.chatDarkMode ? new Color(0.93f, 0.93f, 0.96f, 1f) : Color.black;
        }
        else if (length < 120) // Under 100%
        {
            __instance.charCountText.color = new Color(1f, 1f, 0f, 1f);
        }
        else // Over or equal to 100%
        {
            __instance.charCountText.color = Color.red;
        }
    }
}

[HarmonyPatch(typeof(ChatBubble), nameof(ChatBubble.SetName))]
public static class ChatBubble_SetName
{
    public static void Postfix(ChatBubble __instance)
	{
        MalumESP.ChatNametags(__instance);

        // Re-capture the send-time dead state here, not only in ChatController.AddChat. Bubbles are pooled, so
        // a message that bypasses AddChat (e.g. the game's meeting vote-reveal lines) reuses a GameObject that
        // may still carry a previous DEAD sender's ghost flag, which would wrongly grey an ALIVE player's
        // message. SetName runs whenever a bubble is (re)assigned a player, so recording here keeps the flag
        // in sync with whoever the bubble currently belongs to.
        if (__instance != null)
            MalumESP.RecordChatSendState(__instance, __instance.playerInfo != null && __instance.playerInfo.IsDead);
    }
}

[HarmonyPatch(typeof(ChatBubble), nameof(ChatBubble.SetColorblindText))]
public static class ChatBubble_SetColorblindText
{
    public static void Postfix(ChatBubble __instance)
    {
        MalumESP.UpdateChatBubbleColorTag(__instance);
    }
}


[HarmonyPatch(typeof(SystemInfo), nameof(SystemInfo.deviceUniqueIdentifier), MethodType.Getter)]
public static class SystemInfo_deviceUniqueIdentifier_Getter
{
    private static string _cachedSpoofedId;

    // Postfix patch of SystemInfo.deviceUniqueIdentifier Getter method
    // Made to hide the user's real unique deviceId by generating a random fake one
    public static void Postfix(ref string __result)
    {
        if (!MalumMenu.spoofDeviceId.Value) return;

        if (string.IsNullOrEmpty(_cachedSpoofedId))
        {
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            _cachedSpoofedId = BitConverter.ToString(bytes).Replace("-", "").ToLower();
        }

        __result = _cachedSpoofedId;
    }
}

[HarmonyPatch(typeof(DisconnectPopup), nameof(DisconnectPopup.DoShow))]
public static class DisconnectPopup_DoShow
{
    // Postfix patch of DisconnectPopup.DoShow to copy lobby code to clipboard on disconnect
    public static void Postfix(DisconnectPopup __instance)
    {
        if (!CheatToggles.copyLobbyCodeOnDisconnect) return;

        // Only when we're leaving a game we actually joined. A failed join ("Could not find the game...") never
        // joined anything, so copying here used to wipe the code the user had just pasted (or copy an old one).
        if (!AmongUsClient_OnGameJoined.joinedSinceLastPopup || string.IsNullOrEmpty(AmongUsClient_OnGameJoined.lastGameIdString)) return;
        AmongUsClient_OnGameJoined.joinedSinceLastPopup = false;

        GUIUtility.systemCopyBuffer = AmongUsClient_OnGameJoined.lastGameIdString;

        if (__instance._textArea != null && !StreamerMode.IsOn)
        {
            __instance.SetText(__instance._textArea.text + "\n\n<size=60%>Lobby code has been copied to the clipboard</size>");
        }
    }
}

[HarmonyPatch(typeof(PlayerBanData), nameof(PlayerBanData.BanMinutesLeft), MethodType.Getter)]
public static class PlayerBanData_BanMinutesLeft_Getter
{
    // Postfix patch of PlayerBanData.BanMinutesLeft Getter method to remove disconnect penalty
    public static void Postfix(PlayerBanData __instance, ref int __result)
    {
        if (!CheatToggles.avoidPenalties) return;

        __instance.BanPoints = 0f; // Removes all BanPoints
        __result = 0; // Removes all BanMinutes
    }
}

[HarmonyPatch(typeof(FullAccount), nameof(FullAccount.CanSetCustomName))]
public static class FullAccount_CanSetCustomName
{
    // Prefix patch of FullAccount.CanSetCustomName to allow the usage of custom names
    public static void Prefix(ref bool canSetName)
    {
        if (Guest.Playing) return;
        if (CheatToggles.unlockFeatures)
        {
            canSetName = true;
        }
    }
}

[HarmonyPatch(typeof(AccountManager), nameof(AccountManager.CanPlayOnline))]
public static class AccountManager_CanPlayOnline
{
    // Prefix patch of AccountManager.CanPlayOnline to allow online games
    public static void Postfix(ref bool __result)
    {
        if (Guest.Playing) return;
        if (CheatToggles.unlockFeatures)
        {
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.JoinGame))]
public static class InnerNetClient_JoinGame
{
    // Prefix patch of InnerNetClient.JoinGame to allow online games
    public static void Prefix()
    {
        if (Guest.Playing) return;
        if (CheatToggles.unlockFeatures && DataManager.Player?.Account != null)
        {
            DataManager.Player.Account.LoginStatus = EOSManager.AccountLoginStatus.LoggedIn;
        }
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.CheckTaskCompletion))]
public static class GameManager_CheckTaskCompletion
{
    // Prefix patch of GameManager.CheckTaskCompletion to prevent a running game from ending
    public static bool Prefix(ref bool __result)
    {
        if (!MalumLevelLoop.blockGameEnd) return true;

        __result = false;

        return false;
    }
}

[HarmonyPatch(typeof(Mushroom), nameof(Mushroom.FixedUpdate))]
public static class Mushroom_FixedUpdate
{
    public static void Postfix(Mushroom __instance)
    {
        MalumESP.SporeCloudVision(__instance);
    }
}

[HarmonyPatch(typeof(DoorBreakerGame), nameof(DoorBreakerGame.Start))]
public static class DoorBreakerGame_Start
{
    // Prefix patch of DoorBreakerGame.Start to automatically open a door when the player interacts with it
    public static bool Prefix(DoorBreakerGame __instance)
    {
        if (!CheatToggles.autoOpenDoorsOnUse) return true;

        DoorsHandler.OpenDoor(__instance.MyDoor);
        __instance.MyDoor.SetDoorway(true);
        __instance.Close();

        return false;
    }
}

[HarmonyPatch(typeof(DoorCardSwipeGame), nameof(DoorCardSwipeGame.Begin))]
public static class DoorCardSwipeGame_Begin
{
    // Prefix patch of DoorCardSwipeGame.Begin to automatically open a door when the player interacts with it
    public static bool Prefix(DoorCardSwipeGame __instance)
    {
        if (!CheatToggles.autoOpenDoorsOnUse) return true;

        DoorsHandler.OpenDoor(__instance.MyDoor);
        __instance.MyDoor.SetDoorway(true);
        __instance.Close();

        return false;
    }
}

[HarmonyPatch(typeof(MushroomDoorSabotageMinigame), nameof(MushroomDoorSabotageMinigame.Begin))]
public static class MushroomDoorSabotageMinigame_Begin
{
    // Prefix patch of MushroomDoorSabotageMinigame.Begin to automatically open a door when the player interacts with it
    public static bool Prefix(MushroomDoorSabotageMinigame __instance)
    {
        if (!CheatToggles.autoOpenDoorsOnUse) return true;

        __instance.FixDoorAndCloseMinigame();

        return false;
    }
}

// Roles > Impostor > Allow Tasks: vanilla consoles reject Impostor interaction (AllowImpostor == false),
// so force it true while the toggle is on. This only unlocks the interaction prompt / minigame locally
// (no RPC is sent), letting an Impostor "do" tasks to blend in. Whether a completion actually networks is
// still governed by PlayerControl_RpcCompleteTask_Patch, which only lets it through when we're the host.
[HarmonyPatch(typeof(Console), nameof(Console.CanUse))]
public static class Console_CanUse_ImpostorTasksPatch
{
    public static void Prefix(Console __instance)
    {
        if (!CheatToggles.impostorTasks || __instance == null) return;

        var lp = PlayerControl.LocalPlayer;
        if (lp != null && lp.myTasks != null) __instance.AllowImpostor = true;
    }
}

[HarmonyPatch(typeof(Console), nameof(Console.CanUse))]
public static class Console_CanUse_MedScanPatch
{
    public static void Postfix(Console __instance, NetworkedPlayerInfo pc, ref bool canUse, ref bool couldUse, ref float __result)
    {
        if (!CheatToggles.enableMedScan) return;
        if (PlayerControl.LocalPlayer == null || pc != PlayerControl.LocalPlayer.Data) return;
        if (PlayerControl.LocalPlayer.Data.IsDead) return;
        if (__instance == null || __instance.TaskTypes == null) return;

        bool isMedScan = false;
        for (int i = 0; i < __instance.TaskTypes.Length; i++)
        {
            if (__instance.TaskTypes[i] == TaskTypes.SubmitScan)
            {
                isMedScan = true;
                break;
            }
        }

        if (isMedScan)
        {
            Vector2 playerPos = PlayerControl.LocalPlayer.GetTruePosition();
            Vector2 consolePos = __instance.transform.position;
            float dist = Vector2.Distance(playerPos, consolePos);
            couldUse = true;
            if (dist <= __instance.UsableDistance)
            {
                canUse = true;
                __result = dist;
            }
        }
    }
}

[HarmonyPatch(typeof(Console), nameof(Console.Use))]
public static class Console_Use_MedScanPatch
{
    public static bool Prefix(Console __instance)
    {
        if (!CheatToggles.enableMedScan) return true;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null || PlayerControl.LocalPlayer.Data.IsDead) return true;
        if (__instance == null || __instance.TaskTypes == null) return true;

        bool isMedScan = false;
        for (int i = 0; i < __instance.TaskTypes.Length; i++)
        {
            if (__instance.TaskTypes[i] == TaskTypes.SubmitScan)
            {
                isMedScan = true;
                break;
            }
        }

        if (isMedScan)
        {
            // If the local player already has a real SubmitScan task assigned and not completed, let vanilla handle it
            PlayerTask existingTask = __instance.FindTask(PlayerControl.LocalPlayer);
            if (existingTask != null && existingTask.TaskType == TaskTypes.SubmitScan && !existingTask.IsComplete)
            {
                return true;
            }

            if (Minigame.Instance != null) return false;

            PlayerTask scanTaskPrefab = FindScanTaskPrefab();

            if (scanTaskPrefab != null && scanTaskPrefab.MinigamePrefab != null)
            {
                var normTask = scanTaskPrefab.TryCast<NormalPlayerTask>();
                if (normTask != null)
                {
                    normTask.taskStep = 0;
                }

                var minigame = UnityEngine.Object.Instantiate<Minigame>(scanTaskPrefab.MinigamePrefab);
                minigame.transform.SetParent(Camera.main.transform, false);
                minigame.transform.localPosition = new Vector3(0f, 0f, -50f);
                minigame.Console = __instance;
                minigame.Begin(scanTaskPrefab);
            }
            else
            {
                Utils.ForceSetScanner(PlayerControl.LocalPlayer, true);
            }

            return false;
        }

        return true;
    }

    private static PlayerTask FindScanTaskPrefab()
    {
        if (ShipStatus.Instance == null) return null;

        if (ShipStatus.Instance.SpecialTasks != null)
        {
            for (int i = 0; i < ShipStatus.Instance.SpecialTasks.Count; i++)
            {
                var task = ShipStatus.Instance.SpecialTasks[i];
                if (task != null && task.TaskType == TaskTypes.SubmitScan) return task;
            }
        }

        if (ShipStatus.Instance.LongTasks != null)
        {
            for (int i = 0; i < ShipStatus.Instance.LongTasks.Count; i++)
            {
                var task = ShipStatus.Instance.LongTasks[i];
                if (task != null && task.TaskType == TaskTypes.SubmitScan) return task;
            }
        }

        if (ShipStatus.Instance.CommonTasks != null)
        {
            for (int i = 0; i < ShipStatus.Instance.CommonTasks.Count; i++)
            {
                var task = ShipStatus.Instance.CommonTasks[i];
                if (task != null && task.TaskType == TaskTypes.SubmitScan) return task;
            }
        }

        if (ShipStatus.Instance.ShortTasks != null)
        {
            for (int i = 0; i < ShipStatus.Instance.ShortTasks.Count; i++)
            {
                var task = ShipStatus.Instance.ShortTasks[i];
                if (task != null && task.TaskType == TaskTypes.SubmitScan) return task;
            }
        }

        var allTasks = ShipStatus.Instance.GetAllTasks();
        if (allTasks != null)
        {
            for (int i = 0; i < allTasks.Count; i++)
            {
                var task = allTasks[i];
                if (task != null && task.TaskType == TaskTypes.SubmitScan) return task;
            }
        }

        return null;
    }
}

[HarmonyPatch(typeof(MedScanMinigame), nameof(MedScanMinigame.Begin))]
public static class MedScanMinigame_Begin_Patch
{
    public static void Postfix(MedScanMinigame __instance)
    {
        if (!CheatToggles.enableMedScan) return;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;
        if (__instance == null) return;

        // Fresh scan starting: clear any stale "finished" mark (instance IDs can be reused
        // after the old minigame object is destroyed) so this one runs normally.
        MedScanMinigame_FixedUpdate_Patch.FinishedScans.Remove(__instance.GetInstanceID());

        // For fake scans, __instance.medscan might be null because the prefab wasn't initialized with a real MedScanSystem console.
        // We MUST assign it to prevent WalkToOffset from throwing a NullReferenceException and getting the player stuck.
        if (__instance.medscan == null && ShipStatus.Instance != null && ShipStatus.Instance.Systems != null)
        {
            if (ShipStatus.Instance.Systems.ContainsKey(SystemTypes.MedBay))
            {
                __instance.medscan = ShipStatus.Instance.Systems[SystemTypes.MedBay].TryCast<MedScanSystem>();
            }
        }

        bool hasRealTask = false;
        if (PlayerControl.LocalPlayer.myTasks != null)
        {
            foreach (var t in PlayerControl.LocalPlayer.myTasks)
            {
                if (t != null && t.TaskType == TaskTypes.SubmitScan && !t.IsComplete)
                {
                    if (t == __instance.MyTask)
                    {
                        hasRealTask = true;
                        break;
                    }
                }
            }
        }

        if (!hasRealTask && __instance.MyNormTask != null)
        {
            __instance.MyNormTask.taskStep = 0;
        }
    }
}

[HarmonyPatch(typeof(MedScanMinigame), nameof(MedScanMinigame.FixedUpdate))]
public static class MedScanMinigame_FixedUpdate_Patch
{
    // Instance IDs of faked scans we've already finished (nulled tasks + called Close()).
    // Once a scan is in here we must NEVER let the vanilla FixedUpdate run on it again:
    // during the close animation the scanner releases, our CurrentUser guard stops matching,
    // and vanilla would dereference the MyNormTask we nulled -> NullReferenceException spam.
    // Cleared per-instance when a new scan Begins (ids can be reused after the object dies).
    internal static readonly HashSet<int> FinishedScans = new HashSet<int>();

    // How long (seconds) a faked scan runs before we close it. Kept a touch under the
    // real medbay scan length so we close BEFORE vanilla reaches its own end-of-scan
    // cycle - otherwise vanilla gets one frame to reset/restart the fill (a visible
    // "blip" at the end of the animation). The bar is ~visually full by here anyway.
    private const float ScanCloseTime = 9.0f;

    // Mark a faked scan as finished so no later FixedUpdate hands control back to vanilla.
    // Clear-before-add keeps the just-added id present even when we trim the set.
    internal static void MarkFinished(MedScanMinigame mg)
    {
        if (mg == null) return;
        if (FinishedScans.Count > 64) FinishedScans.Clear(); // keep it tiny
        FinishedScans.Add(mg.GetInstanceID());
    }

    public static bool Prefix(MedScanMinigame __instance)
    {
        if (!CheatToggles.enableMedScan) return true;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return true;
        if (__instance == null) return true;

        // Already finished this faked scan: never hand control back to vanilla (it would
        // deref the tasks we nulled). Just let it finish its close animation untouched.
        if (FinishedScans.Contains(__instance.GetInstanceID())) return false;

        bool hasRealTask = false;
        if (PlayerControl.LocalPlayer.myTasks != null)
        {
            foreach (var t in PlayerControl.LocalPlayer.myTasks)
            {
                if (t != null && t.TaskType == TaskTypes.SubmitScan && !t.IsComplete)
                {
                    if (t == __instance.MyTask)
                    {
                        hasRealTask = true;
                        break;
                    }
                }
            }
        }

        if (!hasRealTask)
        {
            if (__instance.medscan != null && __instance.medscan.CurrentUser != PlayerControl.LocalPlayer.PlayerId)
            {
                __instance.medscan.CurrentUser = PlayerControl.LocalPlayer.PlayerId;
            }

            if (__instance.medscan != null && __instance.medscan.CurrentUser == PlayerControl.LocalPlayer.PlayerId)
            {
                if (__instance.ScanTimer == 0f)
                {
                    // Allow the normal RPC to be sent so other players see the visual rings!
                    PlayerControl.LocalPlayer.RpcSetScanner(true);
                    PlayerControl.LocalPlayer.SetScanner(true, 0); // ensure local applies
                    __instance.ScanTimer += 0.0001f;
                }

                if (__instance.ScanTimer + Time.fixedDeltaTime >= ScanCloseTime)
                {
                    // Mark finished FIRST so no later teardown frame runs vanilla on the
                    // minigame after we null its tasks below. (Our Close prefix also marks
                    // it, which is what covers manual / early closes.)
                    MarkFinished(__instance);

                    // Nullify tasks so vanilla Close() doesn't call NextStep() on a fake task.
                    __instance.MyTask = null;
                    __instance.MyNormTask = null;

                    __instance.Close(); // Call vanilla Close() to properly unfreeze the UI!

                    return false; // Skip original FixedUpdate only on the final frame
                }

                return true; // Let original FixedUpdate run to walk us onto the pad & animate
            }
        }

        return true;
    }
}

[HarmonyPatch(typeof(MedScanMinigame), nameof(MedScanMinigame.Close))]
public static class MedScanMinigame_Close_Patch
{
    public static void Prefix(MedScanMinigame __instance)
    {
        if (!CheatToggles.enableMedScan) return;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;
        if (__instance == null) return;

        bool hasRealTask = false;
        if (PlayerControl.LocalPlayer.myTasks != null)
        {
            foreach (var t in PlayerControl.LocalPlayer.myTasks)
            {
                if (t != null && t.TaskType == TaskTypes.SubmitScan && !t.IsComplete)
                {
                    if (t == __instance.MyTask)
                    {
                        hasRealTask = true;
                        break;
                    }
                }
            }
        }

        if (!hasRealTask)
        {
            // Mark finished BEFORE nulling: this close (manual X, walking away, or our own
            // auto-complete) starts the teardown frames, and once the tasks are null any
            // vanilla FixedUpdate on this minigame would NRE. The FixedUpdate prefix checks
            // this set and skips vanilla for the rest of the minigame's life.
            MedScanMinigame_FixedUpdate_Patch.MarkFinished(__instance);

            // Nullify tasks before vanilla Close() runs so it skips NextStep()
            __instance.MyTask = null;
            __instance.MyNormTask = null;
            // We allow vanilla Close() to run completely so it cleans up the UI and unfreezes the player!
            // RpcUpdateSystem is blocked by our ShipStatus_RpcUpdateSystem_Patch.
        }
    }
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcCompleteTask))]
public static class PlayerControl_RpcCompleteTask_Patch
{
    public static bool Prefix(PlayerControl __instance, uint idx)
    {
        if (__instance != PlayerControl.LocalPlayer) return true;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return true;

        // If local player is an Impostor, never send RpcCompleteTask (instant kick by server anticheat) -
        // EXCEPT when we're the host with Roles > Impostor > Allow Tasks on. As host we're the authority and
        // no external anticheat can kick us, so an Impostor's task completions are permitted to register.
        if (PlayerControl.LocalPlayer.Data.Role != null && PlayerControl.LocalPlayer.Data.Role.IsImpostor)
        {
            bool hostAllowTasks = CheatToggles.impostorTasks
                && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
            if (!hostAllowTasks) return false;
        }

        // Fix logic bug: allow valid tasks to be completed, block if tasks is null or index is out of bounds
        if (PlayerControl.LocalPlayer.myTasks == null || idx >= PlayerControl.LocalPlayer.myTasks.Count)
        {
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.RpcUpdateSystem), typeof(SystemTypes), typeof(byte))]
public static class ShipStatus_RpcUpdateSystem_Patch
{
    public static bool Prefix(SystemTypes systemType, byte amount)
    {
        if (!CheatToggles.enableMedScan) return true;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return true;
        if (systemType != SystemTypes.MedBay) return true;

        // Block if Impostor (anticheat immediately kicks Impostors sending system updates for Medbay)
        if (PlayerControl.LocalPlayer.Data.Role != null && PlayerControl.LocalPlayer.Data.Role.IsImpostor)
        {
            return false;
        }

        // Check if player has an actual uncompleted Medbay scan task
        bool hasRealTask = false;
        if (PlayerControl.LocalPlayer.myTasks != null)
        {
            for (int i = 0; i < PlayerControl.LocalPlayer.myTasks.Count; i++)
            {
                var t = PlayerControl.LocalPlayer.myTasks[i];
                if (t != null && t.TaskType == TaskTypes.SubmitScan && !t.IsComplete)
                {
                    hasRealTask = true;
                    break;
                }
            }
        }

        // Block RpcUpdateSystem if this is a faked scan
        if (!hasRealTask)
        {
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(IntroCutscene), "CoBegin")]
public static class IntroCutscene_CoBegin
{
    // Prefix patch of IntroCutscene.CoBegin to force the LocalPlayer's role to a specified role
    public static void Prefix()
    {
        if (!Utils.isHost || !CheatToggles.forcedRole.HasValue) return;
        if (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;

        var forcedRole = CheatToggles.forcedRole.Value;

        // If LocalPlayer already has the forced role, do nothing
        if (PlayerControl.LocalPlayer.Data.RoleType == forcedRole)
        {
            return;
        }

        // Find a player with the forced role to swap roles with (excluding Devs)
        PlayerControl roleSwapTarget = null;
        if (PlayerControl.AllPlayerControls != null)
        {
            foreach (var player in PlayerControl.AllPlayerControls)
            {
                if (player == null || player.Data == null || player.Data.RoleType != forcedRole) continue;
                roleSwapTarget = player;
                break;
            }
        }

        var roleManager = DestroyableSingleton<RoleManager>.Instance;
        if (roleManager != null)
        {
            // Cache the original role before overwriting it for the swap target
            RoleTypes originalRole = RoleTypes.Crewmate;
            if (PlayerControl.LocalPlayer.Data != null)
                originalRole = PlayerControl.LocalPlayer.Data.RoleType;

            roleManager.SetRole(PlayerControl.LocalPlayer, forcedRole);

            if (roleSwapTarget != null)
            {
                roleManager.SetRole(roleSwapTarget, originalRole);
            }
        }
    }
}

[HarmonyPatch(typeof(GameContainer), nameof(GameContainer.SetupGameInfo))]
public static class GameContainer_SetupGameInfo
{
    // Postfix patch of GameContainer.SetupGameInfo to show more information when finding a game:
    // host name (e.g. Astral), lobby code (e.g. KLHCEG), host platform (e.g. Epic), and lobby age in minutes (e.g. 4:20)
    public static void Postfix(GameContainer __instance)
    {
        if (!CheatToggles.seeLobbyInfo) return;

        // The Crewmate icon gets aligned properly with this
        if (__instance == null || __instance.gameListing == null || __instance.capacity == null) return;

        var separator = "---------------";
        var trueHostName = string.IsNullOrEmpty(__instance.gameListing.TrueHostName) ? "" : $"Host: {__instance.gameListing.TrueHostName}";

        var age = (int)__instance.gameListing.Age;
        var lobbyTime = $"Age: {age / 60}:{(age % 60 < 10 ? "0" : "")}{age % 60}";
        // Lobbies close after a fixed time unless the host extends them; past that the time left can't be known.
        int left = (int)LobbyTimerEstimate.LobbyLengthSeconds - age;
        lobbyTime += left > 0 ? $" (closes ~{left / 60}:{left % 60:00})" : " (extended)";

        var platform = Utils.PlatformTypeToString(__instance.gameListing.Platform);

        // Sets the text of the capacity field to include the new information
        __instance.capacity.text = $"<size=40%>{separator}\n{trueHostName}\n{__instance.capacity.text}\n" +
                                   $"<#fb0>{GameCode.IntToGameName(__instance.gameListing.GameId)}</color>\n" +
                                   $"<#b0f>{platform}</color>\n{lobbyTime}\n{separator}</size>";
    }
}

[HarmonyPatch(typeof(BanMenu), nameof(BanMenu.SetVisible))]
public static class BanMenu_SetVisible
{
    // Prefix patch of BanMenu.SetVisible to always show kick and ban buttons as host
    public static bool Prefix(BanMenu __instance, bool show)
    {
        if (!Utils.isHost) return true;

        show &= PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data != null;

        if (__instance.BanButton != null) __instance.BanButton.gameObject.SetActive(true);
        if (__instance.KickButton != null) __instance.KickButton.gameObject.SetActive(true);
        if (__instance.MenuButton != null) __instance.MenuButton.gameObject.SetActive(show);

        return false;
    }
}

[HarmonyPatch(typeof(IGameOptionsExtensions), nameof(IGameOptionsExtensions.GetAdjustedNumImpostors))]
public static class IGameOptionsExtensions_GetAdjustedNumImpostors
{
    // Prefix patch of IGameOptionsExtensions.GetAdjustedNumImpostors to remove impostor limits
    public static bool Prefix(IGameOptions __instance, ref int __result)
    {
        if (!CheatToggles.noOptionsLimits) return true;

        if (GameOptionsManager.Instance != null && GameOptionsManager.Instance.CurrentGameOptions != null)
        {
            __result = GameOptionsManager.Instance.CurrentGameOptions.NumImpostors;
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(PlayerPurchasesData), nameof(PlayerPurchasesData.GetPurchase))]
public static class PlayerPurchasesData_GetPurchase
{
    // Postfix patch of PlayerPurchasesData.GetPurchase to unlock all cosmetics
    public static void Postfix(ref bool __result)
    {
        if (!CheatToggles.freeCosmetics) return;

        __result = true;
    }
}

[HarmonyPatch]
public static class PassiveUiElement_Patches
{
    // A press that starts on one of our windows belongs to the menu until just after it's released, even if the
    // window is gone by then. The game clicks most buttons when the mouse is RELEASED, and a window's close
    // button hides it during that same click - so without this the game button under the close button got the
    // release and clicked "through" the window that just closed. Tracked from raw input every frame
    // (MenuUI.Update + the patches, whichever runs first), not only when the game happens to call a button.
    private static bool _pressOnMenu;
    private static int _trackedFrame = -1;
    private static int _blockUntilFrame = -100;
    private static float _blockUntilTime;
    private const int FramesAfterRelease = 3;
    private const float SecondsAfterRelease = 0.12f;

    private static Vector2 MousePosition()
    {
        // Input.mousePosition has a bottom-left origin: flip Y for GUI coordinates (top-left origin)
        return new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
    }

    public static void Track()
    {
        int frame = Time.frameCount;
        if (frame == _trackedFrame) return;
        _trackedFrame = frame;

        if (MalumMenu.isPanicked)
        {
            _pressOnMenu = false;
            return;
        }

        bool down = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
        bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1);
        if (down && IsOverMenu(MousePosition())) _pressOnMenu = true;
        if (_pressOnMenu && !held)
        {
            _pressOnMenu = false;
            _blockUntilFrame = frame + FramesAfterRelease;
            _blockUntilTime = Time.unscaledTime + SecondsAfterRelease;
        }
    }

    // True while the game must not see the mouse: it's over a menu window, or the current press (or one that
    // just ended) started on one.
    public static bool ShouldBlock()
    {
        if (MalumMenu.isPanicked) return false;
        Track();
        if (_pressOnMenu) return true;
        if (Time.frameCount <= _blockUntilFrame || Time.unscaledTime < _blockUntilTime) return true;
        return IsOverMenu(MousePosition());
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PassiveButton), nameof(PassiveButton.ReceiveClickDown))]
    [HarmonyPatch(typeof(PassiveButton), nameof(PassiveButton.ReceiveClickUp))]
    [HarmonyPatch(typeof(PassiveButton), nameof(PassiveButton.ReceiveRepeatDown))]   // hold-to-repeat buttons click from here
    [HarmonyPatch(typeof(PassiveButton), nameof(PassiveButton.ReceiveMouseOver))]
    [HarmonyPatch(typeof(GameOptionButton), nameof(GameOptionButton.ReceiveClickDown))]
    [HarmonyPatch(typeof(GameOptionButton), nameof(GameOptionButton.ReceiveClickUp))]
    [HarmonyPatch(typeof(GameOptionButton), nameof(GameOptionButton.ReceiveMouseOver))]
    [HarmonyPatch(typeof(SlideBar), nameof(SlideBar.ReceiveClickDrag))]
    [HarmonyPatch(typeof(Scrollbar), nameof(Scrollbar.ReceiveClickDrag))]
    [HarmonyPatch(typeof(Scroller), nameof(Scroller.ReceiveClickDown))]
    [HarmonyPatch(typeof(Scroller), nameof(Scroller.ReceiveClickUp))]
    [HarmonyPatch(typeof(Scroller), nameof(Scroller.ReceiveClickDrag))]
    [HarmonyPatch(typeof(Scroller), nameof(Scroller.UpdateScrollBars))]
    [HarmonyPatch(typeof(ButtonBehavior), nameof(ButtonBehavior.Update))]          // older buttons that click from their own Update

    // Prefix patch for all classes that inherit from PassiveUiElement to prevent clicks from going through Malum's UI
    public static bool Prefix() => !ShouldBlock();

    // Every window and overlay that can be on screen, each with the same rule it uses to draw itself.
    // Cached per frame: ButtonBehavior.Update and Scroller.UpdateScrollBars ask once per instance per frame.
    private static int _overFrame = -1;
    private static Vector2 _overPos;
    private static bool _overResult;

    private static bool IsOverMenu(Vector2 mousePosition)
    {
        if (_overFrame == Time.frameCount && _overPos == mousePosition) return _overResult;
        _overFrame = Time.frameCount;
        _overPos = mousePosition;
        _overResult = ComputeOverMenu(mousePosition);
        return _overResult;
    }

    // Drawn this frame or the last couple (OnGUI runs after Update, so the latest draw is a frame old)
    private static bool DrawnRecently(int frame) => Time.frameCount - frame <= 2;

    private static bool Over(bool shown, Rect windowRect, string scaleKey, Vector2 mousePosition)
        => shown && UIHelpers.ScaledWindowRect(windowRect, CheatToggles.GetWindowScale(scaleKey)).Contains(mousePosition);

    private static bool ComputeOverMenu(Vector2 mousePosition)
    {
        // Main window: scaled by Menu Scale around its top-left corner
        if (MenuUI.isGUIActive && UIHelpers.ScaledWindowRect(MenuUI.windowRect, MenuUI.uiScale).Contains(mousePosition))
            return true;

        Rect hydraRect = MenuUI.GetHydraRect();
        if (hydraRect != Rect.zero && hydraRect.Contains(mousePosition))
            return true;

        // The Hydralum Scripting console (optional add-on; its rect is empty while it's hidden).
        if (ScriptingAddon.ConsoleContains(mousePosition))
            return true;

        // Pop-out windows: each draws when its toggle is on and the menu is open (or kept open)
        bool subwindowsAllowed = MenuUI.isGUIActive || (MalumMenu.menuKeepSubwindowsOpen != null && MalumMenu.menuKeepSubwindowsOpen.Value);
        if (subwindowsAllowed)
        {
            if (Over(CheatToggles.showConsole, ConsoleUI.windowRect, "Console", mousePosition)) return true;
            if (Over(CheatToggles.showDebugConsole, DebugUI.windowRect, "RPCConsole", mousePosition)) return true;
            if (Over(CheatToggles.showDoorsMenu, DoorsUI.windowRect, "Doors", mousePosition)) return true;
            if (Over(CheatToggles.showProtectMenu, ProtectUI.windowRect, "Protect", mousePosition)) return true;
            if (Over(CheatToggles.showHostSettings, HostSettingsUI.windowRect, "HostSettings", mousePosition)) return true;
            if (Over(CheatToggles.showGameButtons, GameButtonsUI.windowRect, "GameButtons", mousePosition)) return true;
            if (Over(CheatToggles.showMainMenuLook, MainMenuUI.windowRect, "MainMenu", mousePosition)) return true;
            if (Over(CheatToggles.showTasksMenu, TasksUI.windowRect, "Tasks", mousePosition)) return true;
            if (Over(CheatToggles.showChatLog, ChatLogUI.windowRect, "ChatLog", mousePosition)) return true;
            if (Over(CheatToggles.showWindowScales, WindowScalesUI.windowRect, "WindowScales", mousePosition)) return true;
            if (Over(CheatToggles.showKeybindSettings, KeybindsUI.windowRect, "Keybinds", mousePosition)) return true;
        }

        // Overlays with their own buttons: Match Replay and the radar
        if (DrawnRecently(ReplayUI.ScreenRectFrame) && ReplayUI.ScreenRect.Contains(mousePosition))
            return true;
        if (DrawnRecently(RadarUI.WindowRectFrame) && RadarUI.WindowRect.Contains(mousePosition))
            return true;

        try
        {
            if (CheatToggles.showWardrobeOverlay)
            {
                var wardrobe = PlayerCustomizationMenu.Instance;
                if (wardrobe != null && wardrobe.gameObject != null && wardrobe.gameObject.activeInHierarchy)
                {
                    if (UIHelpers.ScaledWindowRect(InventoryOutfitsUI.windowRect, CheatToggles.GetWindowScale("Wardrobe")).Contains(mousePosition))
                        return true;
                }
            }
        }
        catch { }

        return false;
    }
}


