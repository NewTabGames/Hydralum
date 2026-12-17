using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using InnerNet;
using UnityEngine;

namespace MalumMenu;

public sealed class PlayerEntry
{
    public string Puid = "";
    public string FriendCode = "";
    public string Name = "";
    public string OtherNames = "";   // earlier names, comma separated (newest first)
    public string Platform = "";
    public int Level;
    public string Client = "";       // mod/menu detected on them ("" = never detected)
    public string LobbyCode = "";    // the lobby you last saw them in
    public int LastGameId;
    public int TimesSeen;            // distinct lobbies you've seen them in
    public long FirstSeenTicks;
    public long LastSeenTicks;
}

// Logs every player you meet in online lobbies (name, friend code, PUID, platform, level, detected client,
// lobby, when, and how many lobbies you've shared) for Logging > Players. Saved to disk, keyed by PUID
// (or friend code when there's no PUID), newest first.
public static class PlayerHistory
{
    private const int Max = 1000;
    private const int MaxOtherNames = 5;

    private static readonly List<PlayerEntry> _entries = new();
    private static readonly HashSet<string> _inLobby = new();
    private static float _next;
    private static float _nextSave;
    private static bool _loaded;
    private static bool _dirty;

    private static string FilePath => Path.Combine(Paths.ConfigPath, "MalumPlayerHistory.txt");

    public static IReadOnlyList<PlayerEntry> Entries { get { Load(); return _entries; } }

    /// <summary>Is this logged player in the lobby you're in right now?</summary>
    public static bool InLobby(PlayerEntry e) => e != null && _inLobby.Contains(Key(e.Puid, e.FriendCode));

    public static void Clear()
    {
        Load();
        _entries.Clear();
        Save();
    }

    // Polled every frame from AmongUsClient.Update (self-throttled).
    public static void Tick()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1.5f;

        var au = AmongUsClient.Instance;
        int gid = au != null ? au.GameId : 0;
        if (au == null || gid == 0 || au.NetworkMode != NetworkModes.OnlineGame ||
            (LobbyBehaviour.Instance == null && ShipStatus.Instance == null) || PlayerControl.AllPlayerControls == null)
        {
            _inLobby.Clear();
            if (_dirty) { Save(); _dirty = false; }
            return;
        }

        Load();
        _inLobby.Clear();

        string code = "?";
        try { code = GameCode.IntToGameName(gid); } catch { }
        long now = DateTime.Now.Ticks;

        foreach (var pc in PlayerControl.AllPlayerControls)
        {
            try { Record(pc, au, gid, code, now); } catch { }
        }

