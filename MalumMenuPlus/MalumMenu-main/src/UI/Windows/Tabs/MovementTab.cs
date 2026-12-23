using UnityEngine;
using System;

namespace MalumMenu;

public class MovementTab : ITab
{
    // One shared no-wrap label style (a new style every frame made throwaway memory while the menu was open)
    private static GUIStyle _noWrapLabel;
    private static System.IntPtr _noWrapSkin;
    private static GUIStyle NoWrapLabel()
    {
        var label = GUI.skin.label;
        if (_noWrapLabel == null || _noWrapSkin != label.Pointer)
        {
            _noWrapSkin = label.Pointer;
            _noWrapLabel = new GUIStyle(label) { wordWrap = false };
        }
        return _noWrapLabel;
    }

    public string name => "Self";

    private bool _isTypingFriendCode;

    public void Draw()
    {
        GUILayout.BeginHorizontal();

        GUILayout.BeginVertical(GUILayout.Width(MenuUI.windowWidth * 0.425f));

        DrawGeneral();

        GUILayout.Space(15);

        DrawSpeed();

        GUILayout.Space(15);

        DrawTeleport();

        GUILayout.Space(15);

        DrawHandAnimations();

        GUILayout.Space(15);

        DrawAccount();

        GUILayout.EndVertical();

        GUILayout.BeginVertical();

        DrawTeleportLocations();

        GUILayout.EndVertical();

        GUILayout.EndHorizontal();
    }

    private void DrawGeneral()
    {
        // No wrapping, so each note stays on one line beside its toggle
        var noteStyle = NoWrapLabel();

        GUILayout.BeginHorizontal();
        CheatToggles.invisibility = GUILayout.Toggle(CheatToggles.invisibility, " Invisibility");
        GUILayout.Label("<size=11><color=#888888>(Teleports you off the map)</color></size>", noteStyle);
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        CheatToggles.disco = GUILayout.Toggle(CheatToggles.disco, " Disco");
        float discoMax = Utils.isHost ? 100f : 7f;
        if (CheatToggles.discoSpeed > discoMax) CheatToggles.discoSpeed = discoMax;
        // Pin the width so this wrapped hint doesn't flip between 1 and 2 lines as the window is dragged
        // (IMGUI resolves an unpinned wrapped label's width slightly differently frame-to-frame).
        GUILayout.Label($"Disco Speed: {CheatToggles.discoSpeed:F0} changes/sec (max {discoMax:F0}{(Utils.isHost ? "" : " — host only above 7")})", GUIStylePreset.Hint, GUILayout.Width(MenuUI.windowWidth * 0.40f));
        CheatToggles.discoSpeed = GUILayout.HorizontalSlider(CheatToggles.discoSpeed, 1f, discoMax, GUILayout.Width(250f));
        GUILayout.Space(6);

        CheatToggles.noClip = GUILayout.Toggle(CheatToggles.noClip, " NoClip");

        CheatToggles.invertControls = GUILayout.Toggle(CheatToggles.invertControls, " Invert Controls");

        GUILayout.Space(6);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Murder Myself", GUIStylePreset.NormalButton, GUILayout.Width(200f), GUILayout.Height(24)))
            MurderMyself();
        // No wrapping, so the note stays on one line beside the button instead of being cut off
        GUILayout.Label("<size=11><color=#888888>(Requires Impostor)</color></size>", NoWrapLabel(), GUILayout.Height(24));
        GUILayout.EndHorizontal();
    }

