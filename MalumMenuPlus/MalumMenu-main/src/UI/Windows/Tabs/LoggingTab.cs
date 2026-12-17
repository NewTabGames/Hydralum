using System.Collections.Generic;
using UnityEngine;

namespace MalumMenu;

// Logging: Lobbies (lobby history) and Players (everyone you've met, plus the live player panel while you're
// in a lobby), switched with the two buttons next to the tab title.
public class LoggingTab : ITab, ITabHeader
{
    public string name => "Logging";

    private enum Page { Lobbies, Players }

    private Page _page = Page.Lobbies;
    private Page? _pendingPage;

    private readonly LobbiesTab _lobbies = new();
    private readonly PlayersTab _livePlayers = new();

    // Player log rows, rebuilt only on the Layout event so the row count can't change part-way through a frame
    private readonly List<PlayerEntry> _rows = new();
    private readonly List<bool> _rowsInLobby = new();
    private bool _showLive;
    private const int PageSize = 100;
    private int _shown = PageSize;     // rows drawn (drawing hundreds every frame would lag)
    private bool _showMore;

    public void DrawHeader()
    {
        GUILayout.Space(12);
        PageButton("Lobbies", Page.Lobbies);
        PageButton("Players", Page.Players);
    }

    private void PageButton(string label, Page page)
    {
        var previous = GUI.backgroundColor;
        if (_page == page) GUI.backgroundColor = new Color(0.35f, 0.7f, 1f);
        // Switch on the next Layout pass, not mid-frame (the page's controls would change part-way through)
        if (GUILayout.Button(label, GUIStylePreset.NormalButton, GUILayout.Width(90), GUILayout.Height(24)))
            _pendingPage = page;
        GUI.backgroundColor = previous;
    }

    public void Draw()
    {
        bool layout = Event.current != null && Event.current.type == EventType.Layout;
        if (layout && _pendingPage.HasValue)
        {
            _page = _pendingPage.Value;
            _pendingPage = null;
        }

        if (_page == Page.Lobbies) _lobbies.Draw();
        else DrawPlayers(layout);
    }

    private void DrawPlayers(bool layout)
    {
        if (layout)
        {
            _rows.Clear();
            _rowsInLobby.Clear();
            // Players in this lobby first, then everyone else newest first
            foreach (var e in PlayerHistory.Entries) if (PlayerHistory.InLobby(e)) { _rows.Add(e); _rowsInLobby.Add(true); }
            foreach (var e in PlayerHistory.Entries) if (!PlayerHistory.InLobby(e)) { _rows.Add(e); _rowsInLobby.Add(false); }
            var players = PlayerControl.AllPlayerControls;
            _showLive = players != null && players.Count > 0;
            if (_showMore) { _shown += PageSize; _showMore = false; }
        }

        if (_showLive)
        {
            GUILayout.Label("In This Lobby", GUIStylePreset.TabSubtitle);
            _livePlayers.Draw();
            GUILayout.Space(10);
        }

        bool doClear = false;
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Player Log ({_rows.Count})", GUIStylePreset.TabSubtitle);
        GUILayout.FlexibleSpace();
        if (_rows.Count > 0 && GUILayout.Button("Clear", GUIStylePreset.NormalButton, GUILayout.Width(90)))
            doClear = true;
        GUILayout.EndHorizontal();
        MalumMenu.clearPlayerLogOnStartup.Value = GUILayout.Toggle(MalumMenu.clearPlayerLogOnStartup.Value, " Clear Logs On Startup");
        GUILayout.Space(4);


        if (_rows.Count == 0)
        {
            GUILayout.Label("<color=#888888>No players logged yet. Join an online lobby and everyone in it will show up here.</color>");
            return;
        }

        // No inner scroll view: the tab body already scrolls, and a nested one would get squeezed under the live panel
        int count = Mathf.Min(_shown, _rows.Count);
        for (int i = 0; i < count; i++)
        {
            DrawRow(_rows[i], _rowsInLobby[i]);
            GUILayout.Space(4);
        }
        if (count < _rows.Count && GUILayout.Button($"Show more ({_rows.Count - count} left)", GUIStylePreset.NormalButton))
            _showMore = true;   // applied on the next Layout pass

        if (doClear) PlayerHistory.Clear();
    }

    private static void DrawRow(PlayerEntry e, bool inLobby)
    {
        GUILayout.BeginVertical(GUI.skin.box);
        GUILayout.BeginHorizontal();

        GUILayout.BeginVertical();
        string when = PlayerHistory.FormatWhen(e.LastSeenTicks);
        string seen = e.TimesSeen == 1 ? "1 lobby" : $"{e.TimesSeen} lobbies";
        GUILayout.Label(inLobby
            ? $"<b><color=#00FF88>{e.Name}</color></b>  <size=11><color=#888888>in this lobby · {seen}</color></size>"
            : $"<b>{e.Name}</b>  <size=11><color=#888888>{when} · {seen}</color></size>");

        string level = e.Level > 0 ? $"Lv {e.Level}" : "Lv ?";
        string platform = e.Platform.Length > 0 ? e.Platform : "Unknown";
        GUILayout.Label($"<size=11><color=#AAAAAA>{Blank(e.FriendCode)} · {platform} · {level} · Lobby {e.LobbyCode}</color></size>");
        GUILayout.Label($"<size=11><color=#888888>PUID: {Blank(e.Puid)}</color></size>");
        if (e.Client.Length > 0)
            GUILayout.Label($"<size=11><color=#ff5555>Client: {e.Client}</color></size>");
        if (e.OtherNames.Length > 0)
            GUILayout.Label($"<size=11><color=#888888>Also seen as: {e.OtherNames}</color></size>");
        GUILayout.EndVertical();

        GUILayout.FlexibleSpace();

        if (GUILayout.Button("Copy", GUIStylePreset.NormalButton, GUILayout.Width(80)))
        {
            try { GUIUtility.systemCopyBuffer = PlayerHistory.BuildInfo(e); } catch { }
        }

        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
    }

    private static string Blank(string s) => string.IsNullOrEmpty(s) ? "-" : s;
}