        // Last-seen times change every tick, so write at most every 10 seconds (and when you leave)
        if (_dirty && Time.unscaledTime >= _nextSave)
        {
            Save();
            _dirty = false;
            _nextSave = Time.unscaledTime + 10f;
        }
    }

    private static void Record(PlayerControl pc, AmongUsClient au, int gid, string code, long now)
    {
        if (pc == null || pc.Data == null || pc.AmOwner) return;
        var data = pc.Data;
        if (data.Disconnected) return;

        var client = au.GetClientFromPlayerInfo(data);
        string puid = client != null ? Clean(client.ProductUserId) : "";
        string fc = Clean(!string.IsNullOrEmpty(data.FriendCode) ? data.FriendCode : client?.FriendCode);
        string name = Clean(Regex.Replace(data.PlayerName ?? "", "<.*?>", ""));
        if ((puid.Length == 0 && fc.Length == 0) || name.Length == 0) return;   // not fully joined yet

        string key = Key(puid, fc);
        _inLobby.Add(key);

        PlayerEntry e = Find(puid, fc, out int index);
        if (e == null)
        {
            e = new PlayerEntry { Puid = puid, FriendCode = fc, Name = name, FirstSeenTicks = now };
            _entries.Insert(0, e);
            while (_entries.Count > Max) _entries.RemoveAt(_entries.Count - 1);
        }
        else if (index != 0 && e.LastGameId != gid)
        {
            // Seen again in a new lobby: move to the top
            _entries.RemoveAt(index);
            _entries.Insert(0, e);
        }

        if (e.LastGameId != gid) { e.LastGameId = gid; e.TimesSeen++; e.LobbyCode = code; }
        if (puid.Length > 0) e.Puid = puid;
        if (fc.Length > 0) e.FriendCode = fc;
        if (name != e.Name) { AddOtherName(e, e.Name, name); e.Name = name; }

        try
        {
            if (client != null && client.PlatformData != null)
                e.Platform = Utils.PlatformTypeToString(client.PlatformData.Platform);
        }
        catch { }
        e.Level = (int)data.PlayerLevel + 1;

        // Keep the last thing we detected them using, even after they stop sending it
        if (MalumModDetection.IsDetected(data.PlayerId))
            e.Client = Clean(Regex.Replace(MalumModDetection.GetClientLabel(data.PlayerId) ?? "", "<.*?>", ""));

        e.LastSeenTicks = now;
        _dirty = true;
    }

    private static PlayerEntry Find(string puid, string fc, out int index)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            if ((puid.Length > 0 && string.Equals(e.Puid, puid, StringComparison.OrdinalIgnoreCase)) ||
                (puid.Length == 0 && fc.Length > 0 && string.Equals(e.FriendCode, fc, StringComparison.OrdinalIgnoreCase)) ||
                (puid.Length > 0 && e.Puid.Length == 0 && fc.Length > 0 && string.Equals(e.FriendCode, fc, StringComparison.OrdinalIgnoreCase)))
            {
                index = i;
                return e;
            }
        }
        index = -1;
        return null;
    }

    private static void AddOtherName(PlayerEntry e, string old, string current)
    {
        if (string.IsNullOrEmpty(old)) return;
        var names = new List<string> { old };
        foreach (var n in e.OtherNames.Split(','))
        {
            string t = n.Trim();
            if (t.Length > 0 && !names.Contains(t)) names.Add(t);
        }
        names.Remove(current);   // switching back to an old name doesn't list it twice
        if (names.Count > MaxOtherNames) names.RemoveRange(MaxOtherNames, names.Count - MaxOtherNames);
        e.OtherNames = string.Join(", ", names);
    }

    private static string Key(string puid, string fc) => puid.Length > 0 ? puid.ToLowerInvariant() : "fc:" + fc.ToLowerInvariant();

    // Keeps the save format intact: no field separators or line breaks inside a value
    private static string Clean(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("|", "").Replace("\n", "").Replace("\r", "").Trim();

    public static string FormatWhen(long ticks) => LobbyHistory.FormatWhen(ticks);

    /// <summary>Plain-text info block for the Copy button.</summary>
    public static string BuildInfo(PlayerEntry e)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Name: {e.Name}");
        if (e.OtherNames.Length > 0) sb.AppendLine($"Also seen as: {e.OtherNames}");
        sb.AppendLine($"Friend Code: {(e.FriendCode.Length > 0 ? e.FriendCode : "-")}");
        sb.AppendLine($"PUID: {(e.Puid.Length > 0 ? e.Puid : "-")}");
        sb.AppendLine($"Platform: {(e.Platform.Length > 0 ? e.Platform : "-")}");
        sb.AppendLine($"Level: {(e.Level > 0 ? e.Level.ToString() : "-")}");
        sb.AppendLine($"Client: {(e.Client.Length > 0 ? e.Client : "Unmodded")}");
        sb.AppendLine($"Last Lobby: {e.LobbyCode}");
        sb.AppendLine($"Last Seen: {FormatWhen(e.LastSeenTicks)}");
        sb.AppendLine($"First Seen: {FormatWhen(e.FirstSeenTicks)}");
        sb.Append($"Lobbies Together: {e.TimesSeen}");
        return sb.ToString();
    }

    // Called once at plugin load when Clear Logs On Startup is on: delete the saved log before anything reads it
    public static void ClearOnStartup()
    {
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var p = line.Split('|');
                if (p.Length < 12) continue;
                int.TryParse(p[5], out int level);
                int.TryParse(p[8], out int lastGame);
                int.TryParse(p[9], out int times);
                long.TryParse(p[10], out long first);
                long.TryParse(p[11], out long last);
                _entries.Add(new PlayerEntry
                {
                    Puid = p[0], FriendCode = p[1], Name = p[2], OtherNames = p[3], Platform = p[4], Level = level,
                    Client = p[6], LobbyCode = p[7], LastGameId = lastGame, TimesSeen = times,
                    FirstSeenTicks = first, LastSeenTicks = last,
                });
                if (_entries.Count >= Max) break;
            }
        }
        catch { }
    }

    private static void Save()
    {
        try
        {
            var sb = new StringBuilder();
            foreach (var e in _entries)
                sb.Append(e.Puid).Append('|').Append(e.FriendCode).Append('|').Append(e.Name).Append('|')
                  .Append(e.OtherNames).Append('|').Append(e.Platform).Append('|').Append(e.Level).Append('|')
                  .Append(e.Client).Append('|').Append(e.LobbyCode).Append('|').Append(e.LastGameId).Append('|')
                  .Append(e.TimesSeen).Append('|').Append(e.FirstSeenTicks).Append('|').Append(e.LastSeenTicks).Append('\n');
            File.WriteAllText(FilePath, sb.ToString());
        }
        catch { }
    }
}
