using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MalumMenu;
public static class MalumESP
{
    private static bool _freecamActive;
    private static bool _resolutionChangeNeeded;
    public static void SporeCloudVision(Mushroom mushroom)
    {
        if (CheatToggles.noShadows)
        {
            // Change the Z axis position of spore clouds as to make players appear above them
            mushroom.sporeMask.transform.position = new Vector3(mushroom.sporeMask.transform.position.x, mushroom.sporeMask.transform.position.y, -1);
            return;
        }

        // Normal Z axis position: 5f
        mushroom.sporeMask.transform.position = new Vector3(mushroom.sporeMask.transform.position.x, mushroom.sporeMask.transform.position.y, 5f);
    }

    public static bool IsFullbrightActive()
    {
        // Fullbright is automatically activated when being a ghost, zooming out, spectating other players, or "freecamming"
        // This is done to avoid issues with shadows
        if (CheatToggles.noShadows) return true;
        if (PlayerControl.LocalPlayer?.Data != null && PlayerControl.LocalPlayer.Data.IsDead) return true;
        if (Camera.main == null) return false;
        if (Camera.main.orthographicSize > 3f) return true;
        var cam = Camera.main.gameObject.GetComponent<FollowerCamera>();
        if (cam != null && cam.Target != PlayerControl.LocalPlayer) return true;
        return false;
    }

    public static bool IsMouseOverActiveMenuGUI()
    {
        var mousePos = Input.mousePosition;
        var guiMousePos = new Vector2(mousePos.x, Screen.height - mousePos.y);

        if (MenuUI.isGUIActive && MenuUI._windowRect.Contains(guiMousePos))
        {
            return true;
        }

        bool keepOpen = MalumMenu.menuKeepSubwindowsOpen?.Value ?? false;
        bool subwindowsActive = !MalumMenu.isPanicked && (MenuUI.isGUIActive || keepOpen);
        if (subwindowsActive)
        {
            if (CheatToggles.showConsole && UIHelpers.ScaledWindowRect(ConsoleUI.windowRect, CheatToggles.GetWindowScale("Console")).Contains(guiMousePos)) return true;
            if (CheatToggles.showDebugConsole && UIHelpers.ScaledWindowRect(DebugUI.windowRect, CheatToggles.GetWindowScale("RPCConsole")).Contains(guiMousePos)) return true;
            if (CheatToggles.showDoorsMenu && UIHelpers.ScaledWindowRect(DoorsUI.windowRect, CheatToggles.GetWindowScale("Doors")).Contains(guiMousePos)) return true;
            if (CheatToggles.showProtectMenu && UIHelpers.ScaledWindowRect(ProtectUI.windowRect, CheatToggles.GetWindowScale("Protect")).Contains(guiMousePos)) return true;
            if (CheatToggles.showHostSettings && UIHelpers.ScaledWindowRect(HostSettingsUI.windowRect, CheatToggles.GetWindowScale("HostSettings")).Contains(guiMousePos)) return true;
            if (CheatToggles.showGameButtons && UIHelpers.ScaledWindowRect(GameButtonsUI.windowRect, CheatToggles.GetWindowScale("GameButtons")).Contains(guiMousePos)) return true;
            if (CheatToggles.showMainMenuLook && UIHelpers.ScaledWindowRect(MainMenuUI.windowRect, CheatToggles.GetWindowScale("MainMenu")).Contains(guiMousePos)) return true;
            if (CheatToggles.showTasksMenu && UIHelpers.ScaledWindowRect(TasksUI.windowRect, CheatToggles.GetWindowScale("Tasks")).Contains(guiMousePos)) return true;
            if (CheatToggles.showChatLog && UIHelpers.ScaledWindowRect(ChatLogUI.windowRect, CheatToggles.GetWindowScale("ChatLog")).Contains(guiMousePos)) return true;
            if (CheatToggles.showWindowScales && UIHelpers.ScaledWindowRect(WindowScalesUI.windowRect, CheatToggles.GetWindowScale("WindowScales")).Contains(guiMousePos)) return true;
            if (CheatToggles.showKeybindSettings && UIHelpers.ScaledWindowRect(KeybindsUI.windowRect, CheatToggles.GetWindowScale("Keybinds")).Contains(guiMousePos)) return true;
        }

        if (CheatToggles.showWardrobeOverlay && UIHelpers.ScaledWindowRect(InventoryOutfitsUI.windowRect, CheatToggles.GetWindowScale("Wardrobe")).Contains(guiMousePos)) return true;

        // The Hydralum Scripting console (optional add-on).
        if (ScriptingAddon.ConsoleContains(guiMousePos)) return true;

        var hydraRect = MenuUI.GetHydraRect();
        if (hydraRect.width > 0 && hydraRect.Contains(guiMousePos))
        {
            return true;
        }

        var devMenuRect = MenuUI.GetDevMenuRect();
        if (devMenuRect.width > 0 && devMenuRect.Contains(guiMousePos))
        {
            return true;
        }

        // The on-screen radar: clicks there drive the radar (door buttons / right-click TP), not world-TP.
        if (CheatToggles.radar && RadarUI.WindowRect.width > 0 && RadarUI.WindowRect.Contains(guiMousePos))
        {
            return true;
        }

        return false;
    }