    // Impostor self-kill. The game's host-side kill check (PlayerControl.CheckMurder) only requires the killer to
    // be a living impostor and the target alive and not mid-vent/ladder - it never checks killer == target - so
    // asking the host to kill ourselves goes through the normal kill path. CmdCheckMurder sends the request to the
    // host, or (as host / in a local lobby) runs the check directly. Only an alive impostor in a match can use it.
    private static void MurderMyself()
    {
        var local = PlayerControl.LocalPlayer;
        var notifier = HudManager.Instance != null ? HudManager.Instance.Notifier : null;

        string error = null;
        if (local == null || local.Data == null) error = "Join a game first";
        else if (ShipStatus.Instance == null) error = "This only works during a match";
        else if (local.Data.IsDead) error = "You're already dead";
        else if (local.Data.Role == null || !local.Data.Role.IsImpostor) error = "This requires being impostor";

        if (error != null)
        {
            try { notifier?.AddDisconnectMessage(error); } catch { }
            return;
        }

        try { local.CmdCheckMurder(local); } catch { }
    }

    private void DrawSpeed()
    {
        GUILayout.Label("Speed", GUIStylePreset.TabSubtitle);

        // Null-check up front instead of letting the dereference throw. This method runs every frame the
        // tab is open; in a pre-spawn lobby (e.g. while the horse event is matchmaking) LocalPlayer /
        // MyPhysics / Data are null, and the old throw-into-catch fired an NRE every single frame, which
        // spammed the first-chance exception machinery. Bail cleanly instead.
        var local = PlayerControl.LocalPlayer;
        var physics = local != null ? local.MyPhysics : null;
        var data = local != null ? local.Data : null;
        if (physics == null || data == null)
        {
            GUILayout.Label("Join a game to adjust your speed.");
            return;
        }

        try
        {
            var isGhost = data.IsDead;

            if (isGhost)
                physics.GhostSpeed = GUILayout.HorizontalSlider(physics.GhostSpeed, 0f, 20f, GUILayout.Width(250f));
            else
                physics.Speed = GUILayout.HorizontalSlider(physics.Speed, 0f, 20f, GUILayout.Width(250f));

            // Snaps back to the exact default when you drag close to it
            Utils.SnapSpeedToDefault(0.05f, isGhost);

            var current = isGhost ? physics.GhostSpeed : physics.Speed;
            GUILayout.Label($"Current Speed: {current:F1} {(Utils.IsSpeedDefault(isGhost) ? "(Default)" : "")}");

            if (GUILayout.Button("Reset to Default", GUIStylePreset.NormalButton, GUILayout.Width(150f)))
            {
                if (isGhost)
                    physics.GhostSpeed = Utils.DefaultGhostSpeed;
                else
                    physics.Speed = Utils.DefaultSpeed;
            }
        }
        catch (NullReferenceException)
        {
            GUILayout.Label("Join a game to adjust your speed.");
        }
    }

    private void DrawTeleport()
    {
        GUILayout.Label("Teleport", GUIStylePreset.TabSubtitle);

        CheatToggles.teleportCursor = GUILayout.Toggle(CheatToggles.teleportCursor, " to Cursor");

        CheatToggles.teleportPlayer = GUILayout.Toggle(CheatToggles.teleportPlayer, " to Player");

        CheatToggles.useSnapToRpc = GUILayout.Toggle(CheatToggles.useSnapToRpc, " Use SnapTo RPC");
    }

    private static readonly string[] HandPatterns = new string[]
    {
        "Goon", "Orbit", "Figure 8", "Halo",
        "Wave", "Head Pat", "Shield", "Heart",
        "Boomerang", "Barrage", "Spiral", "Tornado",
        "Foot Tickle"
    };

    private void DrawHandAnimations()
    {
        GUILayout.Label("Hand Animations", GUIStylePreset.TabSubtitle);

        CheatToggles.handAnimEnabled = GUILayout.Toggle(CheatToggles.handAnimEnabled, " Enable Hand Animation");

        GUILayout.Space(4);
        GUILayout.Label("Target:", GUIStylePreset.Hint);
        
        var prevBgGrid = GUI.backgroundColor;
        GUILayout.BeginHorizontal();
        int pIndex = 0;
        
        bool isSelf = CheatToggles.handAnimTargetId == 255;
        GUI.backgroundColor = isSelf ? new Color(0.2f, 0.85f, 0.5f) : prevBgGrid;
        if (GUILayout.Button("Self", GUIStylePreset.NormalButton, GUILayout.Height(22)))
        {
            CheatToggles.handAnimTargetId = 255;
        }
        pIndex++;

        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p == null || p.Data == null || p.Data.Disconnected || p.AmOwner) continue;

