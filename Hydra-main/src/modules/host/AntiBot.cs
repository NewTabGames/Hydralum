using BepInEx;
using HarmonyLib;
using HydraMenu.anticheat;
using HydraMenu.network;
using InnerNet;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// One player we've seen, kept in the "recorded players" log so they can later be marked as a bot. Carries the
	// full identity we can observe (name, friend code, PUID) plus display info (color, level, platform) so the
	// tracker can show who each player actually is, not just their name.
	internal class RecordedPlayer
	{
		public string name { get; set; }
		public string puid { get; set; }
		public string friendCode { get; set; }
		public int colorId { get; set; } = -1;    // -1 = unknown
		public int level { get; set; } = 0;        // display level (PlayerLevel + 1); 0 = unknown
		public string platform { get; set; }        // friendly platform name; null/"" = unknown
		public long firstSeenTicks { get; set; }   // DateTime.UtcNow.Ticks of first sighting
		public long seenTicks { get; set; }        // DateTime.UtcNow.Ticks of last sighting, for newest-first sorting
	}

	// The "Anti-Bots" tab. A master toggle plus independent protections:
	//
	//  - BlockMeetings (host): holds early EMERGENCY meetings (the button) from the start of the round until
	//    the role reveal finishes. Body reports are never blocked.
	//  - KickBotsInLobby (host): bans any lobby player detected as a bot.
	//  - NonHostAlert (non-host): names each detected bot in chat so the host can kick them.
	//
	// A player is detected as a bot if their PUID/friend code is on the downloaded SpamBots list
	// (augl.net/SpamBots) OR on the user's own CUSTOM bot list (players they marked here). As Anti-Bot runs it
	// also RECORDS every player it sees (name + identity) into a log, so the user can browse past players and
	// mark new bots that aren't on the public list yet. Lists live under <config>/Hydra/AntiBot/.
	internal class AntiBot : Module
	{
		public AntiBot() : base("AntiBot") { }

		// Sub-toggles / settings - persisted to config via the base Module property reflection (like Enabled).
		public bool BlockMeetings { get; set; } = true;
		public bool KickBotsInLobby { get; set; } = false;
		public bool NonHostAlert { get; set; } = false;
		public float NonHostAlertInterval { get; set; } = 7f; // seconds between non-host chat alerts (5-10)

		private static AntiBot Instance => ModuleManager.antiBot;

		// --------------------------------------------------------------------------------- file storage

		private const string SpamBotsUrl = "https://augl.net/SpamBots";
		public static readonly string FolderPath = Path.Combine(Paths.ConfigPath, "Hydra", "AntiBot");
		private static string FilePath => Path.Combine(FolderPath, "botlist.json");       // downloaded augl list
		private static string RecordedPath => Path.Combine(FolderPath, "recorded.json");  // players we've seen
		private static string CustomPath => Path.Combine(FolderPath, "custombots.json");  // user-added bots

		// Generic client only - never send anything that could identify the user.
		private static readonly HttpClient Http = BuildClient();
		private static HttpClient BuildClient()
		{
			HttpClient c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
			c.DefaultRequestHeaders.UserAgent.ParseAdd("Hydralum-AntiBot/1.0");
			return c;
		}

		// Downloaded augl list - written from the background download thread, so guarded by a lock.
		private readonly object _listLock = new object();
		private HashSet<string> _botPuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private HashSet<string> _botFriendCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		// Custom (user-added) bots + recorded players - only ever touched on the main thread, so no lock.
		private readonly HashSet<string> _customPuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private readonly HashSet<string> _customFriendCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private List<BotEntry> _customBots = new List<BotEntry>();
		private List<RecordedPlayer> _recorded = new List<RecordedPlayer>();
		private const int MaxRecorded = 300; // cap the recorded log so it can't grow without bound

		// The recorded log is saved debounced (not on every sighting), so a bot raid - many distinct joiners per
		// second - doesn't trigger a synchronous disk write per player on the game thread. RecordPlayer just marks
		// it dirty; FlushRecordedIfDue writes at most once per interval (and immediately on disable). Main-thread.
		private bool _recordedDirty = false;
		private float _lastRecordedFlush = 0f;
		private const float RecordedFlushInterval = 5f;

		// Fields (NOT properties) so the base Module config reflection never tries to serialize/restore them.
		public volatile string Status = "No bot list downloaded.";
		public volatile int LoadedCount = 0;  // augl list entries loaded
		public volatile int CustomCount = 0;  // custom bot entries
		public int BannedThisSession = 0;     // bots auto-banned since launch
		private volatile bool _fetching = false;
		private DateTime _updatedLocal;       // local time of the last successful load / download
		private volatile bool _hasTimestamp = false;

		private class BotEntry
		{
			public string puid { get; set; }
			public string friendCode { get; set; }
			public string name { get; set; } // only set for custom bots (augl entries leave it null)
		}

		private class BotListFile
		{
			public string source { get; set; }
			public string downloadedUtc { get; set; }
			public int count { get; set; }
			public List<BotEntry> bots { get; set; } = new List<BotEntry>();
		}

		// ------------------------------------------------------------------------------- augl list download

		// Kicked off by the Download / Update button. Fetches + parses + saves + applies on a background thread
		// so the game never stalls; Status reflects progress for the UI.
		public void DownloadBotList()
		{
			if(_fetching) return;
			_fetching = true;
			_hasTimestamp = false;
			Status = "Downloading bot list...";

			Task.Run(async () =>
			{
				try
				{
					using HttpResponseMessage resp = await Http.GetAsync(SpamBotsUrl);
					resp.EnsureSuccessStatusCode();
					string body = await resp.Content.ReadAsStringAsync();

					List<BotEntry> bots = ParseBots(body);
					if(bots.Count == 0)
					{
						Status = "Download failed: no bots found in the response.";
						return;
					}

					SaveJson(bots);
					ApplyBots(bots);
					_updatedLocal = DateTime.Now;
					_hasTimestamp = true; // volatile write publishes _updatedLocal to the UI thread
					Status = $"Bot list: {bots.Count} bots";
				}
				catch(Exception e)
				{
					Status = $"Download failed: {e.Message}";
				}
				finally
				{
					_fetching = false;
				}
			});
		}

		// Loads everything from disk (augl list + recorded log + custom bots). Called on launch and on enable.
		public void LoadBotListFromDisk()
		{
			LoadRecorded();
			LoadCustom();

			try
			{
				if(!File.Exists(FilePath)) { Status = "No bot list downloaded."; return; }

				BotListFile file = JsonSerializer.Deserialize<BotListFile>(File.ReadAllText(FilePath));
				if(file == null || file.bots == null) { Status = "Bot list file was empty or invalid."; return; }

				ApplyBots(file.bots);
				if(DateTime.TryParse(file.downloadedUtc, out DateTime dt)) { _updatedLocal = dt.ToLocalTime(); _hasTimestamp = true; }
				else _hasTimestamp = false;
				Status = $"Bot list: {file.bots.Count} bots";
			}
			catch(Exception e)
			{
				Status = $"Failed to load bot list: {e.Message}";
			}
		}

		// Each bot line is "<32-hex PUID><whitespace><friendcode like name#1234>", wrapped in the page's HTML.
		// Scanning with a regex ignores the HTML entirely and tolerates formatting changes.
		private static List<BotEntry> ParseBots(string body)
		{
			List<BotEntry> list = new List<BotEntry>();
			if(string.IsNullOrEmpty(body)) return list;

			HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var matches = System.Text.RegularExpressions.Regex.Matches(body, @"([0-9a-fA-F]{32})\s+([^\s<]+#\d+)");
			foreach(System.Text.RegularExpressions.Match m in matches)
			{
				if(list.Count >= 200000) break; // sanity cap on untrusted input
				string puid = m.Groups[1].Value.ToLowerInvariant();
				string fc = m.Groups[2].Value;
				if(!seen.Add(puid)) continue; // de-dupe on PUID
				list.Add(new BotEntry { puid = puid, friendCode = fc });
			}
			return list;
		}

		private void ApplyBots(List<BotEntry> bots)
		{
			HashSet<string> puids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> fcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach(BotEntry b in bots)
			{
				if(b == null) continue;
				if(!string.IsNullOrEmpty(b.puid)) puids.Add(b.puid);
				if(!string.IsNullOrEmpty(b.friendCode)) fcs.Add(b.friendCode);
			}

			lock(_listLock)
			{
				_botPuids = puids;
				_botFriendCodes = fcs;
			}
			LoadedCount = bots.Count;
		}

		private static void SaveJson(List<BotEntry> bots)
		{
			try
			{
				if(!Directory.Exists(FolderPath)) Directory.CreateDirectory(FolderPath);
				BotListFile file = new BotListFile
				{
					source = SpamBotsUrl,
					downloadedUtc = DateTime.UtcNow.ToString("o"),
					count = bots.Count,
					bots = bots
				};
				File.WriteAllText(FilePath, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch(Exception e)
			{
				Hydra.Log.LogWarning($"[AntiBot] Failed to save bot list: {e.Message}");
			}
		}

		// ------------------------------------------------------------- recorded players + custom bot list

		// Records a player we've seen (main thread). Dedupes on PUID/friend code, refreshes name + last-seen,
		// caps the log, and persists only when a genuinely new player is added.
		private void RecordPlayer(PlayerControl p)
		{
			try
			{
				if(p == null || p.Data == null || p == PlayerControl.LocalPlayer || p.AmOwner) return;
				(string puid, string fc) = GetIdentity(p);
				if(string.IsNullOrEmpty(puid) && string.IsNullOrEmpty(fc)) return; // no stable identity yet

				string name = p.Data.PlayerName ?? "";
				long now = DateTime.UtcNow.Ticks;

				// Capture the richer display info too (best-effort - any of these can be missing early in a join).
				int colorId = -1;
				int level = 0;
				string platform = "";
				try { if(p.Data.DefaultOutfit != null) colorId = p.Data.DefaultOutfit.ColorId; } catch { }
				try { level = (int)p.Data.PlayerLevel + 1; } catch { }
				try
				{
					ClientData cd = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromCharacter(p) : null;
					if(cd != null && cd.PlatformData != null) platform = PlatformName(cd.PlatformData.Platform);
				}
				catch { }

				foreach(RecordedPlayer r in _recorded)
				{
					if(r == null) continue;
					bool match = (!string.IsNullOrEmpty(puid) && string.Equals(r.puid, puid, StringComparison.OrdinalIgnoreCase))
						|| (!string.IsNullOrEmpty(fc) && string.Equals(r.friendCode, fc, StringComparison.OrdinalIgnoreCase));
					if(match)
					{
						bool changed = false;
						if(!string.IsNullOrEmpty(name) && r.name != name) { r.name = name; changed = true; }
						// Backfill an identity field that wasn't available at the first sighting.
						if(string.IsNullOrEmpty(r.puid) && !string.IsNullOrEmpty(puid)) { r.puid = puid; changed = true; }
						if(string.IsNullOrEmpty(r.friendCode) && !string.IsNullOrEmpty(fc)) { r.friendCode = fc; changed = true; }
						// Fill in / refresh display info as it becomes available.
						if(colorId >= 0 && r.colorId != colorId) { r.colorId = colorId; changed = true; }
						if(level > 0 && r.level != level) { r.level = level; changed = true; }
						if(!string.IsNullOrEmpty(platform) && r.platform != platform) { r.platform = platform; changed = true; }
						r.seenTicks = now;
						if(changed) _recordedDirty = true; // persist a meaningful change (not a bare re-sighting)
						return; // already known - don't churn the file on every sighting
					}
				}

				_recorded.Add(new RecordedPlayer { name = name, puid = puid, friendCode = fc, colorId = colorId, level = level, platform = platform, firstSeenTicks = now, seenTicks = now });

				// Cap: drop the oldest entry if we're over the limit.
				if(_recorded.Count > MaxRecorded)
				{
					int oldest = 0;
					for(int i = 1; i < _recorded.Count; i++)
						if(_recorded[i].seenTicks < _recorded[oldest].seenTicks) oldest = i;
					_recorded.RemoveAt(oldest);
				}

				// Don't write synchronously here: during a bot raid many distinct players join per second and a
				// blocking File.WriteAllText per new player would hitch the game thread. Just mark dirty; the
				// periodic flush (and OnDisable) persists it off the hot path.
				_recordedDirty = true;
			}
			catch { }
		}

		// A snapshot of the recorded log, newest first (safe to iterate while buttons mutate the real lists).
		public List<RecordedPlayer> GetRecordedSnapshot()
		{
			var copy = new List<RecordedPlayer>(_recorded);
			// Sort by FIRST-seen (immutable), newest-discovered first. Sorting by last-seen made the list
			// constantly reshuffle: every player currently in the lobby gets their seenTicks bumped each sweep,
			// so the order flipped every second. First-seen never changes, so rows stay put. (Falls back to
			// seenTicks for pre-existing records saved before firstSeenTicks existed.)
			copy.Sort((a, b) =>
			{
				long ka = a.firstSeenTicks > 0 ? a.firstSeenTicks : a.seenTicks;
				long kb = b.firstSeenTicks > 0 ? b.firstSeenTicks : b.seenTicks;
				return kb.CompareTo(ka);
			});
			return copy;
		}

		public bool IsCustomBot(string puid, string fc)
			=> (!string.IsNullOrEmpty(puid) && _customPuids.Contains(puid))
			|| (!string.IsNullOrEmpty(fc) && _customFriendCodes.Contains(fc));

		// A snapshot of the custom bot list (reusing RecordedPlayer as the DTO: name + identity only). Insertion
		// order, so the list doesn't jump around. Used by the tab to let the user remove individual custom bots.
		public List<RecordedPlayer> GetCustomBotsSnapshot()
		{
			var copy = new List<RecordedPlayer>();
			foreach(BotEntry b in _customBots)
			{
				if(b == null) continue;
				copy.Add(new RecordedPlayer { name = b.name, puid = b.puid, friendCode = b.friendCode });
			}
			return copy;
		}

		// Marks a recorded player as a bot: adds them to the custom list (merged into detection) + persists.
		public void AddCustomBot(RecordedPlayer rp)
		{
			if(rp == null) return;
			if(string.IsNullOrEmpty(rp.puid) && string.IsNullOrEmpty(rp.friendCode)) return;
			if(IsCustomBot(rp.puid, rp.friendCode)) return; // already added

			_customBots.Add(new BotEntry { puid = rp.puid, friendCode = rp.friendCode, name = rp.name });
			if(!string.IsNullOrEmpty(rp.puid)) _customPuids.Add(rp.puid);
			if(!string.IsNullOrEmpty(rp.friendCode)) _customFriendCodes.Add(rp.friendCode);
			CustomCount = _customBots.Count;
			SaveCustom();
		}

		public void RemoveCustomBot(string puid, string fc)
		{
			_customBots.RemoveAll(b => b != null &&
				((!string.IsNullOrEmpty(puid) && b.puid == puid) || (!string.IsNullOrEmpty(fc) && b.friendCode == fc)));
			RebuildCustomSets();
			SaveCustom();
		}

		public void ClearRecorded()
		{
			_recorded.Clear();
			_recordedDirty = false;
			SaveRecorded();
		}

		public void ClearCustomBots()
		{
			_customBots.Clear();
			RebuildCustomSets();
			SaveCustom();
		}

		private void RebuildCustomSets()
		{
			_customPuids.Clear();
			_customFriendCodes.Clear();
			foreach(BotEntry b in _customBots)
			{
				if(b == null) continue;
				if(!string.IsNullOrEmpty(b.puid)) _customPuids.Add(b.puid);
				if(!string.IsNullOrEmpty(b.friendCode)) _customFriendCodes.Add(b.friendCode);
			}
			CustomCount = _customBots.Count;
		}

		private void SaveRecorded()
		{
			try
			{
				if(!Directory.Exists(FolderPath)) Directory.CreateDirectory(FolderPath);
				File.WriteAllText(RecordedPath, JsonSerializer.Serialize(_recorded, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch(Exception e) { Hydra.Log.LogWarning($"[AntiBot] Failed to save recorded players: {e.Message}"); }
		}

		// Writes the recorded log if it's dirty and either forced or the debounce interval has elapsed.
		// Main-thread only (reads Time.unscaledTime); called periodically from the sweep and on disable.
		private void FlushRecordedIfDue(bool force)
		{
			if(!_recordedDirty) return;
			if(!force && Time.unscaledTime - _lastRecordedFlush < RecordedFlushInterval) return;
			_lastRecordedFlush = Time.unscaledTime;
			_recordedDirty = false;
			SaveRecorded();
		}

		private void LoadRecorded()
		{
			try
			{
				if(!File.Exists(RecordedPath)) return;
				var list = JsonSerializer.Deserialize<List<RecordedPlayer>>(File.ReadAllText(RecordedPath));
				if(list != null) _recorded = list.FindAll(x => x != null); // drop null entries from a corrupted / hand-edited file
			}
			catch { }
		}

		private void SaveCustom()
		{
			try
			{
				if(!Directory.Exists(FolderPath)) Directory.CreateDirectory(FolderPath);
				File.WriteAllText(CustomPath, JsonSerializer.Serialize(_customBots, new JsonSerializerOptions { WriteIndented = true }));
			}
			catch(Exception e) { Hydra.Log.LogWarning($"[AntiBot] Failed to save custom bots: {e.Message}"); }
		}

		private void LoadCustom()
		{
			try
			{
				if(!File.Exists(CustomPath)) return;
				var list = JsonSerializer.Deserialize<List<BotEntry>>(File.ReadAllText(CustomPath));
				if(list != null)
				{
					_customBots = list;
					RebuildCustomSets();
				}
			}
			catch { }
		}

		// ------------------------------------------------------------------------------------ bot detection

		// A player is a bot if their PUID or friend code is on the downloaded SpamBots list OR the user's own
		// custom list. Identity-based, so renaming can't evade it. Flagged mod-menu users are NOT treated as
		// bots here (they stay in the Blacklist / Auto-Kick system).
		private bool IsKnownBot(PlayerControl p)
		{
			try
			{
				if(Whitelist.IsWhitelisted(p)) return false;
				(string puid, string fc) = GetIdentity(p);
				lock(_listLock)
				{
					if(!string.IsNullOrEmpty(puid) && _botPuids.Contains(puid)) return true;
					if(!string.IsNullOrEmpty(fc) && _botFriendCodes.Contains(fc)) return true;
				}
				if(IsCustomBot(puid, fc)) return true;
			}
			catch { }
			return false;
		}

		private static (string puid, string fc) GetIdentity(PlayerControl p)
		{
			string puid = null;
			string fc = null;
			try
			{
				if(p.Data != null && !string.IsNullOrEmpty(p.Data.FriendCode)) fc = p.Data.FriendCode;

				ClientData cd = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromCharacter(p) : null;
				if(cd != null)
				{
					if(!string.IsNullOrEmpty(cd.ProductUserId)) puid = cd.ProductUserId;
					if(string.IsNullOrEmpty(fc) && !string.IsNullOrEmpty(cd.FriendCode)) fc = cd.FriendCode;
				}
			}
			catch { }
			return (puid, fc);
		}

		// Maps the AU Platforms enum to a short friendly name for the tracker.
		private static string PlatformName(Platforms platform)
		{
			switch(platform)
			{
				case Platforms.StandaloneSteamPC: return "Steam";
				case Platforms.StandaloneEpicPC: return "Epic";
				case Platforms.StandaloneItch: return "Itch.io";
				case Platforms.StandaloneMac: return "Mac";
				case Platforms.StandaloneWin10: return "MS Store";
				case Platforms.Xbox: return "Xbox";
				case Platforms.Playstation: return "PlayStation";
				case Platforms.Switch: return "Switch";
				case Platforms.Android: return "Android";
				case Platforms.IPhone: return "iOS";
				default: return platform.ToString();
			}
		}

		// --------------------------------------------------------------------------- kick bots in lobby (host)

		private readonly Dictionary<int, long> _lastKick = new Dictionary<int, long>();
		private const long KickCooldownMs = 5000;
		private readonly Dictionary<byte, float> _lastSweep = new Dictionary<byte, float>();

		// Flags a detected bot and, when host + Kick-bots is on, bans them. Flagging is done for everyone (so
		// the bot is remembered on the Blacklist / shows the [Flagged] tag) regardless of host.
		private void ProcessPlayer(PlayerControl p)
		{
			try
			{
				if(p == null || p.Data == null || p.Data.Disconnected) return;
				if(p == PlayerControl.LocalPlayer || p.AmOwner) return;
				if(!IsKnownBot(p)) return;

				// Flag it - adds to the persistent Blacklist (respects the Blacklist's Auto-Detect toggle).
				try { Blacklist.AutoFlag(p, "Anti-Bot: known spam bot"); } catch { }

				// As host with Kick-bots on, ban them now (throttled per owner id).
				if(KickBotsInLobby && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
				{
					int ownerId = p.OwnerId;
					long now = Environment.TickCount64;
					if(_lastKick.TryGetValue(ownerId, out long last) && now - last < KickCooldownMs) return;
					_lastKick[ownerId] = now;

					string who = p.Data.PlayerName ?? "A bot";
					AmongUsClient.Instance.KickPlayer(ownerId, true); // host ban (the list is of rejoin bots)
					BannedThisSession++;
					Hydra.notifications.Send("Anti-Bot", $"Banned known bot: {who}.", 5);
				}
			}
			catch { }
		}

		private void OnPlayerJoin(PlayerControl p, ClientData cd)
		{
			if(!Enabled) return;
			RecordPlayer(p);
			if(LobbyBehaviour.Instance != null) ProcessPlayer(p);
		}

		// Per-player sweep: records everyone we see, drives the non-host alert, and (in a lobby, as host) bans
		// bots. Throttled per player; only runs while the master Anti-Bot toggle is on.
		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
		class LobbySweep
		{
			static void Postfix(PlayerControl __instance)
			{
				try
				{
					AntiBot m = Instance;
					if(!m.Enabled) return;
					if(__instance == null) return;

					// Non-host chat alert ticks once per frame (on the local player's update); never process self.
					if(__instance == PlayerControl.LocalPlayer)
					{
						m.FlushRecordedIfDue(false); // debounced save of the recorded log (off the per-player hot path)
						if(LobbyBehaviour.Instance != null) m.TickNonHostAlert();
						return;
					}

					byte id = __instance.PlayerId;
					float now = Time.unscaledTime;
					if(m._lastSweep.TryGetValue(id, out float last) && now - last < 1.0f) return;
					m._lastSweep[id] = now;

					m.RecordPlayer(__instance);           // record every player we come across
					if(LobbyBehaviour.Instance != null) m.ProcessPlayer(__instance); // kick/flag only applies in the lobby
				}
				catch { }
			}
		}

		// --------------------------------------------------------------------- ask host to kick (non-host chat)

		private float _lastAlert = 0f;

		private void TickNonHostAlert()
		{
			try
			{
				if(!NonHostAlert) return;
				if(AmongUsClient.Instance == null || AmongUsClient.Instance.AmHost) return; // non-host only

				float now = Time.unscaledTime;
				if(now - _lastAlert < Mathf.Clamp(NonHostAlertInterval, 5f, 10f)) return;

				List<string> names = new List<string>();
				foreach(PlayerControl p in PlayerControl.AllPlayerControls)
				{
					if(p == null || p.Data == null || p == PlayerControl.LocalPlayer || p.AmOwner) continue;
					if(p.Data.Disconnected) continue;
					if(!IsKnownBot(p)) continue;

					string n = p.Data.PlayerName;
					if(!string.IsNullOrEmpty(n)) names.Add(n);
					if(names.Count >= 3) break; // keep the chat line short
				}

				if(names.Count == 0) return; // nothing to report - don't reset the timer so a new bot alerts promptly
				_lastAlert = now;

				string list = string.Join(", ", names);
				string msg = names.Count == 1
					? $"Anti-Bot Plugin: {list} is a bot, please kick them"
					: $"Anti-Bot Plugin: {list} are bots, please kick them";
				SendChat(msg);
			}
			catch { }
		}

		private static void SendChat(string text)
		{
			try
			{
				if(PlayerControl.LocalPlayer == null) return;
				BatchedMessage batch = new BatchedMessage();
				batch.QueueSendChat(PlayerControl.LocalPlayer, text);
				batch.FinishBatch();
			}
			catch { }
		}

		// ---------------------------------------------------------------------------------- status line / clock

		// Composes the UI status line, formatting the "updated" time LIVE so it follows the menu's 24hr/12hr
		// rule (Malum's Config -> Account -> Time Format) instead of a format baked in at download time.
		public string GetStatusLine()
		{
			if(_hasTimestamp)
			{
				try { return $"{Status} (updated {_updatedLocal.ToString($"MMM d, {TimeFmt()}")})"; }
				catch { }
			}
			return Status;
		}

		// Reads Malum's "Time Format" setting (CheatToggles.chatTimestamp24hr) across assemblies so our
		// timestamps match the rest of the menu. The FieldInfo is cached once found; defaults to 24-hour if
		// Malum isn't loaded.
		private static System.Reflection.FieldInfo _clockField;
		private static bool Clock24h()
		{
			try
			{
				if(_clockField == null)
				{
					foreach(var asm in AppDomain.CurrentDomain.GetAssemblies())
					{
						Type t = asm.GetType("MalumMenu.CheatToggles");
						if(t != null)
						{
							_clockField = t.GetField("chatTimestamp24hr", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
							if(_clockField != null) break;
						}
					}
				}
				if(_clockField != null) return (bool)_clockField.GetValue(null);
			}
			catch { }
			return true; // Malum not present -> default to 24-hour
		}

		private static string TimeFmt() => Clock24h() ? "HH:mm" : "h:mm tt";

		// ------------------------------------------------------------------- block meetings until roles (host)

		private bool _rolesRevealed = false;
		private float _introStartTime = 0f;
		private float _lastBlockNotify = 0f;
		private const float MaxBlockSeconds = 60f; // safety: never hold meetings longer than this per round

		// Intro (role reveal) starts: re-arm the block for this round.
		[HarmonyPatch(typeof(IntroCutscene), "CoBegin")]
		class IntroBegin
		{
			static void Prefix()
			{
				Instance._rolesRevealed = false;
				Instance._introStartTime = Time.time;
			}
		}

		// Intro (role reveal) finished and players gain control: lift the block.
		[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
		class IntroEnd
		{
			static void Postfix()
			{
				Instance._rolesRevealed = true;
			}
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.ReportDeadBody))]
		class BlockReport
		{
			// target == null  -> an EMERGENCY meeting (the button); this is what bots spam at round start.
			// target != null  -> a BODY report; always allow it so legit reports work (incl. in freeplay,
			// where the role-reveal signal may never flip _rolesRevealed and would otherwise block reports).
			static bool Prefix(PlayerControl __instance, NetworkedPlayerInfo target)
			{
				AntiBot m = Instance;
				if(!m.Enabled || !m.BlockMeetings) return true;
				if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return true;
				if(target != null) return true; // only hold emergency meetings, never block reporting a body
				if(m._rolesRevealed) return true;
				if(Time.time - m._introStartTime > MaxBlockSeconds) return true; // safety: never stuck blocking

				if(Time.time - m._lastBlockNotify > 3f)
				{
					m._lastBlockNotify = Time.time;
					string who = (__instance != null && __instance.Data != null) ? __instance.Data.PlayerName : "A player";
					Hydra.notifications.Send("Anti-Bot", $"Held an early emergency meeting by {who} until roles are revealed.");
				}

				return false; // skip ReportDeadBody -> no emergency meeting starts for anyone
			}
		}

		// ------------------------------------------------------------------------------------- module lifecycle

		protected override void OnEnable()
		{
			EventCoordinator.OnPlayerJoin += OnPlayerJoin;
			if(LoadedCount == 0 && CustomCount == 0 && _recorded.Count == 0) LoadBotListFromDisk();
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnPlayerJoin -= OnPlayerJoin;
			FlushRecordedIfDue(true); // persist any pending recorded-log changes immediately
		}
	}
}