    private static bool IsMatchInfoGuideActive()
    {
        try
        {
            var guideType = System.Type.GetType("MatchInfoGuide, Assembly-CSharp") ?? System.Type.GetType("MatchInfoGuide");
            if (guideType != null)
            {
                var instanceProp = guideType.GetProperty("Instance");
                if (instanceProp != null)
                {
                    var instance = instanceProp.GetValue(null, null);
                    if (instance != null)
                    {
                        var activeProp = guideType.GetProperty("IsActive") ?? guideType.GetProperty("isActive");
                        if (activeProp != null)
                        {
                            var val = activeProp.GetValue(instance, null);
                            if (val is bool b) return b;
                        }
                    }
                }
            }
        }
        catch { }
        return false;
    }

    public static void ZoomOut(HudManager hudManager)
    {
        if (Camera.main == null || hudManager == null) return;

        if (CheatToggles.zoomOut)
        {
            bool lobbyBusy = Utils.isLobby && (
                (FriendsListUI.Instance != null && FriendsListUI.Instance.IsOpen) ||
                (GameStartManager.InstanceExists && GameStartManager.Instance.LobbyInfoPane != null && GameStartManager.Instance.LobbyInfoPane.LobbyViewSettingsPane != null && GameStartManager.Instance.LobbyInfoPane.LobbyViewSettingsPane.gameObject.activeSelf) ||
                (GameStartManager.InstanceExists && GameStartManager.Instance.RulesEditPanel != null && GameStartManager.Instance.RulesEditPanel.gameObject.activeSelf)
            );
            bool isWardrobeOpen = PlayerCustomizationMenu.Instance != null && PlayerCustomizationMenu.Instance.gameObject != null && PlayerCustomizationMenu.Instance.gameObject.activeInHierarchy;
            if (IsMouseOverActiveMenuGUI() || (hudManager.Chat != null && hudManager.Chat.IsOpenOrOpening) || IsMatchInfoGuideActive() || isWardrobeOpen || lobbyBusy) return;

            _resolutionChangeNeeded = true;

            if (Input.GetAxis("Mouse ScrollWheel") < 0f) // Zoom out
            {
                // Both the main camera and the UI camera need to be adjusted
                Camera.main.orthographicSize++;
                hudManager.UICamera.orthographicSize++;

                // Utils.AdjustResolution() seems to be needed to properly sync the game's UI after a change in orthographicSize
                Utils.AdjustResolution();
            }
            else if (Input.GetAxis("Mouse ScrollWheel") > 0f)
            {
                // Zoom in
                if (!(Camera.main.orthographicSize > 3f)) return; // Never go below the default orthographicSize: 3f

                Camera.main.orthographicSize--;
                hudManager.UICamera.orthographicSize--;

                Utils.AdjustResolution();
            }
        }
        else
        {
            // orthographicSize is reset to default value: 3f
            Camera.main.orthographicSize = 3f;
            hudManager.UICamera.orthographicSize = 3f;

            // Utils.AdjustResolution() is invoked one last time to prevent issues with UI
            if (_resolutionChangeNeeded)
            {
                Utils.AdjustResolution();
                _resolutionChangeNeeded = false;
            }
        }
    }

    // True when Among Us's own Colorblind mode is on. While it is, the game draws each player's colour
    // name (e.g. "Red") beneath them, so we lift our nametags a bit to stop them overlapping it.
    private static bool IsColorBlindMode()
    {
        try
        {
            var settings = AmongUs.Data.DataManager.Settings;
            return settings != null && settings.Accessibility != null && settings.Accessibility.ColorBlindMode;
        }
        catch { return false; }
    }

    // Meeting name tags: rebuilt 10 times a second, not every frame (same memory reason as the in-game tags)
    private static float _nextMeetingTags;