            if (pIndex % 4 == 0)
            {
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
            }

            bool isTarget = CheatToggles.handAnimTargetId == p.PlayerId;
            GUI.backgroundColor = isTarget ? new Color(0.2f, 0.85f, 0.5f) : prevBgGrid;
            
            string pName = $"<color=#{UnityEngine.ColorUtility.ToHtmlStringRGB(p.Data.Color)}>{p.Data.PlayerName}</color>";
            if (GUILayout.Button(pName, GUIStylePreset.NormalButton, GUILayout.Height(22)))
            {
                CheatToggles.handAnimTargetId = p.PlayerId;
            }
            pIndex++;
        }
        GUILayout.EndHorizontal();
        GUI.backgroundColor = prevBgGrid;

        GUILayout.Space(4);
        int currentPattern = Mathf.Clamp(CheatToggles.handAnimPattern, 0, HandPatterns.Length - 1);
        GUILayout.Label($"Pattern: {HandPatterns[currentPattern]}", GUIStylePreset.Hint);

        var prevBg = GUI.backgroundColor;
        for (int i = 0; i < HandPatterns.Length; i++)
        {
            if (i % 4 == 0)
            {
                if (i > 0) GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
            }

            bool isSelected = CheatToggles.handAnimPattern == i;
            GUI.backgroundColor = isSelected ? new Color(0.2f, 0.85f, 0.5f) : prevBg;
            if (GUILayout.Button(HandPatterns[i], GUIStylePreset.NormalButton, GUILayout.Height(22)))
            {
                CheatToggles.handAnimPattern = i;
            }
        }
        GUILayout.EndHorizontal();
        GUI.backgroundColor = prevBg;

        GUILayout.Space(4);
        GUILayout.Label($"Speed: {CheatToggles.handAnimSpeed:F1}x");
        CheatToggles.handAnimSpeed = GUILayout.HorizontalSlider(CheatToggles.handAnimSpeed, 0.5f, 8.0f, GUILayout.Width(250f));

        GUILayout.Label($"Radius: {CheatToggles.handAnimRadius:F1}");
        CheatToggles.handAnimRadius = GUILayout.HorizontalSlider(CheatToggles.handAnimRadius, 0.2f, 3.5f, GUILayout.Width(250f));

        GUILayout.Space(6);
        GUILayout.Label("Note: Visible to all players (serversided), but network latency causes faster speeds to look choppy/unrecognizable on other screens. Recommended speed: 0.8x - 1.3x.", GUIStylePreset.Hint, GUILayout.Width(MenuUI.windowWidth * 0.40f));
    }

    private void DrawAccount()
    {
        GUILayout.Label("Account", GUIStylePreset.TabSubtitle);

        if (GUILayout.Button("Unlock All Achievements", GUIStylePreset.NormalButton, GUILayout.Width(200f)))
        {
            AchievementUnlocker.UnlockAll();
        }

        CheatToggles.showCustomFriendCodeFeatures = GUILayout.Toggle(CheatToggles.showCustomFriendCodeFeatures, " Show Custom Friend Code Features");

        // Hidden by default. Hiding only hides the controls; a code that's already set keeps working.
        if (!CheatToggles.showCustomFriendCodeFeatures)
        {
            _isTypingFriendCode = false;
            return;
        }

        GUILayout.Space(8);

        CheatToggles.useCustomFriendCode = GUILayout.Toggle(CheatToggles.useCustomFriendCode, " Use Custom Friend Code (new account only)");

        // Click-to-type field. GUILayout.TextField throws "Method unstripping failed" under IL2CPP, so - like
        // every other text input in this menu - we capture typed characters from the GUI event stream
        // ourselves. The control is always a Button (constant control count), so toggling never jumps the
        // scroll view.
        string code = CheatToggles.customFriendCode ?? "";
        string shown = EscapeRichText(code);
        string fcLabel = _isTypingFriendCode
            ? $"<color=yellow>{(code.Length == 0 ? "Type a code..." : shown)}_</color>"
            : (code.Length == 0 ? "Friend Code: <i>click to type</i>" : $"Friend Code: <b>{shown}</b>");
        if (GUILayout.Button(fcLabel, GUIStylePreset.NormalButton, GUILayout.Width(280f), GUILayout.Height(24)))
            _isTypingFriendCode = !_isTypingFriendCode;

        if (_isTypingFriendCode) CaptureFriendCodeInput();

        // Color presets: put a TextMeshPro short color tag (<#RGB>) in front of the code. The tag has no
        // closing tag, so it also colors the #1234 discriminator the server appends.
        // Every wrapped label and button row below is pinned to a width that fits inside this column.
        // Anything wider (or an unpinned wrapped label) makes IMGUI re-flow the text while the window is
        // dragged, which is what made these hints flicker.
        float hintWidth = MenuUI.windowWidth * 0.40f;

        GUILayout.Label("<color=#9A9A9A>Color:</color>", GUIStylePreset.Hint, GUILayout.Width(hintWidth));
        for (int i = 0; i < FriendCodeColors.Length; i++)
        {
            if (i % 5 == 0) GUILayout.BeginHorizontal(GUILayout.Width(hintWidth));

            var (name, hex) = FriendCodeColors[i];
            string label = hex == null ? "None" : $"<color=#{ExpandHex(hex)}>{name}</color>";
            if (GUILayout.Button(label, GUIStylePreset.NormalButton, GUILayout.Width(52f), GUILayout.Height(22)))
                SetFriendCodeColor(hex);

            if (i % 5 == 4 || i == FriendCodeColors.Length - 1) GUILayout.EndHorizontal();
        }

        // What happens to the #1234 the server adds: an unclosed tag at the very end applies to it.
        GUILayout.Label("<color=#9A9A9A>Numbers:</color>", GUIStylePreset.Hint, GUILayout.Width(hintWidth));
        GUILayout.BeginHorizontal(GUILayout.Width(hintWidth));
        foreach (var (name, tag) in FriendCodeEndings)
        {
            if (GUILayout.Button(name, GUIStylePreset.NormalButton, GUILayout.Width(66f), GUILayout.Height(22)))
                SetFriendCodeEnding(tag);
        }
        GUILayout.EndHorizontal();

        // Always drawn (even when empty) so the control count never changes between layout and repaint.
        string preview = code.Length == 0 ? "-" : BuildFriendCodePreview(code);
        GUILayout.Label($"Code: {(code.Length == 0 ? "-" : shown)}", GUIStylePreset.Hint, GUILayout.Width(hintWidth));
        string count = code.Length > FriendCodeServerLimit
            ? $"<color=#FF8800>{code.Length}/{FriendCodeServerLimit} - too long, the server rejects this</color>"
            : $"<color=#9A9A9A>{code.Length}/{FriendCodeServerLimit} characters (tags count)</color>";
        GUILayout.Label($"In-Game: {preview}", GUIStylePreset.Hint, GUILayout.Width(hintWidth));
        GUILayout.Label(count, GUIStylePreset.Hint, GUILayout.Width(hintWidth));
    }

    // The length the account server accepts for a friend code name (confirmed: 10 saves, 12 is a 400). Tags
    // count towards it, so a <#RGB> color tag leaves 4 visible characters. We only warn past this in case the
    // server changes; the hard cap is FriendCodeMaxLength.
    private const int FriendCodeServerLimit = 10;
    private const int FriendCodeMaxLength = 32;

    private static readonly (string name, string hex)[] FriendCodeColors =
    {
        ("None", null),
        ("Red", "F00"), ("Orange", "F80"), ("Yellow", "FF0"), ("Lime", "0F0"), ("Green", "080"),
        ("Cyan", "0FF"), ("Blue", "00F"), ("Sky", "08F"), ("Purple", "80F"), ("Pink", "F0F"),
        ("Rose", "F8C"), ("Gray", "888"), ("Black", "000")
    };

    private static readonly (string name, string tag)[] FriendCodeEndings =
    {
        ("Show", null), ("Hide", "<#0000>"), ("Tiny", "<sup>"), ("Below", "<br>")
    };

    // Replaces (or removes, when tag is null) the numbers tag at the end of the custom friend code.
    private static void SetFriendCodeEnding(string tag)
    {
        string code = CheatToggles.customFriendCode ?? "";
        foreach (var (_, known) in FriendCodeEndings)
        {
            if (known != null && code.EndsWith(known, System.StringComparison.OrdinalIgnoreCase))
            {
                code = code.Substring(0, code.Length - known.Length);
                break;
            }
        }

        if (tag != null) code += tag;
        if (code.Length > FriendCodeMaxLength) return;
        CheatToggles.customFriendCode = code;
    }

    // Replaces (or removes, when hex is null) the color tag at the start of the custom friend code.
    private static void SetFriendCodeColor(string hex)
    {
        string code = CheatToggles.customFriendCode ?? "";
        if (TryReadColorTag(code, 0, out _, out int tagLength)) code = code.Substring(tagLength);
        if (hex != null) code = $"<#{hex}>" + code;
        if (code.Length > FriendCodeMaxLength) code = code.Substring(0, FriendCodeMaxLength);
        CheatToggles.customFriendCode = code;
    }

    // Reads a TextMeshPro short color tag (<#RGB>, <#RGBA>, <#RRGGBB>, <#RRGGBBAA>) at the given index.
    private static bool TryReadColorTag(string text, int index, out string hex, out int tagLength)
    {
        hex = null;
        tagLength = 0;
        if (index + 1 >= text.Length || text[index] != '<' || text[index + 1] != '#') return false;

        int end = text.IndexOf('>', index);
        if (end < 0) return false;

        string digits = text.Substring(index + 2, end - index - 2);
        if (digits.Length != 3 && digits.Length != 4 && digits.Length != 6 && digits.Length != 8) return false;
        foreach (char d in digits)
            if (!System.Uri.IsHexDigit(d)) return false;

        hex = digits;
        tagLength = end - index + 1;
        return true;
    }

    // IMGUI only understands #RRGGBB / #RRGGBBAA, so double up the short forms.
    private static string ExpandHex(string hex)
    {
        if (hex.Length != 3 && hex.Length != 4) return hex;
        var sb = new System.Text.StringBuilder(hex.Length * 2);
        foreach (char d in hex) sb.Append(d).Append(d);
        return sb.ToString();
    }

    // Stops IMGUI from treating typed text as its own rich text (an empty <b></b> splits every '<').
    private static string EscapeRichText(string text)
    {
        return (text ?? "").Replace("<", "<<b></b>");
    }

    // Renders the code the way the game will: the server lower-cases it and appends #1234, then TextMeshPro
    // applies the tags. IMGUI has its own (smaller) tag set, so each run of text is re-wrapped in IMGUI tags.
    // Underline/strikethrough can't be drawn by IMGUI and are simply dropped; unknown tags show as typed.
    private static string BuildFriendCodePreview(string code)
    {
        string text = (code ?? "").ToLowerInvariant() + "#1234";

        var sb = new System.Text.StringBuilder();
        var run = new System.Text.StringBuilder();
        string color = null;
        bool bold = false, italic = false, small = false, hidden = false;

        void Flush()
        {
            if (run.Length == 0) return;
            string piece = EscapeRichText(run.ToString());
            run.Clear();
            if (hidden) return;

            if (small) piece = $"<size=8>{piece}</size>";
            if (italic) piece = $"<i>{piece}</i>";
            if (bold) piece = $"<b>{piece}</b>";
            if (color != null) piece = $"<color=#{ExpandHex(color)}>{piece}</color>";
            sb.Append(piece);
        }

        int i = 0;
        while (i < text.Length)
        {
            int end = text[i] == '<' ? text.IndexOf('>', i) : -1;
            if (end < 0)
            {
                run.Append(text[i]);
                i++;
                continue;
            }

            string tag = text.Substring(i + 1, end - i - 1);
            bool known = true;

            if (TryReadColorTag(text, i, out string hex, out _)) { Flush(); color = hex; }
            else if (tag == "/color") { Flush(); color = null; }
            else if (tag == "b" || tag == "/b") { Flush(); bold = tag == "b"; }
            else if (tag == "i" || tag == "/i") { Flush(); italic = tag == "i"; }
            else if (tag == "sup" || tag == "sub") { Flush(); small = true; }
            else if (tag == "/sup" || tag == "/sub") { Flush(); small = false; }
            else if (tag == "size=0") { Flush(); hidden = true; }
            else if (tag == "/size") { Flush(); hidden = false; }
            else if (tag == "br") { run.Append('\n'); }
            else if (tag == "u" || tag == "/u" || tag == "s" || tag == "/s") { }
            else known = false;

            if (known)
            {
                i = end + 1;
            }
            else
            {
                run.Append(text[i]);
                i++;
            }
        }

        Flush();
        return sb.ToString();
    }

    // Builds the friend code from raw GUI key events (GUILayout.TextField crashes under IL2CPP). Any printable
    // character is accepted, case is kept, and Ctrl+V pastes. Enter/Escape stop editing, Backspace deletes.
    private void CaptureFriendCodeInput()
    {
        MenuUI.MarkTyping();
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown) return;

        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)
        {
            _isTypingFriendCode = false;
            e.Use();
            return;
        }

        string cur = CheatToggles.customFriendCode ?? "";

        if (e.keyCode == KeyCode.Backspace)
        {
            if (cur.Length > 0) CheatToggles.customFriendCode = cur.Substring(0, cur.Length - 1);
            e.Use();
            return;
        }

        if ((e.control || e.command) && e.keyCode == KeyCode.V)
        {
            string clipboard = "";
            try { clipboard = GUIUtility.systemCopyBuffer ?? ""; } catch { }

            var pasted = new System.Text.StringBuilder(cur);
            foreach (char p in clipboard)
            {
                if (pasted.Length >= FriendCodeMaxLength) break;
                if (!char.IsControl(p)) pasted.Append(p);
            }

            CheatToggles.customFriendCode = pasted.ToString();
            e.Use();
            return;
        }

        if (e.control || e.command) return;

        char c = e.character;
        if (c != '\0' && !char.IsControl(c) && cur.Length < FriendCodeMaxLength)
        {
            CheatToggles.customFriendCode = cur + c;
            e.Use();
        }
    }

    private void DrawTeleportLocations()
    {
        GUILayout.Label("Teleport to Location", GUIStylePreset.TabSubtitle);

        if (!Utils.isPlayer)
        {
            GUILayout.Label("Join a game to teleport.", GUIStylePreset.Hint);
            return;
        }

        // Two buttons per row. The location set is stable within a frame (it only changes with the
        // map), so the control count stays constant between the Layout and Repaint passes.
        var locations = MalumTeleport.GetTeleportLocations();
        var column = 0;

        foreach (var location in locations)
        {
            if (column == 0) GUILayout.BeginHorizontal();

            if (GUILayout.Button(location.Key, GUIStylePreset.NormalButton))
                MalumTeleport.TeleportTo(location.Value);

            column++;

            if (column == 2)
            {
                GUILayout.EndHorizontal();
                column = 0;
            }
        }

        // Close a dangling half-row when a map has an odd number of locations.
        if (column != 0) GUILayout.EndHorizontal();
    }
}
