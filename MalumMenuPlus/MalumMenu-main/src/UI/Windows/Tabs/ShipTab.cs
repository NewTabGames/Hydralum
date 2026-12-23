using UnityEngine;

namespace MalumMenu;

public class ShipTab : ITab
{
    public string name => "Ship";

    private static bool _typingO2 = false;
    private static string _o2Input = "";

    public void Draw()
    {
        GUILayout.BeginHorizontal();

        GUILayout.BeginVertical(GUILayout.Width(MenuUI.windowWidth * 0.425f));

        DrawGeneral();

        GUILayout.Space(15);

        DrawSabotage();

        GUILayout.EndVertical();

        GUILayout.BeginVertical();

        DrawVents();

        GUILayout.Space(15);

        DrawAnimations();

        GUILayout.EndVertical();

        GUILayout.EndHorizontal();
    }

    private void DrawAnimations()
    {
        GUILayout.Label("Animations", GUIStylePreset.TabSubtitle);

        CheatToggles.animShields = GUILayout.Toggle(CheatToggles.animShields, " Shields");

        CheatToggles.animAsteroids = GUILayout.Toggle(CheatToggles.animAsteroids, " Asteroids");

        CheatToggles.animEmptyGarbage = GUILayout.Toggle(CheatToggles.animEmptyGarbage, " Empty Garbage");

        CheatToggles.animMedScan = GUILayout.Toggle(CheatToggles.animMedScan, " Medbay Scan");

        CheatToggles.enableMedScan = GUILayout.Toggle(CheatToggles.enableMedScan, " Enable Med Scan");

        CheatToggles.animCamsInUse = GUILayout.Toggle(CheatToggles.animCamsInUse, " Cams In Use");

        CheatToggles.animPet = GUILayout.Toggle(CheatToggles.animPet, " Pet Animation");

        CheatToggles.moonWalk = GUILayout.Toggle(CheatToggles.moonWalk, " Moonwalk (Client-Sided)");
    }

    private void DrawGeneral()
    {
        GUILayout.Label("General", GUIStylePreset.TabSubtitle);

        CheatToggles.callMeeting = GUILayout.Toggle(CheatToggles.callMeeting, " Call Meeting");

        CheatToggles.closeMeeting = GUILayout.Toggle(CheatToggles.closeMeeting, " Close Meeting");

        CheatToggles.openMeeting = GUILayout.Toggle(CheatToggles.openMeeting, " Open Meeting");

        CheatToggles.voteDuringDiscussion = GUILayout.Toggle(CheatToggles.voteDuringDiscussion, " Vote During Discussion");

        CheatToggles.autoReportBodies = GUILayout.Toggle(CheatToggles.autoReportBodies, " Auto-Report Dead Bodies");

        CheatToggles.autoOpenDoorsOnUse = GUILayout.Toggle(CheatToggles.autoOpenDoorsOnUse, " Auto-Open Doors On Use");
    }