    public static void MeetingNametags(MeetingHud meetingHud)
    {
        float now = Time.unscaledTime;
        if (now < _nextMeetingTags) return;
        _nextMeetingTags = now + NametagInterval;
        if (meetingHud == null || meetingHud.playerStates == null) return;

        foreach (var playerState in meetingHud.playerStates)
        {
            if (playerState == null || playerState.NameText == null) continue;

            try
            {
                // Fetch the NetworkedPlayerInfo of each playerState
                byte targetId = PlayerVoteAreaHelper.GetPlayerId(playerState);
                var data = GameData.Instance != null ? GameData.Instance.GetPlayerById(targetId) : null;
                if (data == null || data.Disconnected) continue;

                string playerName = data.PlayerName ?? (data.DefaultOutfit != null ? data.DefaultOutfit.PlayerName : "");
                if (string.IsNullOrEmpty(playerName)) continue;

                // Update the player's nametag appropriately (friend code, if enabled, stacks on top)
                string meetingTag = Utils.GetNameTag(data, playerName);
                string fcMeetingTag = Utils.GetFriendCodeTag(data);
                if (!string.IsNullOrEmpty(fcMeetingTag)) meetingTag = fcMeetingTag + "\n" + meetingTag;
                playerState.NameText.text = meetingTag;

                // Move and resize the nametag to prevent it overlapping with colorblind text.
                // Extra lift while the game's Colorblind mode shows the colour name under the avatar.
                float cbY = IsColorBlindMode() ? 0.06f : 0f;
                if (CheatToggles.seeRoles && CheatToggles.seePlayerInfo)
                {
                    playerState.NameText.transform.localPosition = new Vector3(0.33f, 0.08f + cbY, 0f);
                    playerState.NameText.transform.localScale = new Vector3(0.75f, 0.75f, 0.75f);
                }
                else if (CheatToggles.seeRoles || CheatToggles.seePlayerInfo)
                {
                    playerState.NameText.transform.localPosition = new Vector3(0.3384f, 0.1125f + cbY, -0.1f);
                    playerState.NameText.transform.localScale = new Vector3(0.9f, 1f, 1f);
                }
                else
                {
                    // Reset the position and scale of the nametag to default values
                    playerState.NameText.transform.localPosition = new Vector3(0.3384f, 0.0311f + cbY, -0.1f);
                    playerState.NameText.transform.localScale = new Vector3(0.9f, 1f, 1f);
                }
            }
            catch { }
        }
    }

    // Name tags are rebuilt 10 times a second per player instead of every frame. Building one makes several new
    // strings (and reading nameText.text back makes another), and doing that for every player at 100+ fps filled
    // memory fast enough to force a garbage-collection pause every few seconds: the regular in-game stutter.
    private const float NametagInterval = 0.1f;
    private sealed class NametagState { public float Next; public int LinesAbove; }
    private static readonly Dictionary<System.IntPtr, NametagState> _nametagStates = new();

    // Returns true on the frames this player's tag was rebuilt (10 times a second), so the caller can run its
    // other slow-changing per-player work on the same beat.
    public static bool PlayerNametags(PlayerPhysics playerPhysics)
    {
        try
        {
            // Every read of a game object's field makes a new wrapper object (memory), so read each one once
            var player = playerPhysics != null ? playerPhysics.myPlayer : null;
            if (player == null) return false;

            System.IntPtr key = player.Pointer;
            if (!_nametagStates.TryGetValue(key, out var state))
            {
                if (_nametagStates.Count > 64) _nametagStates.Clear();   // players from old lobbies
                state = new NametagState();
                _nametagStates[key] = state;
            }

            float now = Time.unscaledTime;
            if (now < state.Next)
            {
                // Between rebuilds the name only needs re-lifting if the game moved it (rare)
                return false;
            }
            state.Next = now + NametagInterval;

            if (player.cosmetics == null || player.Data == null) return true;

            string playerName = playerPhysics.myPlayer.CurrentOutfit != null ? playerPhysics.myPlayer.CurrentOutfit.PlayerName : playerPhysics.myPlayer.Data.PlayerName;
            if (string.IsNullOrEmpty(playerName)) playerName = playerPhysics.myPlayer.Data.PlayerName ?? "";

            string nameTag = Utils.GetNameTag(playerPhysics.myPlayer.Data, playerName);

            // Friend Code ESP: stack the player's friend code on top of the nametag.
            string fcTag = Utils.GetFriendCodeTag(playerPhysics.myPlayer.Data);
            if (!string.IsNullOrEmpty(fcTag)) nameTag = fcTag + "\n" + nameTag;

            // Kill Cooldown ESP: stack the impostor's cooldown / "Ready" on top of the nametag.
            string killCd = KillCooldownEsp.GetLabel(playerPhysics.myPlayer);
            if (!string.IsNullOrEmpty(killCd)) nameTag = killCd + "\n" + nameTag;

            // Guardian Angel Protect Cooldown ESP: stack the GA's protect cooldown / "Ready" on top of the nametag.
            string protectCd = GuardianAngelEsp.GetLabel(playerPhysics.myPlayer);
            if (!string.IsNullOrEmpty(protectCd)) nameTag = protectCd + "\n" + nameTag;

            // Advanced Role Cooldown ESP: per-role ability cooldowns (kill/viper/shapeshift/disappear/vent),
            // colour-coded and stacked. Suppresses the standalone Kill label while on, so they don't double up.
            string advCd = AdvancedRoleCooldownEsp.GetLabel(playerPhysics.myPlayer);
            if (!string.IsNullOrEmpty(advCd)) nameTag = advCd + "\n" + nameTag;

            // Self Invisibility tag: while networked invisibility is active, stack a client-side marker
            // above our own avatar so it's obvious at a glance that we're currently hidden. Only we see
            // this - everyone else can't see our avatar at all - and it's purely local (sends nothing).
            // Shown whenever MalumInvisibility is actually running (lobby or game).
            if (playerPhysics.myPlayer.AmOwner && MalumInvisibility.IsActive && !StreamerMode.IsOn)
                nameTag = "<color=#8EC6FF><size=70%>INVISIBLE</size></color>\n" + nameTag;

            // See Vanished Phantoms: mark a vanished Phantom so it's clear others can't see them right now.
            if (CheatToggles.seeVanishedPhantoms && !playerPhysics.myPlayer.AmOwner && IsVanishedPhantom(playerPhysics.myPlayer))
                nameTag = "<color=#B58CFF><size=70%>VANISHED</size></color>\n" + nameTag;

            // Only push the name when it actually changed: SetName marshals a new game-side string every call,
            // and this runs for every player every frame.
            var nt = playerPhysics.myPlayer.cosmetics.nameText;
            if (nt == null || nt.text != nameTag) playerPhysics.myPlayer.cosmetics.SetName(nameTag);

            // Move the nameText up to prevent it overlapping with colorblind text or character sprite.
            if (playerPhysics.myPlayer.cosmetics.nameText != null)
            {
                // The player's own name is always the last line of nameTag; everything else (gem tag,
                // player info, role, friend code, kill/protect cooldown) stacks above it. Lift by one step
                // per line above the name so the name stays at a consistent height however tall the stack
                // gets - otherwise extra lines (e.g. friend code or cooldowns on top of role + info) drop the name into
                // the character sprite and, with Colorblind mode on, into the colour-name text beneath it.
                int linesAbove = 0;
                for (int i = 0; i < nameTag.Length; i++) if (nameTag[i] == '\n') linesAbove++;
                state.LinesAbove = linesAbove;

                // Extra lift while the game's Colorblind mode shows the colour name under the player.
                float cbY = IsColorBlindMode() ? 0.11f : 0f;

                playerPhysics.myPlayer.cosmetics.nameText.transform.localPosition =
                    new Vector3(0f, linesAbove * 0.093f + cbY, 0f);
            }
        }
        catch { }
        return true;
    }

