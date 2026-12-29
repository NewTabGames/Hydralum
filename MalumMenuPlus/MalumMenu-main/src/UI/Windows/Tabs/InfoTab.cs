using UnityEngine;

namespace MalumMenu;

public class InfoTab : ITab
{
    public string name => "Info";

    private const string HydralumUrl = "https://github.com/NewTabGames/Hydralum";
    private const string HydralumDiscordUrl = "https://discord.gg/GBg7hp7qAX";
    private const string MalumMenuUrl = "https://github.com/scp222thj/MalumMenu";
    private const string MalumDiscordUrl = "https://discord.gg/MMg8W7T3Cy";
    private const string HydraUrl = "https://github.com/MrDiamond64/Hydra";
    private const string HydraDiscordUrl = "https://discord.gg/Yd4WVvxsm6";

    private bool _showKeybindInfo = false;

    public void Draw()
    {
        GUILayout.Label($"<b>Hydralum</b> v{PresenceTracker.CurrentHydralumVersion} (Malum Menu v{MalumMenu.malumVersion} | Hydra Menu v{PresenceTracker.HydraVersion})", GUIStylePreset.TabSubtitle);
        GUILayout.Space(6);
        int online = PresenceTracker.GetOnlineCount();
        GUILayout.Label($"<b>Live Users Online:</b> <color=#00FF88>{online} {(online == 1 ? "player" : "players")}</color>", GUIStylePreset.Hint);

        GUILayout.Space(8);
        _showKeybindInfo = GUILayout.Toggle(_showKeybindInfo, " Show Keybind Info", GUIStylePreset.NormalToggle);

        if (_showKeybindInfo)
        {
            GUILayout.Space(4);
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("<b>Keybind Reference & Shortcuts:</b>", GUIStylePreset.TabSubtitle);
            GUILayout.Space(4);

            DrawKeybindRow("Delete", "Toggle Active Menu (Customizable in Config Tab)");
            DrawKeybindRow("Switch (Button)", "Switch between MalumMenu and HydraMenu in-place");
            DrawKeybindRow("Escape (Important)", "Dismiss Match Info Guide, dialogs, and fix menu softlocks");
            DrawKeybindRow("Left / Right Arrow", "Cycle Previous / Next Vent (with Vent Cheats)");

            GUILayout.EndVertical();
        }

        GUILayout.Space(12);
        GUILayout.Label("Invisible Name", GUIStylePreset.TabSubtitle);
        DrawInvisibleName();

        GUILayout.Space(12);
        GUILayout.Label("Credits & Community", GUIStylePreset.TabSubtitle);

        DrawCredit("Hydralum", "Official Discord & GitHub", HydralumUrl, HydralumDiscordUrl);
        DrawCredit("MalumMenu", "by scp222thj & astra1dev", MalumMenuUrl, MalumDiscordUrl);
        DrawCredit("Hydra", "by MrDiamond64", HydraUrl, HydraDiscordUrl);

        GUILayout.Space(12);
        GUILayout.Label("MalumMenu and Hydra are both licensed under GPL-3.0.", GUIStylePreset.Hint);
        GUILayout.Space(8);
        GUILayout.Label("<b>Note:</b> These menus were combined using AI. If you don't like it, don't use it.", GUIStylePreset.Hint);
    }

    private static void DrawKeybindRow(string key, string description)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"<color=#00FFAA><b>[{key}]</b></color>", GUILayout.Width(170));
        GUILayout.Label(description);
        GUILayout.EndHorizontal();
    }

    private static string _nameMessage, _shownNameMessage;

    // A little wider than its text: a button that only just fits cuts the edge off the first letter in some menu fonts
    private static bool NameButton(string text, bool chosen)
    {
        float width = GUIStylePreset.NormalButton.CalcSize(new GUIContent(text)).x + 10f;
        return GUILayout.Button(chosen ? $"<color=yellow>{text}</color>" : text, GUIStylePreset.NormalButton, GUILayout.Width(width));
    }

    private static void DrawInvisibleName()
    {
        // Only changes on Layout, so the message can't appear part-way through an event
        if (Event.current.type == EventType.Layout) _shownNameMessage = _nameMessage;

        string saved = InvisibleName.Saved;
        GUILayout.BeginHorizontal();
        if (NameButton("Invisible Name Method 1", saved == InvisibleName.One))
            _nameMessage = InvisibleName.Use(InvisibleName.One);
        if (NameButton("Invisible Name Method 2", saved == InvisibleName.Two))
            _nameMessage = InvisibleName.Use(InvisibleName.Two);
        GUILayout.EndHorizontal();
        if (NameButton("Bring Back Name", false))
            _nameMessage = InvisibleName.PutBack();
        if (_shownNameMessage != null) GUILayout.Label(_shownNameMessage, GUIStylePreset.Hint);
    }

    private static void DrawCredit(string title, string author, string githubUrl, string discordUrl = null)
    {
        GUILayout.Space(6);
        GUILayout.Label($"<b>{title}</b> {author}");
        GUILayout.Label($"<color=#9A9A9A>{githubUrl}</color>");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Open GitHub", GUIStylePreset.NormalButton, GUILayout.Width(130)))
        {
            Application.OpenURL(githubUrl);
        }

        if (!string.IsNullOrEmpty(discordUrl))
        {
            if (GUILayout.Button("Open Discord", GUIStylePreset.NormalButton, GUILayout.Width(130)))
            {
                Application.OpenURL(discordUrl);
            }
        }
        GUILayout.EndHorizontal();
    }
}
