using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace HydraMenu
{
	// Hydralum Chat: one global chat room for everyone running the menu. It lives on its own Firebase Realtime
	// Database (not hydralum-core), so chat traffic never eats the main backend's quota.
	//
	// - Each client signs in anonymously (Firebase Auth REST), which gives it a uid the database rules use to
	//   rate-limit it and to stop it writing messages as someone else's uid.
	// - Sending is one multi-path PATCH: the message (uid, Among Us name, text, server time) plus chat/last/<uid>.
	//   The rules only accept it if both carry the server time and the previous message was 5s+ ago.
	// - Messages are kept for 12 hours: clients only fetch/show the last 12 hours, and the rules let any
	//   signed-in client delete a message once it's older than that, which every open chat does in the background.
	//
	// The rules live with the other private backend files: Others/hydralum-chat/database.rules.json.
	public static class HydralumChat
	{
		// Firebase web config. Both are public by design (they ship in the DLL); the database rules protect the data.
		private const string DatabaseUrl = "https://hydralum-chat-default-rtdb.firebaseio.com";
		private const string ApiKey = "AIzaSyA-VxjafwBfzWamUuQmBg3Q5PHknMQt79s";

		public const int MaxTextLength = 150;
		public const int MaxNameLength = 24;
		private const long KeepMs = 12L * 60 * 60 * 1000;
		private const double SendCooldownSeconds = 5.2;   // the rules allow one message per 5s
		private const double PollSeconds = 5;
		private const double BackgroundPollSeconds = 20;   // with notifications on and the Chat tab closed
		private const double CleanupSeconds = 60;
		private const int MaxKept = 300;

		public static bool Configured => DatabaseUrl.Length > 0 && ApiKey.Length > 0;

		public class Message
		{
			public string Key;
			public string Uid;
			public string Name;
			public string Color;   // "#RRGGBB" from the sender's Among Us color when they sent it, or "" if none
			public string Text;
			public long Ts;
		}

		private static readonly HttpClient Http = CreateClient();
		private static readonly object Gate = new object();
		private static readonly Dictionary<string, Message> byKey = new Dictionary<string, Message>();
		private static List<Message> ordered = new List<Message>();

		private static string uid = "";
		private static string idToken = "";
		private static string refreshToken = "";
		private static DateTime tokenExpiresUtc = DateTime.MinValue;
		private static readonly SemaphoreSlim authLock = new SemaphoreSlim(1, 1);

		private static long serverOffsetMs = 0;   // server time - local time, from the HTTP Date header
		private static long lastSeenTs = 0;
		private static volatile bool polling = false;
		private static volatile bool sending = false;
		private static DateTime lastPollUtc = DateTime.MinValue;
		private static DateTime nextCleanupUtc = DateTime.MinValue;
		private static DateTime nextSendUtc = DateTime.MinValue;

		/// <summary>Bumped whenever the message list changes, so the UI knows to scroll down.</summary>
		public static int Version { get; private set; }
		// What the tab shows under the box. Poll problems stay until a poll works; send problems fade after 8s.
		private static volatile string pollStatus = "";
		private static volatile string sendStatus = "";
		private static DateTime sendStatusUntil = DateTime.MinValue;
		public static string Status => pollStatus.Length > 0 ? pollStatus : (DateTime.UtcNow < sendStatusUntil ? sendStatus : "");

		private static void SetSendStatus(string s)
		{
			sendStatus = s ?? "";
			sendStatusUntil = DateTime.UtcNow.AddSeconds(8);
		}
		public static bool Sending => sending;
		public static string MyUid => uid;

		private static HttpClient CreateClient()
		{
			var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
			c.DefaultRequestHeaders.UserAgent.ParseAdd("HydralumChat/1.0");
			return c;
		}

		private static long ServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + serverOffsetMs;

		public static List<Message> Snapshot()
		{
			long cutoff = ServerNowMs - KeepMs;
			lock(Gate)
			{
				var list = new List<Message>(ordered.Count);
				foreach(var m in ordered) if(m.Ts >= cutoff) list.Add(m);
				return list;
			}
		}

		public static double CooldownLeft => Math.Max(0, (nextSendUtc - DateTime.UtcNow).TotalSeconds);

		// ---- Notifications ----
		public static bool notificationsEnabled = false;
		private const int MaxPopups = 3;
		private const int PopupTextLength = 90;   // what fits in a notification box
		// True until a check has gone through with notifications on, so messages from before that don't pop up
		private static volatile bool catchingUp = true;
		private static readonly List<Message> unseen = new List<Message>();

		// Called every frame. The Chat tab does its own checking while it's open.
		public static void UpdateNotifications(bool tabOpen)
		{
			bool enabled = notificationsEnabled && !Hydra.notifications.disableNotifications;
			if(!enabled) catchingUp = true;
			else if(!tabOpen) Poll(BackgroundPollSeconds);

			List<Message> arrived;
			lock(Gate)
			{
				if(unseen.Count == 0) return;
				arrived = new List<Message>(unseen);
				unseen.Clear();
			}
			if(!enabled || tabOpen) return;

			if(arrived.Count > MaxPopups)
			{
				Hydra.notifications.Send("Hydralum Chat Notification", $"{arrived.Count} new messages", 6);
				return;
			}
			foreach(var m in arrived)
			{
				string text = m.Text.Length > PopupTextLength ? m.Text.Substring(0, PopupTextLength) + "..." : m.Text;
				Hydra.notifications.Send("Hydralum Chat Notification", $"{m.Name}: {text}", 6);
			}
		}

		// Called every frame the Chat tab is on screen.
		public static void Tick() => Poll(PollSeconds);

		private static void Poll(double interval)
		{
			if(!Configured || polling) return;
			DateTime now = DateTime.UtcNow;
			if((now - lastPollUtc).TotalSeconds < interval) return;
			lastPollUtc = now;
			polling = true;
			Task.Run(async () =>
			{
				try
				{
					await PollAsync();
					if(DateTime.UtcNow >= nextCleanupUtc)
					{
						nextCleanupUtc = DateTime.UtcNow.AddSeconds(CleanupSeconds);
						await CleanupAsync();
					}
				}
				catch(Exception ex) { pollStatus = "Can't reach the chat (" + ShortError(ex) + ")"; }
				finally { polling = false; }
			});
		}

		/// <summary>Returns an error to show, or null if the message was handed off for sending.</summary>
		public static string Send(string text, string name, string color)
		{
			if(!Configured) return "Chat isn't set up yet.";
			text = Clean(text, MaxTextLength);
			if(text.Length == 0) return "Type a message first.";
			if(sending) return "Still sending...";
			if(DateTime.UtcNow < nextSendUtc) return "Slow down a little.";

			name = Clean(name, MaxNameLength);
			if(name.Length == 0) name = "Player";
			color = IsHexColor(color) ? color : "";

			sending = true;
			Task.Run(async () =>
			{
				try
				{
					SetSendStatus(await SendAsync(text, name, color));
					lastPollUtc = DateTime.MinValue;   // show it right away
				}
				catch(Exception ex) { SetSendStatus("Couldn't send (" + ShortError(ex) + ")"); }
				finally
				{
					// Counted from when the server answered, so a slow first send can't make the next one land
					// under 5s later on the server's clock (the rules would reject it)
					nextSendUtc = DateTime.UtcNow.AddSeconds(SendCooldownSeconds);
					sending = false;
				}
			});
			return null;
		}

		private static async Task<string> SendAsync(string text, string name, string color)
		{
			for(int attempt = 0; attempt < 2; attempt++)
			{
				await EnsureAuthAsync(attempt > 0);
				string key = "m" + ServerNowMs.ToString("D13") + Guid.NewGuid().ToString("N").Substring(0, 8);
				var serverTime = new Dictionary<string, string> { [".sv"] = "timestamp" };
				var message = new Dictionary<string, object>
				{
					["uid"] = uid,
					["name"] = name,
					["text"] = text,
					["ts"] = serverTime,
				};
				if(color.Length > 0) message["color"] = color;
				var body = new Dictionary<string, object>
				{
					["messages/" + key] = message,
					// The rules tie this to exactly one message id, so one request can't post a batch
					["last/" + uid] = new Dictionary<string, object> { ["ts"] = serverTime, ["id"] = key },
				};

				var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"{DatabaseUrl}/chat.json?auth={idToken}")
				{
					Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
				};
				using var res = await Http.SendAsync(req);
				NoteServerTime(res);
				if(res.IsSuccessStatusCode) return "";
				// The database answers 401 both for an expired token and for "the rules said no"
				if(res.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 && await IsTokenProblem(res)) continue;
				if(res.StatusCode == HttpStatusCode.Forbidden || res.StatusCode == HttpStatusCode.Unauthorized)
					return "Message not accepted (sending too fast?)";
				return "Couldn't send (" + (int)res.StatusCode + ")";
			}
			return "Couldn't send.";
		}

		private static async Task PollAsync()
		{
			await EnsureAuthAsync(false);
			long since;
			lock(Gate) since = lastSeenTs > 0 ? lastSeenTs : 0;
			long windowStart = ServerNowMs - KeepMs;
			if(since < windowStart) since = windowStart;

			// Only the newest MaxKept: we'd throw the rest away anyway, so opening the chat on a busy day stays a small download
			string json = await GetAsync($"{DatabaseUrl}/chat/messages.json?orderBy=%22ts%22&startAt={since}&limitToLast={MaxKept}&auth={idToken}");
			if(json == null) return;

			bool changed = false;
			bool notify = !catchingUp;
			using(var doc = JsonDocument.Parse(json))
			{
				if(doc.RootElement.ValueKind == JsonValueKind.Object)
				{
					lock(Gate)
					{
						foreach(var prop in doc.RootElement.EnumerateObject())
						{
							if(byKey.ContainsKey(prop.Name)) continue;
							Message m = ReadMessage(prop.Name, prop.Value);
							if(m == null) continue;
							byKey[m.Key] = m;
							changed = true;
							if(notify && m.Uid != uid) unseen.Add(m);
							if(m.Ts > lastSeenTs) lastSeenTs = m.Ts;
						}
					}
				}
			}

			lock(Gate)
			{
				// Forget anything past 12 hours, and keep the list a sane size
				long cutoff = ServerNowMs - KeepMs;
				var keep = new List<Message>(byKey.Count);
				foreach(var m in byKey.Values) if(m.Ts >= cutoff) keep.Add(m);
				keep.Sort((a, b) => a.Ts != b.Ts ? a.Ts.CompareTo(b.Ts) : string.CompareOrdinal(a.Key, b.Key));
				if(keep.Count > MaxKept) keep.RemoveRange(0, keep.Count - MaxKept);
				if(keep.Count != byKey.Count)
				{
					changed = true;
					byKey.Clear();
					foreach(var m in keep) byKey[m.Key] = m;
				}
				ordered = keep;
				if(changed) Version++;
			}

			catchingUp = false;
			pollStatus = "";
		}

		// Deletes messages older than 12 hours (the rules allow anyone signed in to do that, and nothing else).
		private static async Task CleanupAsync()
		{
			long cutoff = ServerNowMs - KeepMs - 5000;   // a little slack for clock differences
			string json = await GetAsync($"{DatabaseUrl}/chat/messages.json?orderBy=%22ts%22&endAt={cutoff}&limitToFirst=50&auth={idToken}");
			if(json == null) return;

			var deletes = new Dictionary<string, object>();
			using(var doc = JsonDocument.Parse(json))
			{
				if(doc.RootElement.ValueKind != JsonValueKind.Object) return;
				foreach(var prop in doc.RootElement.EnumerateObject()) deletes[prop.Name] = null;
			}
			if(deletes.Count == 0) return;

			var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"{DatabaseUrl}/chat/messages.json?auth={idToken}")
			{
				Content = new StringContent(JsonSerializer.Serialize(deletes), Encoding.UTF8, "application/json")
			};
			using var res = await Http.SendAsync(req);
		}

		private static async Task<string> GetAsync(string url)
		{
			using var res = await Http.GetAsync(url);
			NoteServerTime(res);
			if(res.StatusCode == HttpStatusCode.Unauthorized && await IsTokenProblem(res))
			{
				tokenExpiresUtc = DateTime.MinValue;   // refresh on the next try
				return null;
			}
			if(!res.IsSuccessStatusCode)
			{
				pollStatus = "Chat error (" + (int)res.StatusCode + ")";
				return null;
			}
			return await res.Content.ReadAsStringAsync();
		}

		// Expired/invalid token ("Auth token is expired", "Could not parse auth token") vs "Permission denied"
		private static async Task<bool> IsTokenProblem(HttpResponseMessage res)
		{
			try
			{
				string body = await res.Content.ReadAsStringAsync();
				return body.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			catch { return true; }
		}

		private static Message ReadMessage(string key, JsonElement el)
		{
			try
			{
				if(el.ValueKind != JsonValueKind.Object) return null;
				if(!el.TryGetProperty("ts", out var ts) || ts.ValueKind != JsonValueKind.Number) return null;
				return new Message
				{
					Key = key,
					Uid = el.TryGetProperty("uid", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : "",
					Name = Clean(el.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "", MaxNameLength),
					// Goes inside a <color=...> tag, so only an exact #RRGGBB is ever used
					Color = el.TryGetProperty("color", out var col) && col.ValueKind == JsonValueKind.String && IsHexColor(col.GetString()) ? col.GetString() : "",
					Text = Clean(el.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "", MaxTextLength),
					Ts = ts.GetInt64(),
				};
			}
			catch { return null; }
		}

		private static void NoteServerTime(HttpResponseMessage res)
		{
			var date = res.Headers.Date;
			if(date.HasValue) serverOffsetMs = date.Value.ToUnixTimeMilliseconds() - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		}

		// ---- Anonymous sign-in --------------------------------------------------------------------------------

		// The refresh token is kept so the same uid comes back next launch (the rate limit follows the uid).
		private static string TokenFile => Path.Combine(BepInEx.Paths.ConfigPath, "HydralumChat.token");

		private static async Task EnsureAuthAsync(bool force)
		{
			if(!force && idToken.Length > 0 && DateTime.UtcNow < tokenExpiresUtc) return;
			await authLock.WaitAsync();
			try
			{
				if(!force && idToken.Length > 0 && DateTime.UtcNow < tokenExpiresUtc) return;

				if(refreshToken.Length == 0)
				{
					try { if(File.Exists(TokenFile)) refreshToken = File.ReadAllText(TokenFile).Trim(); } catch { }
				}

				if(refreshToken.Length > 0 && await RefreshAsync()) return;
				await SignUpAsync();
			}
			finally { authLock.Release(); }
		}

		private static async Task<bool> RefreshAsync()
		{
			var form = new FormUrlEncodedContent(new Dictionary<string, string>
			{
				["grant_type"] = "refresh_token",
				["refresh_token"] = refreshToken,
			});
			using var res = await Http.PostAsync($"https://securetoken.googleapis.com/v1/token?key={ApiKey}", form);
			if(!res.IsSuccessStatusCode) return false;
			using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
			var root = doc.RootElement;
			SetTokens(root.GetProperty("id_token").GetString(), root.GetProperty("refresh_token").GetString(),
				root.GetProperty("user_id").GetString(), root.GetProperty("expires_in").GetString());
			return true;
		}

		private static async Task SignUpAsync()
		{
			var content = new StringContent("{\"returnSecureToken\":true}", Encoding.UTF8, "application/json");
			using var res = await Http.PostAsync($"https://identitytoolkit.googleapis.com/v1/accounts:signUp?key={ApiKey}", content);
			if(!res.IsSuccessStatusCode) throw new Exception("sign-in failed " + (int)res.StatusCode);
			using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
			var root = doc.RootElement;
			SetTokens(root.GetProperty("idToken").GetString(), root.GetProperty("refreshToken").GetString(),
				root.GetProperty("localId").GetString(), root.GetProperty("expiresIn").GetString());
		}

		private static void SetTokens(string id, string refresh, string user, string expiresIn)
		{
			idToken = id ?? "";
			refreshToken = refresh ?? "";
			uid = user ?? "";
			int seconds = int.TryParse(expiresIn, out int s) ? s : 3600;
			tokenExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, seconds - 120));
			try { File.WriteAllText(TokenFile, refreshToken); } catch { }
		}

		// ---- Helpers ------------------------------------------------------------------------------------------

		// One line, trimmed, capped, and with '<' swapped so nobody can inject rich-text tags into the menu
		public static string Clean(string s, int max)
		{
			if(string.IsNullOrEmpty(s)) return "";
			var sb = new StringBuilder(Math.Min(s.Length, max));
			foreach(char c in s)
			{
				if(sb.Length >= max) break;
				if(c == '<') sb.Append('‹');
				else if(c == '>') sb.Append('›');
				else if(char.IsControl(c)) sb.Append(' ');
				else sb.Append(c);
			}
			return sb.ToString().Trim();
		}

		public static bool IsHexColor(string s)
		{
			if(s == null || s.Length != 7 || s[0] != '#') return false;
			for(int i = 1; i < 7; i++) if(!Uri.IsHexDigit(s[i])) return false;
			return true;
		}

		private static string ShortError(Exception ex)
		{
			if(ex is TaskCanceledException) return "timed out";
			if(ex is HttpRequestException) return "offline?";
			string msg = ex.Message ?? "error";
			return msg.Length > 40 ? msg.Substring(0, 40) : msg;
		}
	}
}