    public static void UpdateChatBubbleColorTag(ChatBubble chatBubble)
    {
        if (chatBubble == null || chatBubble.ColorBlindName == null || chatBubble.playerInfo == null) return;

        try
        {
            if (CheatToggles.chatColorTags)
            {
                int colorId = chatBubble.playerInfo.DefaultOutfit != null 
                    ? chatBubble.playerInfo.DefaultOutfit.ColorId 
                    : (chatBubble.playerInfo.Object != null && chatBubble.playerInfo.Object.CurrentOutfit != null 
                        ? chatBubble.playerInfo.Object.CurrentOutfit.ColorId 
                        : 0);

                string colorName = "";
                if (Palette.ColorNames != null && colorId >= 0 && colorId < Palette.ColorNames.Length)
                {
                    colorName = TranslationController.Instance != null
                        ? TranslationController.Instance.GetString(Palette.ColorNames[colorId])
                        : Palette.ColorNames[colorId].ToString();
                }

                if (!string.IsNullOrEmpty(colorName))
                {
                    if (chatBubble.ColorBlindName.gameObject != null)
                    {
                        chatBubble.ColorBlindName.gameObject.SetActive(true);
                    }
                    chatBubble.ColorBlindName.enabled = true;
                    chatBubble.ColorBlindName.text = colorName;
                }
            }
            else if (AmongUs.Data.DataManager.Settings?.Accessibility != null && !AmongUs.Data.DataManager.Settings.Accessibility.ColorBlindMode)
            {
                if (chatBubble.ColorBlindName.gameObject != null)
                {
                    chatBubble.ColorBlindName.gameObject.SetActive(false);
                }
            }
        }
        catch { }
    }

    private const float GameMessageOffset = 0.233f;   // how far below the name the game puts a message

    public static void ChatNametags(ChatBubble chatBubble)
    {
        try
        {
            if (chatBubble == null || chatBubble.NameText == null) return;

            // Update colorblind text under avatar in chat bubble
            UpdateChatBubbleColorTag(chatBubble);

            // Let the name + tags wrap onto multiple lines instead of being clipped when long.
            // The bubble is sized below to grow tall enough to fit the wrapped name plus the
            // message, so the two don't overlap.
            chatBubble.NameText.enableWordWrapping = true;

            // Update the player's nametag appropriately
            string plainName = chatBubble.NameText.text;
            if (chatBubble.playerInfo != null)
            {
                chatBubble.NameText.text = Utils.GetNameTag(chatBubble.playerInfo, chatBubble.NameText.text, true) + Utils.GetChatExtras(chatBubble.playerInfo);
            }

            if (_bubbleTexts.Count > 300) _bubbleTexts.Clear();   // bubbles of earlier lobbies
            _bubbleTexts[chatBubble.gameObject.GetInstanceID()] = new BubbleText { Name = chatBubble.NameText.text, PlainName = plainName };

            // Dark mode: recolor the bubble and flip the text so it stays readable. Applied both
            // ways (bubbles are pooled/reused, so we can't leave a stale dark bubble behind).
            bool dark = CheatToggles.chatDarkMode;
            if (chatBubble.Background != null)
                chatBubble.Background.color = dark ? new Color(0.13f, 0.13f, 0.16f, 1f) : Color.white;
            if (chatBubble.TextArea != null)
                chatBubble.TextArea.color = dark ? new Color(0.93f, 0.93f, 0.96f, 1f) : Color.black;
            // Name base colour is WHITE in both modes - vanilla chat names are plain white (kept legible by
            // the game's outline), NOT the player's body colour and NOT the old forced black. Only inline
            // colours from GetNameTag - See Roles (role colour) or Name Tag Colors (body colour) - override
            // it, so with both of those off, every name is white (impostors included).
            chatBubble.NameText.color = Color.white;

            LayoutBubble(chatBubble);
        }
        catch { }
    }