    private void DrawSabotage()
    {
        GUILayout.Label("Sabotage", GUIStylePreset.TabSubtitle);

        CheatToggles.reactorSab = GUILayout.Toggle(CheatToggles.reactorSab, " Reactor");

        CheatToggles.oxygenSab = GUILayout.Toggle(CheatToggles.oxygenSab, " Oxygen");

        CheatToggles.elecSab = GUILayout.Toggle(CheatToggles.elecSab, " Lights");

        CheatToggles.unfixableLights = GUILayout.Toggle(CheatToggles.unfixableLights, " Unfixable Lights");

        CheatToggles.autoMovingSwitches = GUILayout.Toggle(CheatToggles.autoMovingSwitches, " Disable Lights (Moving Switches)");

        var newCommsSab = GUILayout.Toggle(CheatToggles.commsSab, " Comms");
        if (newCommsSab && !CheatToggles.commsSab) CheatToggles.unfixableComms = false; // mutually exclusive with Unfixable Comms
        CheatToggles.commsSab = newCommsSab;

        var newUnfixComms = GUILayout.Toggle(CheatToggles.unfixableComms, " Unfixable Comms");
        if (newUnfixComms && !CheatToggles.unfixableComms) CheatToggles.commsSab = false; // mutually exclusive with the Comms sabotage
        CheatToggles.unfixableComms = newUnfixComms;

        CheatToggles.mushSab = GUILayout.Toggle(CheatToggles.mushSab, " Mushroom Mixup");

        CheatToggles.mushSpore = GUILayout.Toggle(CheatToggles.mushSpore, " Trigger Spores");

        CheatToggles.showDoorsMenu = GUILayout.Toggle(CheatToggles.showDoorsMenu, " Show Doors Menu");

        CheatToggles.sabotageMap = GUILayout.Toggle(CheatToggles.sabotageMap, " Open Sabotage Map");

        GUILayout.Space(8);

        CheatToggles.disableSabotage = GUILayout.Toggle(CheatToggles.disableSabotage, " Disable Sabotage");

        CheatToggles.autoFixCriticalSab = GUILayout.Toggle(CheatToggles.autoFixCriticalSab, " Auto-Fix Reactor/O2 (Last 3s)");

        // Host-only, server-side custom countdown for Reactor / Oxygen (host-authoritative; hidden otherwise).
        if (Utils.isHost)
        {
            CheatToggles.customSabTimer = GUILayout.Toggle(CheatToggles.customSabTimer, " Custom Sabotage Timer");
            if (CheatToggles.customSabTimer)
            {
                GUILayout.Label($"Timer: {CheatToggles.customSabTimerSeconds:0}s", GUIStylePreset.Hint);
                CheatToggles.customSabTimerSeconds = Mathf.Round(
                    GUILayout.HorizontalSlider(CheatToggles.customSabTimerSeconds, 5f, 999f));
            }
        }
        else
        {
            CheatToggles.customSabTimer = false;
        }

        CheatToggles.customO2Code = GUILayout.Toggle(CheatToggles.customO2Code, " Custom O2 Code <size=11><color=#888888>Only you see it</color></size>");
        if (CheatToggles.customO2Code)
        {
            if (_typingO2) CaptureO2Input();

            string o2Label = _typingO2
                ? $"<color=yellow>{(_o2Input.Length == 0 ? "Type 5 digits..." : _o2Input)}_</color>"
                : $"Code: <b>{CheatToggles.o2Code:D5}</b> <i>(click to type)</i>";
            if (GUILayout.Button(o2Label, GUIStylePreset.NormalButton, GUILayout.Height(24)))
            {
                if (_typingO2) ApplyO2Input();
                else _typingO2 = true;
            }
        }
        else
        {
            _typingO2 = false;
            _o2Input = "";
        }

        if (GUILayout.Button("Sabotage All", GUIStylePreset.NormalButton))
            CheatToggles.sabotageAll = true;

        if (GUILayout.Button("Random Sabotage", GUIStylePreset.NormalButton))
            CheatToggles.randomSabotage = true;

        if (GUILayout.Button("Fix Sabotages", GUIStylePreset.NormalButton))
            CheatToggles.fixSabotage = true;

        CheatToggles.sabotageAllDoors = GUILayout.Toggle(CheatToggles.sabotageAllDoors, " Sabotage All: Pin Doors");
    }

    // Builds the O2 code from key presses (digits only). Enter applies it; Escape cancels.
    private static void CaptureO2Input()
    {
        MenuUI.MarkTyping();
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown) return;

        if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
        {
            ApplyO2Input();
            e.Use();
        }
        else if (e.keyCode == KeyCode.Escape)
        {
            _typingO2 = false;
            _o2Input = "";
            e.Use();
        }
        else if (e.keyCode == KeyCode.Backspace)
        {
            if (_o2Input.Length > 0) _o2Input = _o2Input.Substring(0, _o2Input.Length - 1);
            e.Use();
        }
        else if (e.character >= '0' && e.character <= '9' && _o2Input.Length < 5)
        {
            _o2Input += e.character;
            e.Use();
        }
    }

    private static void ApplyO2Input()
    {
        if (int.TryParse(_o2Input, out var code)) CheatToggles.o2Code = Mathf.Clamp(code, 0, 99999);
        _typingO2 = false;
        _o2Input = "";
    }

    private void DrawVents()
    {
        GUILayout.Label("Vents", GUIStylePreset.TabSubtitle);

        CheatToggles.unlockVents = GUILayout.Toggle(CheatToggles.unlockVents, " Unlock Vents");

        CheatToggles.ventNetwork = GUILayout.Toggle(CheatToggles.ventNetwork, " Vent Network");

        GUILayout.Label("Vent arrows connect every vent; arrow keys cycle, or click any vent to enter / go to it", GUIStylePreset.Hint);

        if (CheatToggles.ventNetwork)
            CheatToggles.ventNetworkHideLines = GUILayout.Toggle(CheatToggles.ventNetworkHideLines, " Hide Guide Lines");

        CheatToggles.ventRange = GUILayout.Toggle(CheatToggles.ventRange, " Vent Interaction Range");

        if (CheatToggles.ventRange)
        {
            GUILayout.Label($"Range: {CheatToggles.ventRangeMult:0.0}x normal", GUIStylePreset.Hint);
            CheatToggles.ventRangeMult = (float)System.Math.Round(
                GUILayout.HorizontalSlider(CheatToggles.ventRangeMult, 1f, 8f), 1);
        }

        CheatToggles.kickVents = GUILayout.Toggle(CheatToggles.kickVents, " Kick All From Vents");

        CheatToggles.disableVents = GUILayout.Toggle(CheatToggles.disableVents, " Disable Vents");

        CheatToggles.ventsExcludeSelf = GUILayout.Toggle(CheatToggles.ventsExcludeSelf, " Exclude Yourself");
    }
}
