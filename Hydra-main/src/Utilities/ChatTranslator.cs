using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace HydraMenu
{
	// Translates Hydralum Chat messages, one at a time when you ask for it. The chat itself stays on Firebase; only the
	// text of the message and the language you picked go to hydralum-core, which does the translating.
	public static class ChatTranslator
	{
		// Codes have to match TRANSLATE_LANGS in the backend's worker.js
		public static readonly (string code, string name)[] Languages =
		{
			("en", "English"), ("es", "Spanish"), ("pt", "Portuguese"), ("fr", "French"), ("de", "German"), ("it", "Italian"),
			("nl", "Dutch"), ("pl", "Polish"), ("tr", "Turkish"), ("ru", "Russian"), ("uk", "Ukrainian"), ("fil", "Filipino"),
			("id", "Indonesian"), ("vi", "Vietnamese"), ("ja", "Japanese"), ("ko", "Korean"), ("zh", "Chinese"),
		};

		public class Entry
		{
			public string Key;
			public string Language;
			public long Ts;
			public bool Loading;
			public bool Shown;
			public bool Failed;
			public string Text = "";
		}

		// What's kept on disk, so a translation is still there after a restart
		public class SavedTranslation
		{
			public string Text { get; set; }
			public long Ts { get; set; }
			public bool Shown { get; set; }
		}

		private const int MaxTranslationLength = 400;
		private const long KeepMs = 12L * 60 * 60 * 1000;   // as long as the messages themselves
		private static readonly HttpClient Http = CreateClient();
		// Only touched from OnGUI. Finished requests wait in the queue until ApplyFinished picks them up.
		private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
		private static readonly ConcurrentQueue<(Entry entry, string text, bool failed)> finished = new ConcurrentQueue<(Entry, string, bool)>();

		private static Dictionary<string, SavedTranslation> saved;
		private static string SavePath => Path.Combine(ConfigFolders.Hydralum, "ChatTranslations.json");

		private static string language = "en";
		public static string Language
		{
			get => language;
			set
			{
				if(value == language || Array.FindIndex(Languages, l => l.code == value) < 0) return;
				language = value;
				entries.Clear();   // those were in the old language
			}
		}

		public static string LanguageName => Array.Find(Languages, l => l.code == language).name;

		private static HttpClient CreateClient()
		{
			var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
			c.DefaultRequestHeaders.UserAgent.ParseAdd("HydralumChat/1.0");
			return c;
		}

		public static Entry Get(string messageKey)
		{
			if(entries.TryGetValue(messageKey, out var e)) return e;
			if(saved == null) LoadSaved();
			if(!saved.TryGetValue(SaveKey(language, messageKey), out var s)) return null;
			e = new Entry { Key = messageKey, Language = language, Ts = s.Ts, Text = s.Text, Shown = s.Shown };
			entries[messageKey] = e;
			return e;
		}

		private static string SaveKey(string lang, string messageKey) => lang + "|" + messageKey;

		private static void LoadSaved()
		{
			saved = new Dictionary<string, SavedTranslation>();
			try
			{
				if(!File.Exists(SavePath)) return;
				var loaded = JsonSerializer.Deserialize<Dictionary<string, SavedTranslation>>(File.ReadAllText(SavePath));
				if(loaded == null) return;
				foreach(var pair in loaded)
				{
					if(pair.Value == null) continue;
					pair.Value.Text = HydralumChat.Clean(pair.Value.Text, MaxTranslationLength);
					if(pair.Value.Text.Length > 0) saved[pair.Key] = pair.Value;
				}
			}
			catch { }
		}

		private static void Save(Entry e)
		{
			if(saved == null) LoadSaved();
			saved[SaveKey(e.Language, e.Key)] = new SavedTranslation { Text = e.Text, Ts = e.Ts, Shown = e.Shown };

			long cutoff = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - KeepMs;
			var expired = new List<string>();
			foreach(var pair in saved) if(pair.Value.Ts < cutoff) expired.Add(pair.Key);
			foreach(string key in expired) saved.Remove(key);

			try
			{
				Directory.CreateDirectory(ConfigFolders.Hydralum);
				File.WriteAllText(SavePath, JsonSerializer.Serialize(saved));
			}
			catch { }
		}

		/// <summary>Call only during the Layout event: it changes how many lines a message takes up.</summary>
		public static void ApplyFinished()
		{
			while(finished.TryDequeue(out var f))
			{
				f.entry.Loading = false;
				f.entry.Failed = f.failed;
				f.entry.Text = f.text;
				f.entry.Shown = true;
				if(!f.failed) Save(f.entry);
			}
		}

		/// <summary>Translate a message, or show/hide the translation it already has.</summary>
		public static void Toggle(HydralumChat.Message m)
		{
			var e = Get(m.Key);
			if(e != null)
			{
				if(e.Loading) return;
				if(!e.Failed)
				{
					e.Shown = !e.Shown;
					Save(e);
					return;
				}
			}

			// Messages only live for 12 hours, so old entries are never needed again
			if(entries.Count > 500) entries.Clear();
			var entry = new Entry { Key = m.Key, Language = language, Ts = m.Ts, Loading = true };
			entries[m.Key] = entry;
			string text = m.Text, lang = language;
			Task.Run(async () =>
			{
				string result;
				bool failed = false;
				try { (result, failed) = await RequestAsync(text, lang); }
				catch { result = "Couldn't reach the translator."; failed = true; }
				finished.Enqueue((entry, result, failed));
			});
		}

		private static async Task<(string text, bool failed)> RequestAsync(string text, string lang)
		{
			string body = JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = text, ["lang"] = lang });
			using var content = new StringContent(body, Encoding.UTF8, "application/json");
			using var res = await Http.PostAsync($"{PresenceTracker.BackendUrl}/translate", content);
			using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
			var root = doc.RootElement;

			if(res.IsSuccessStatusCode && root.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
			{
				string translated = HydralumChat.Clean(t.GetString(), MaxTranslationLength);
				if(translated.Length == 0) return ("Couldn't translate this one.", true);
				if(string.Equals(translated, text, StringComparison.OrdinalIgnoreCase)) return ("Nothing to translate.", false);
				return (translated, false);
			}

			string error = root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String ? err.GetString() : "";
			if(error == "slow") return ("Too many translations. Wait a minute.", true);
			if(error == "quota") return ("Translations are used up for today.", true);
			if(error == "busy") return ("The translator is busy. Try again.", true);
			return ("Translation isn't available right now.", true);
		}
	}
}