    // Sizes a bubble to fit its (possibly wrapped) nametag and message, and places the message under the name
    private static void LayoutBubble(ChatBubble chatBubble)
    {
        if (chatBubble.Background != null && chatBubble.TextArea != null)
        {
            chatBubble.NameText.ForceMeshUpdate(true, true);
            float nameH = chatBubble.NameText.GetNotDumbRenderedHeight();
            float textH = chatBubble.TextArea.GetNotDumbRenderedHeight();

            chatBubble.Background.size = new Vector2(5.52f, 0.2f + nameH + textH);
            if (chatBubble.MaskArea != null)
            {
                chatBubble.MaskArea.size = chatBubble.Background.size - new Vector2(0f, 0.03f);
            }

            // A one-line name keeps the game's own spacing. Only a name that wrapped pushes the message
            // down, so they don't overlap.
            // Computed from the name's position each time (absolute, so it can't drift on
            // pooled/reused bubbles). The name is top-anchored, so it grows downward.
            Vector3 namePos = chatBubble.NameText.transform.localPosition;
            Vector3 textPos = chatBubble.TextArea.transform.localPosition;
            bool wrapped = chatBubble.NameText.textInfo != null && chatBubble.NameText.textInfo.lineCount > 1;
            textPos.y = namePos.y - (wrapped ? nameH + 0.02f : GameMessageOffset);
            chatBubble.TextArea.transform.localPosition = textPos;
        }
    }

    // What a bubble says with and without the menu's tags and timestamp, by the bubble's instance id, so Streamer
    // Mode can clean the messages that were already in the chat, and put them back when it's turned off
    private sealed class BubbleText { public string Name, PlainName, Message, PlainMessage; }
    private static readonly Dictionary<int, BubbleText> _bubbleTexts = new();

    public static void ShowOldChatTags(bool show)
    {
        try
        {
            if (!HudManager.InstanceExists) return;
            ChatController chat = HudManager.Instance.Chat;
            if (chat == null || chat.scroller == null || chat.scroller.Inner == null) return;

            bool any = false;
            for (int i = 0; i < chat.scroller.Inner.childCount; i++)
            {
                ChatBubble bubble = chat.scroller.Inner.GetChild(i).GetComponent<ChatBubble>();
                if (bubble == null || bubble.NameText == null || bubble.TextArea == null) continue;
                if (!_bubbleTexts.TryGetValue(bubble.gameObject.GetInstanceID(), out BubbleText known)) continue;

                // Only if it still says what it did: the game reuses bubbles for its own notes
                if (bubble.NameText.text != (show ? known.PlainName : known.Name)) continue;

                if (!show)
                {
                    known.Message = bubble.TextArea.text;
                    known.PlainMessage = ChatController_AddChat.WithoutTimestamp(known.Message);
                }
                bubble.NameText.text = show ? known.Name : known.PlainName;
                string message = show ? known.Message : known.PlainMessage;
                if (message != null) bubble.TextArea.text = message;

                bubble.TextArea.ForceMeshUpdate(true, true);
                LayoutBubble(bubble);
                bubble.AlignChildren();
                any = true;
            }
            if (any) chat.AlignAllBubbles();
        }
        catch (System.Exception e) { MalumMenu.Log.LogWarning("Old chat tags: " + e.Message); }
    }

    // Fades a chat bubble when its sender was a ghost (dead) AT THE MOMENT THEY SENT IT, so ghost/dead chat
    // reads as translucent and is easy to tell apart from living players' messages. Only touches alpha, so it
    // stacks with Dark Mode's recolouring. Runs every frame from ChatController.Update, so it's correct even
    // on pooled/reused bubbles.
    private const float GhostChatAlpha = 0.45f;
    private static float _maskAlpha = 0.13f;   // the game's own, read from a bubble before it's changed

    // Send-time dead-state per bubble, keyed by the bubble GameObject's stable Unity instance id. We must key
    // off send time rather than the sender's CURRENT IsDead: otherwise a message typed while alive would
    // retroactively turn into a ghost message the instant that player is voted out / killed (worst on the
    // host, who applies the death first). Recorded once per message in ChatController.AddChat; pooled bubbles
    // reuse the same GameObject, so re-recording on reuse keeps the map bounded to the pool size.
    private static readonly Dictionary<int, bool> _chatSentAsGhost = new();

