using InnerNet;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HydraMenu.anticheat
{
	// Players the anticheat leaves alone: no flags, automatic kicks or bans, and their RPCs aren't checked. Overrides the
	// Blacklist, the Anti-Bot list and Block Low Levels. Added by friend code, or from the lobby list in the Blacklist tab
	// (which also remembers their PUID). Kept in its own file next to the blacklist.
	//
	// Messages that can be sent in someone else's name (UpdateSystem) are still checked, because the player they name
	// may not be the one who sent them. The Protections tab still applies to everyone.
	internal static class Whitelist
	{
		private static string FilePath => Path.Combine(Blacklist.FOLDER_PATH, "whitelist.json");

		public class Entry
		{
			public string Puid { get; set; }
			public string FriendCode { get; set; }
			public string Name { get; set; }
		}

		private static readonly List<Entry> _entries = new List<Entry>();

		public static IReadOnlyList<Entry> Entries => _entries;

		// Friend codes look like "name#1234"
		private static readonly Regex FriendCodeFormat = new Regex(@"^[^\s#]+#\d+$");

		public static void Load()
		{
			_entries.Clear();
			try
			{
				if(!File.Exists(FilePath)) return;
				var data = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(FilePath));
				if(data != null) _entries.AddRange(data.Where(e => e != null));
			}
			catch(System.Exception e) { Hydra.Log.LogWarning($"Couldn't read the whitelist: {e.Message}"); }
		}

		private static void Save()
		{
			BlacklistEsp.Refresh();
			try
			{
				Directory.CreateDirectory(Blacklist.FOLDER_PATH);
				File.WriteAllText(FilePath, JsonSerializer.Serialize(_entries, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch(System.Exception e) { Hydra.Log.LogWarning($"Couldn't save the whitelist: {e.Message}"); }
		}

		private static Entry Find(string puid, string friendCode)
		{
			foreach(Entry e in _entries)
			{
				if(!string.IsNullOrEmpty(puid) && e.Puid == puid) return e;
				if(!string.IsNullOrEmpty(friendCode) && string.Equals(e.FriendCode, friendCode, System.StringComparison.OrdinalIgnoreCase)) return e;
			}
			return null;
		}

		public static bool Contains(string puid, string friendCode) => Find(puid, friendCode) != null;

		// Only the ids the server gave for their connection count, not the copy in their player data
		private static ClientData GetClient(PlayerControl p)
		{
			try { return p != null && AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromCharacter(p) : null; }
			catch { return null; }
		}

		private static Entry Find(PlayerControl p)
		{
			if(_entries.Count == 0) return null;
			ClientData client = GetClient(p);
			return client == null ? null : Find(client.ProductUserId, client.FriendCode);
		}

		public static bool IsWhitelisted(PlayerControl p) => Find(p) != null;

		public enum AddResult { Added, AlreadyAdded, Invalid }

		public static AddResult AddFriendCode(string friendCode)
		{
			friendCode = (friendCode ?? "").Trim();
			if(!FriendCodeFormat.IsMatch(friendCode)) return AddResult.Invalid;
			if(Contains(null, friendCode)) return AddResult.AlreadyAdded;

			_entries.Add(new Entry { FriendCode = friendCode });
			Save();
			return AddResult.Added;
		}

		public static AddResult AddPlayer(PlayerControl p)
		{
			ClientData client = GetClient(p);
			if(client == null || (string.IsNullOrEmpty(client.ProductUserId) && string.IsNullOrEmpty(client.FriendCode))) return AddResult.Invalid;
			if(Contains(client.ProductUserId, client.FriendCode)) return AddResult.AlreadyAdded;

			_entries.Add(new Entry { Puid = client.ProductUserId, FriendCode = client.FriendCode, Name = p.Data?.PlayerName });
			Save();
			return AddResult.Added;
		}

		public static void RemovePlayer(PlayerControl p) => Remove(Find(p));

		public static void Remove(Entry entry)
		{
			if(entry != null && _entries.Remove(entry)) Save();
		}

		// Someone added by friend code has no name until we meet them. Also follows name changes.
		public static void SyncName(PlayerControl p)
		{
			Entry entry = Find(p);
			string name = p?.Data?.PlayerName;
			if(entry == null || string.IsNullOrEmpty(name) || entry.Name == name) return;
			entry.Name = name;
			Save();
		}
	}
}
