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
	// The AI tab: sends one message to hydralum-core, which answers in 100 characters or less. Only the message, the
	// last few before it and the round you're in (RoundNotes) are sent. The chat is kept in a file here, and the backend keeps each question and answer without who asked,
	// both for 12 hours. The limits are the backend's (AI_WAIT and the ones below it in worker.js), the wait here only shows them.
	public static class AiChat
	{
		public class Message
		{
			public bool Mine;
			public string Text;
			public long Time;      // unix seconds
		}

		private const int MaxReplyLength = 220;
		private const int MaxKept = 60;
		private const long KeepSeconds = 12 * 60 * 60;      // as long as Hydralum Chat's messages
		private const int Memory = 3;            // earlier questions sent along, so it knows what "it" is (AI_MEMORY in worker.js)
		private const float WaitSeconds = 5f;
		private const float RetrySeconds = 3f;   // when no answer was used up
		private const float StatusRetrySeconds = 30f;

		// How many messages are left today, and the seconds until there are new ones
		private class Status
		{
			public int Left, Limit, Reset;
		}

		private static readonly HttpClient Http = CreateClient();
		private static readonly ConcurrentQueue<(string reply, string error, float wait, int chat)> finished = new ConcurrentQueue<(string, string, float, int)>();
		private static readonly ConcurrentQueue<Status> statuses = new ConcurrentQueue<Status>();
		private static Status status;      // null until the backend told us
		private static float resetAt, nextStatusAsk;
		public static bool dumb = false;   // the Dumb AI toggle
		private static float nextSend;
		private static int chat;   // goes up with Clear, so an answer to a cleared message doesn't show up

		// Only touched from OnGUI. Requests wait in the queue until ApplyFinished picks them up.
		public static readonly List<Message> Messages = Load();
		public static bool Waiting { get; private set; }
		public static string Error { get; private set; } = "";

		private static HttpClient CreateClient()
		{
			var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
			c.DefaultRequestHeaders.UserAgent.ParseAdd("HydralumChat/1.0");
			return c;
		}

		/// <summary>Seconds until the next message can be sent, 0 when it can.</summary>
		public static int SecondsLeft => Math.Max(0, (int)Math.Ceiling(nextSend - UnityEngine.Time.realtimeSinceStartup));

		/// <summary>Messages left today and when they reset, or empty while that isn't known. Call while the tab is drawn.</summary>
		public static string LimitText()
		{
			float now = UnityEngine.Time.realtimeSinceStartup;
			while(statuses.TryDequeue(out Status s))
			{
				status = s;
				resetAt = now + s.Reset;
			}
			if(status != null && now >= resetAt) status = null;      // a new day
			if(status == null)
			{
				AskStatus(now);
				return "";
			}

			int left = (int)Math.Ceiling(resetAt - now);
			string time = left >= 3600 ? $"{left / 3600}h {left / 60 % 60}m" : left >= 60 ? $"{left / 60}m {left % 60}s" : $"{left}s";
			return $"{status.Left}/{status.Limit} left, resets in {time}";
		}

		private static long lastReset = -1;      // -1 until the backend told us

		/// <summary>Tells the player when everyone got their messages back. Resets from before the game started don't count.</summary>
		public static void CheckReset()
		{
			if(AppDomain.CurrentDomain.GetData("HydralumAiReset") is not long reset || reset == lastReset) return;
			bool first = lastReset < 0;
			lastReset = reset;
			if(first) return;

			status = null;
			nextStatusAsk = 0f;
			Error = "";
			Hydra.notifications.Send("Hydralum AI", "The AI question limit was reset!", 8);
		}

		private static void AskStatus(float now)
		{
			if(now < nextStatusAsk) return;
			nextStatusAsk = now + StatusRetrySeconds;
			Task.Run(async () =>
			{
				try
				{
					using var doc = JsonDocument.Parse(await Http.GetStringAsync($"{PresenceTracker.BackendUrl}/ai"));
					ReadStatus(doc.RootElement);
				}
				catch { }
			});
		}

		private static void ReadStatus(JsonElement root)
		{
			if(root.TryGetProperty("left", out var l) && l.TryGetInt32(out int left) && root.TryGetProperty("limit", out var m) && m.TryGetInt32(out int limit)
				&& root.TryGetProperty("reset", out var r) && r.TryGetInt32(out int reset))
				statuses.Enqueue(new Status { Left = left, Limit = limit, Reset = Math.Clamp(reset, 1, 86400) });
		}

		/// <summary>Call only during the Layout event: it changes how many rows there are. True when something was added.</summary>
		public static bool ApplyFinished()
		{
			bool added = false;
			RemoveOld();
			while(finished.TryDequeue(out var f))
			{
				Waiting = false;
				// The full wait already runs since the message was sent, unless the backend says otherwise
				if(f.wait > 0f) nextSend = UnityEngine.Time.realtimeSinceStartup + f.wait;
				if(f.chat != chat) continue;
				Error = f.error;
				if(f.reply.Length == 0) continue;
				Add(false, f.reply);
				added = true;
			}
			return added;
		}

		/// <summary>False when it has to wait, so the text stays in the box. Call only outside of drawing the messages.</summary>
		public static bool Send(string text)
		{
			text = HydralumChat.Clean(text, HydralumChat.MaxTextLength);
			if(text.Length == 0 || Waiting || SecondsLeft > 0) return false;

			Error = "";
			Waiting = true;
			nextSend = UnityEngine.Time.realtimeSinceStartup + WaitSeconds;
			var history = History();
			string round = RoundNotes.Describe();
			Add(true, text);

			int from = chat;
			bool wantDumb = dumb;
			Task.Run(async () =>
			{
				try
				{
					var (reply, error, wait) = await RequestAsync(text, wantDumb, history, round);
					finished.Enqueue((reply, error, wait, from));
				}
				catch { finished.Enqueue(("", "Couldn't reach the AI.", RetrySeconds, from)); }
			});
			return true;
		}

		public static void Clear()
		{
			chat++;
			Messages.Clear();
			Save();
			Error = "";
		}

		// The last questions that got an answer
		private static List<Dictionary<string, string>> History()
		{
			var list = new List<Dictionary<string, string>>();
			for(int i = 1; i < Messages.Count; i++)
			{
				if(!Messages[i].Mine && Messages[i - 1].Mine) list.Add(new Dictionary<string, string> { ["q"] = Messages[i - 1].Text, ["a"] = Messages[i].Text });
			}
			if(list.Count > Memory) list.RemoveRange(0, list.Count - Memory);
			return list;
		}

		private static void Add(bool mine, string text)
		{
			Messages.Add(new Message { Mine = mine, Text = text, Time = Now });
			if(Messages.Count > MaxKept) Messages.RemoveAt(0);
			Save();
		}

		private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

		private static bool Old(Message m) => Now - m.Time >= KeepSeconds;

		// The oldest is always the first one
		private static void RemoveOld()
		{
			if(Messages.Count > 0 && Old(Messages[0]) && Messages.RemoveAll(Old) > 0) Save();
		}

		// ---- The file, so the chat is still there after a restart ----

		private static string SavedFile => Path.Combine(ConfigFolders.Hydralum, "AiChat.json");

		private static List<Message> Load()
		{
			var list = new List<Message>();
			try
			{
				if(!File.Exists(SavedFile)) return list;
				using var doc = JsonDocument.Parse(File.ReadAllText(SavedFile));
				foreach(var m in doc.RootElement.EnumerateArray())
				{
					string text = HydralumChat.Clean(m.GetProperty("text").GetString() ?? "", MaxReplyLength);
					var message = new Message { Mine = m.GetProperty("from").GetString() == "me", Text = text, Time = Math.Min(Now, long.Parse(m.GetProperty("time").GetString() ?? "0")) };
					if(text.Length > 0 && !Old(message)) list.Add(message);
				}
				if(list.Count > MaxKept) list.RemoveRange(0, list.Count - MaxKept);
			}
			catch { }      // a broken file is the same as an empty chat, and the next message replaces it
			return list;
		}

		private static void Save()
		{
			try
			{
				var list = new List<Dictionary<string, string>>();
				foreach(var m in Messages) list.Add(new Dictionary<string, string> { ["from"] = m.Mine ? "me" : "ai", ["text"] = m.Text, ["time"] = m.Time.ToString() });
				Directory.CreateDirectory(ConfigFolders.Hydralum);
				// Written next to it first, so closing the game halfway can't leave half a file
				string half = SavedFile + ".tmp";
				File.WriteAllText(half, JsonSerializer.Serialize(list));
				File.Move(half, SavedFile, true);
			}
			catch { }
		}

		private static async Task<(string reply, string error, float wait)> RequestAsync(string text, bool wantDumb, List<Dictionary<string, string>> history, string round)
		{
			string body = JsonSerializer.Serialize(new Dictionary<string, object> { ["text"] = text, ["dumb"] = wantDumb, ["history"] = history, ["round"] = round });
			using var content = new StringContent(body, Encoding.UTF8, "application/json");
			using var res = await Http.PostAsync($"{PresenceTracker.BackendUrl}/ai", content);
			using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
			var root = doc.RootElement;
			ReadStatus(root);

			if(res.IsSuccessStatusCode && root.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
			{
				string reply = HydralumChat.Clean(t.GetString(), MaxReplyLength);
				if(reply.Length > 0) return (reply, "", 0f);
			}

			string error = root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String ? err.GetString() : "";
			if(error == "sleeping") return ("im sleeping, come back tomorrow", "", 0f);
			if(error == "limit") return ("", "That was your last message for today.", 0f);
			if(error == "wait")
			{
				float wait = root.TryGetProperty("wait", out var w) && w.TryGetInt32(out int seconds) ? Math.Clamp(seconds, 1, 60) : WaitSeconds;
				return ("", "Slow down a little.", wait);
			}
			if(error == "busy") return ("", "The AI is busy. Try again.", 0f);
			return ("", "The AI isn't available right now.", 0f);
		}
	}
}