    // Called from the ChatController.AddChat postfix for every incoming message, for the freshly-added bubble.
    public static void RecordChatSendState(ChatBubble chatBubble, bool sentAsGhost)
    {
        if (chatBubble == null) return;
        try { _chatSentAsGhost[chatBubble.gameObject.GetInstanceID()] = sentAsGhost; }
        catch { }
        ChatController_Update.MarkChatChanged();   // restyle the chat for the next few frames
    }

    public static void ApplyGhostChatStyle(ChatBubble chatBubble)
    {
        if (chatBubble == null) return;

        try
        {
            // Decide whether this bubble should read as a ghost (dead-at-send-time) message:
            //  - Living owner right now -> NEVER a ghost message. This is the fix for the grey bubble landing
            //    on a living player's message: the game reuses pooled bubbles for its own vote-reveal notes
            //    and for living players, and a stale recorded "true" from the bubble's previous DEAD owner
            //    must not grey out the living player who now owns it.
            //  - Dead owner now -> use the recorded send-time state, so a message they typed while ALIVE isn't
            //    retroactively greyed the instant they die; only assume ghost when we have no record.
            //  - Unknown owner -> trust the recorded state, else treat as not-ghost.
            bool hasRecord = _chatSentAsGhost.TryGetValue(chatBubble.gameObject.GetInstanceID(), out bool recorded);
            bool sentAsGhost;
            if (chatBubble.playerInfo == null)
                sentAsGhost = hasRecord && recorded;
            else if (!chatBubble.playerInfo.IsDead)
                sentAsGhost = false;
            else
                sentAsGhost = hasRecord ? recorded : true;

            // Re-apply the Dark Mode colours every frame, not only in SetName: the game can repaint a bubble's
            // background white after SetName, which left light (dark-mode) text on a white bubble - a "white
            // overlay" with the message invisible. Only the bubble BACKGROUND is greyed for ghost messages; the
            // name, message text and avatar keep their full colour. Applied both ways (bubbles are pooled/reused).
            bool dark = CheatToggles.chatDarkMode;
            if (chatBubble.Background != null)
            {
                var c = dark ? new Color(0.13f, 0.13f, 0.16f, 1f) : Color.white;
                c.a = sentAsGhost ? GhostChatAlpha : 1f;
                if (chatBubble.Background.color != c) chatBubble.Background.color = c;
            }
            // The game draws a faint white box behind every bubble, which shows as light corners on dark ones
            if (chatBubble.MaskArea != null)
            {
                var m = chatBubble.MaskArea.color;
                if (m.a > 0f) _maskAlpha = m.a;
                float a = dark ? 0f : _maskAlpha;
                if (m.a != a) { m.a = a; chatBubble.MaskArea.color = m; }
            }
            if (chatBubble.TextArea != null)
            {
                var t = dark ? new Color(0.93f, 0.93f, 0.96f, 1f) : Color.black;
                if (chatBubble.TextArea.color != t) chatBubble.TextArea.color = t;
            }

            // Keep the red "dead" X on messages sent while dead; hide it on messages sent while alive.
            if (chatBubble.Xmark != null && chatBubble.Xmark.gameObject.activeSelf != sentAsGhost)
                chatBubble.Xmark.gameObject.SetActive(sentAsGhost);
        }
        catch { }
    }

    // See Vanished Phantoms: a Phantom that has vanished is shown to us half see-through (the way impostors and
    // ghosts already see one), with a VANISHED tag over their name. Purely local - nothing is sent.
    //
    // How the game hides them (PlayerControl.SetInvisibility, checked in the game code): for a living crewmate it
    // sets PlayerControl.shouldAppearInvisible = true, invisibilityAlpha = 0 and Visible = false. The Visible
    // property itself is "cosmetics visible AND NOT shouldAppearInvisible", so setting Visible = true does nothing
    // while vanished. PhantomRole.isInvisible is only kept up to date on the Phantom's own client. So: detect with
    // shouldAppearInvisible, and show the cosmetics layer directly (leaving the game's flag alone, so the game still
    // treats them as vanished). Turning this off calls SetInvisibility(true) so the game re-hides them itself.
    private static readonly HashSet<byte> _revealedPhantoms = new HashSet<byte>();

    public static bool IsVanishedPhantom(PlayerControl p)
    {
        if (p == null || p.Data == null || p.Data.IsDead) return false;
        if (p.shouldAppearInvisible) return true;
        var phantom = p.Data.Role != null ? p.Data.Role.TryCast<PhantomRole>() : null;
        return phantom != null && phantom.isInvisible;
    }

    public static void SeeVanishedPhantomsCheat(PlayerPhysics playerPhysics)
    {
        if (!CheatToggles.seeVanishedPhantoms && _revealedPhantoms.Count == 0) return;   // nothing to do or undo

        try
        {
            var p = playerPhysics.myPlayer;
            if (p == null || p.AmOwner) return;

            bool vanished = IsVanishedPhantom(p);
            if (vanished && CheatToggles.seeVanishedPhantoms && !MalumMenu.isPanicked && !p.inVent)
            {
                if (p.cosmetics != null)
                {
                    if (!p.cosmetics.Visible) p.cosmetics.Visible = true;
                    p.invisibilityAlpha = 0.5f;
                    p.cosmetics.SetPhantomRoleAlpha(0.5f);
                }
                _revealedPhantoms.Add(p.PlayerId);
            }
            else if (_revealedPhantoms.Remove(p.PlayerId) && vanished)
            {
                p.SetInvisibility(true); // hand them back to the game's own invisibility
            }
        }
        catch { }
    }

    // Runs every frame while on (the game hides ghosts again every frame), and for one second after it's turned
    // off so they get hidden again; otherwise it touches nothing (each game-object read makes memory).
    private static float _seeGhostsOffSince = -1f;

    public static void SeeGhostsCheat(PlayerPhysics playerPhysics)
    {
        if (CheatToggles.seeGhosts) _seeGhostsOffSince = -1f;
        else if (_seeGhostsOffSince < 0f) _seeGhostsOffSince = Time.unscaledTime;
        else if (Time.unscaledTime - _seeGhostsOffSince > 1f) return;

        try
        {
            var player = playerPhysics.myPlayer;
            if (player == null) return;
            var data = player.Data;
            if (data != null && data.IsDead && !PlayerControl.LocalPlayer.Data.IsDead)
            {
                player.Visible = CheatToggles.seeGhosts;
            }
        }
        catch { }
    }

    public static void FreecamCheat()
    {
        try
        {
            if (CheatToggles.freecam)
            {
                if (Camera.main == null || !PlayerControl.LocalPlayer) return;

                // Disable FollowerCamera once freecam is enabled
                if (!_freecamActive)
                {
                    var folCam = Camera.main.gameObject.GetComponent<FollowerCamera>();
                    if (folCam != null)
                    {
                        folCam.enabled = false;
                        folCam.Target = null;
                    }

                    _freecamActive = true;
                }

                // Prevent the player from moving while in freecam
                PlayerControl.LocalPlayer.moveable = false;

                // Get keyboard input
                var movement = new Vector3(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"), 0.0f);

                // Change the camera's position depending on the keyboard input
                Camera.main.transform.position = Camera.main.transform.position + movement * 10f * Time.deltaTime;
            }
            else
            {
                // Re-enable FollowerCamera & movement once freecam is disabled
                if (!_freecamActive) return;
                if (PlayerControl.LocalPlayer) PlayerControl.LocalPlayer.moveable = true;
                if (Camera.main != null)
                {
                    var folCam = Camera.main.gameObject.GetComponent<FollowerCamera>();
                    if (folCam != null)
                    {
                        folCam.enabled = true;
                        folCam.SetTarget(PlayerControl.LocalPlayer);
                    }
                }
                _freecamActive = false;
            }
        }
        catch { }
    }

    private static bool _ventEspLabelsDirty = true; // true at start so a stale label from a previous run is cleared once
    private const float VentArrowInterval = 0.2f;
    private static float _nextVentArrowCheck;

    public static void VentESPCheat()
    {
        try
        {
            // Stray arrows are only looked for a few times a second: going through every vent and its buttons each
            // frame makes memory. With Vent ESP off and nothing to clean up, that is all there is to do.
            bool checkArrows = Time.unscaledTime >= _nextVentArrowCheck;
            if (!CheatToggles.ventEsp && !_ventEspLabelsDirty && !checkArrows) return;

            var ship = ShipStatus.Instance;
            if (ship == null || ship.AllVents == null || PlayerControl.AllPlayerControls == null) return;

            var allVents = ship.AllVents;
            if (checkArrows) _nextVentArrowCheck = Time.unscaledTime + VentArrowInterval;

            var ventingPlayers = new List<PlayerControl>();
            if (CheatToggles.ventEsp)
            {
                var allPlayers = PlayerControl.AllPlayerControls;
                for (int i = 0; i < allPlayers.Count; i++)
                {
                    var p = allPlayers[i];
                    if (p == null || !p.inVent) continue;
                    var data = p.Data;
                    if (data != null && !data.IsDead && !data.Disconnected) ventingPlayers.Add(p);
                }
            }

            // Only touch the per-vent ESP labels (transform.Find + GetComponent on every vent, which allocates)
            // while the ESP has something to show, plus one cleanup pass right after it stops.
            bool espActive = CheatToggles.ventEsp && ventingPlayers.Count > 0;
            bool touchLabels = espActive || _ventEspLabelsDirty;
            _ventEspLabelsDirty = espActive;
            if (!touchLabels && !checkArrows) return;

            bool localInVent = PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.inVent;
            Vent currentLocalVent = Vent.currentVent;

            for (int vIdx = 0; vIdx < allVents.Length; vIdx++)
            {
                var vent = allVents[vIdx];
                if (vent == null || vent.gameObject == null || vent.transform == null) continue;

                // Hide stray navigation arrow buttons if local player is not actively inside this vent
                var buttons = checkArrows && (!localInVent || currentLocalVent != vent) ? vent.Buttons : null;
                if (buttons != null)
                {
                    for (int b = 0; b < buttons.Length; b++)
                    {
                        var btn = buttons[b];
                        var btnObj = btn != null ? btn.gameObject : null;
                        if (btnObj != null && btnObj.activeSelf) btnObj.SetActive(false);
                    }
                }

                if (!touchLabels) continue;

                var textTransform = vent.transform.Find("VentEspText");
                GameObject textObj = textTransform != null ? textTransform.gameObject : null;
                TMPro.TextMeshPro tmp = textObj != null ? textObj.GetComponent<TMPro.TextMeshPro>() : null;

                if (!CheatToggles.ventEsp || ventingPlayers.Count == 0)
                {
                    if (textObj != null && textObj.activeSelf) textObj.SetActive(false);
                    if (vent.myRend != null && vent.myRend.color != Color.white) vent.myRend.color = Color.white;
                    continue;
                }

                var occupants = new List<PlayerControl>();
                for (int pIdx = 0; pIdx < ventingPlayers.Count; pIdx++)
                {
                    var p = ventingPlayers[pIdx];
                    if (p != null && Vector2.Distance(p.transform.position, vent.transform.position) < 1.5f)
                    {
                        occupants.Add(p);
                    }
                }

                if (occupants.Count == 0)
                {
                    if (textObj != null && textObj.activeSelf) textObj.SetActive(false);
                    if (vent.myRend != null && vent.myRend.color != Color.white) vent.myRend.color = Color.white;
                    continue;
                }

                if (textObj == null)
                {
                    textObj = new GameObject("VentEspText");
                    textObj.transform.SetParent(vent.transform, false);
                    textObj.transform.localPosition = new Vector3(0f, 0.55f, -10f);
                    textObj.transform.localScale = Vector3.one;

                    tmp = textObj.AddComponent<TMPro.TextMeshPro>();
                    tmp.fontSize = 2.2f;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;
                }
                else if (tmp == null)
                {
                    tmp = textObj.GetComponent<TMPro.TextMeshPro>() ?? textObj.AddComponent<TMPro.TextMeshPro>();
                    tmp.fontSize = 2.2f;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;
                }

                // Ensure it always renders above all walls, shadows, and room objects
                if (PlayerControl.LocalPlayer?.cosmetics?.nameText != null)
                {
                    tmp.font = PlayerControl.LocalPlayer.cosmetics.nameText.font;
                    tmp.fontSharedMaterial = PlayerControl.LocalPlayer.cosmetics.nameText.fontSharedMaterial;
                    tmp.sortingLayerID = PlayerControl.LocalPlayer.cosmetics.nameText.sortingLayerID;
                }
                tmp.sortingOrder = 32767;
                textObj.transform.localPosition = new Vector3(0f, 0.55f, -10f);

                var lines = new List<string>();
                for (int oIdx = 0; oIdx < occupants.Count; oIdx++)
                {
                    var occ = occupants[oIdx];
                    if (occ == null || occ.Data == null) continue;

                    int colorId = occ.Data.DefaultOutfit != null 
                        ? occ.Data.DefaultOutfit.ColorId 
                        : (occ.CurrentOutfit != null ? occ.CurrentOutfit.ColorId : 0);

                    string colorName = "";
                    if (Palette.ColorNames != null && colorId >= 0 && colorId < Palette.ColorNames.Length)
                    {
                        colorName = TranslationController.Instance != null 
                            ? TranslationController.Instance.GetString(Palette.ColorNames[colorId]) 
                            : Palette.ColorNames[colorId].ToString();
                    }

                    string colorHex = (Palette.PlayerColors != null && colorId >= 0 && colorId < Palette.PlayerColors.Length)
                        ? ColorUtility.ToHtmlStringRGB(Palette.PlayerColors[colorId])
                        : "FFFFFF";

                    string playerName = occ.Data.PlayerName ?? (occ.Data.DefaultOutfit != null ? occ.Data.DefaultOutfit.PlayerName : "Player");
                    string roleName = occ.Data.RoleType.ToString();
                    string roleHex = occ.Data.Role != null ? ColorUtility.ToHtmlStringRGB(occ.Data.Role.TeamColor) : "00FFFF";

                    lines.Add($"<color=#{colorHex}>{playerName}</color> <color=#FFAA00>[{colorName}]</color>\n<size=80%><color=#{roleHex}>{roleName}</color></size>");
                }

                tmp.text = string.Join("\n", lines);
                if (!textObj.activeSelf) textObj.SetActive(true);
                if (vent.myRend != null) vent.myRend.color = new Color(1f, 0.45f, 0.45f, 1f);
            }
        }
        catch { }
    }
}
