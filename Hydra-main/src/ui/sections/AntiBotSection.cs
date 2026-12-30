using System.Collections.Generic;
using HydraMenu.modules;
using HydraMenu.modules.host;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	// Standalone "Anti-Bot" tab (sits next to Blacklist). All of the Anti-Bot controls live here now instead
	// of inside the Host tab. The actual logic is in modules/host/AntiBot.cs (ModuleManager.antiBot).
	internal class AntiBotSection : Section
	{
		private static GUIStyle noteStyle;
		private static System.IntPtr noteSkin;
		public AntiBotSection() : base("Anti-Bot") { }

		private Vector2 _recordedScroll;
		private Vector2 _customScroll;

		// IMGUI runs one Layout pass then reuses it for the input + Repaint passes of a frame. If the number of
		// controls changed between those passes - e.g. marking the first custom bot makes the "Clear Custom Bots"
		// button appear, or Clear empties the scroll view - IMGUI throws "Getting control N's position in a group
		// with only M controls". So we snapshot the list + custom count ONCE per frame (at Layout) and derive the
		// control STRUCTURE only from that snapshot. Button clicks still mutate the real lists immediately (so no
		// action is ever lost), but those changes only show up in the next frame's snapshot - keeping the control
		// set identical across the Layout and Repaint passes of any single frame.
		private List<RecordedPlayer> _frameRecorded = new List<RecordedPlayer>();
		private List<RecordedPlayer> _frameCustom = new List<RecordedPlayer>();

		private static string StripTags(string s)
			=> string.IsNullOrEmpty(s) ? "" : System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", string.Empty);

		private static readonly string[] ColorNames =
		{ "Red", "Blue", "Green", "Pink", "Orange", "Yellow", "Black", "White", "Purple", "Brown", "Cyan", "Lime", "Maroon", "Rose", "Banana", "Gray", "Tan", "Coral" };

		// Approximate Among Us body-color hexes for the swatch dot; index = ColorId.
		private static readonly string[] ColorHexes =
		{ "C51111", "132ED1", "117F2D", "ED54BA", "EF7D0E", "F5F557", "3F474E", "D6E0F0", "6B2FBB", "71491E", "38FEDC", "50EF39", "5E2615", "EFB7D2", "F8F7A5", "9BA1A5", "C4A28A", "EC7578" };

		private static string ColorName(int id) => (id >= 0 && id < ColorNames.Length) ? ColorNames[id] : "Unknown color";
		private static string ColorHex(int id) => (id >= 0 && id < ColorHexes.Length) ? ColorHexes[id] : "AAAAAA";

		// Relative "time ago" for a DateTime.UtcNow.Ticks stamp.
		private static string Ago(long ticks)
		{
			if(ticks <= 0) return "?";
			try
			{
				System.TimeSpan span = System.DateTime.UtcNow - new System.DateTime(ticks, System.DateTimeKind.Utc);
				if(span.TotalSeconds < 60) return $"{(int)span.TotalSeconds}s ago";
				if(span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
				if(span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
				return $"{(int)span.TotalDays}d ago";
			}
			catch { return "?"; }
		}

		public override void Render()
		{
			var antiBot = ModuleManager.antiBot;

			// Re-snapshot only on the Layout pass so Layout and Repaint of the same frame see an identical set.
			if(Event.current != null && Event.current.type == EventType.Layout)
			{
				_frameRecorded = antiBot.GetRecordedSnapshot();
				_frameCustom = antiBot.GetCustomBotsSnapshot();
			}

			if(noteStyle == null || noteSkin != GUI.skin.label.Pointer)
			{
				noteSkin = GUI.skin.label.Pointer;
				noteStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
				noteStyle.normal.textColor = new Color(0.72f, 0.72f, 0.72f, 1f);
			}
			GUIStyle note = noteStyle;

			GUILayout.Label("<b>Anti-Bot</b>");

			antiBot.Enabled = GUILayout.Toggle(antiBot.Enabled, "Anti-Bot");
			antiBot.BlockMeetings = GUILayout.Toggle(antiBot.BlockMeetings, "Block meetings at match start");
			antiBot.KickBotsInLobby = GUILayout.Toggle(antiBot.KickBotsInLobby, "Kick bots in lobby (host)");
			GUILayout.Label("Requires the Bot List. Bans players whose PUID / friend code matches.", note);

			antiBot.NonHostAlert = GUILayout.Toggle(antiBot.NonHostAlert, "Expose Bots In Lobby (non-host)");
			GUILayout.Label("When you're not the host, repeatedly names each detected bot in chat so the host can kick them. Requires the Bot List.", note);
			if(antiBot.NonHostAlert)
			{
				GUILayout.Label($"Chat alert every {(int)antiBot.NonHostAlertInterval}s", note);
				antiBot.NonHostAlertInterval = Mathf.Round(GUILayout.HorizontalSlider(antiBot.NonHostAlertInterval, 5f, 10f));
			}

			GUILayout.Space(5);
			GUILayout.Label($"{antiBot.GetStatusLine()}{(antiBot.BannedThisSession > 0 ? $"  |  {antiBot.BannedThisSession} banned this session" : "")}", note);
			if(GUILayout.Button(antiBot.LoadedCount > 0 ? "Update Bot List" : "Download Bot List"))
			{
				antiBot.DownloadBotList();
			}

			GUILayout.Space(8);

			GUILayout.BeginHorizontal();
			GUILayout.Label($"<b>Recorded Players ({_frameRecorded.Count})</b>");
			GUILayout.FlexibleSpace();
			if(GUILayout.Button("Clear", GUILayout.ExpandWidth(false))) antiBot.ClearRecorded();
			GUILayout.EndHorizontal();

			if(_frameRecorded.Count == 0)
			{
				GUILayout.Label("<color=#888888>No players recorded yet.</color>");
			}
			else
			{
				_recordedScroll = GUILayout.BeginScrollView(_recordedScroll, GUILayout.Height(240));
				foreach(var r in _frameRecorded)
				{
					if(r == null) continue;
					bool isBot = antiBot.IsCustomBot(r.puid, r.friendCode);

					// Name line: colored swatch + [Bot] tag + name, with the Add/Un-bot button on the right.
					GUILayout.BeginHorizontal();
					GUILayout.Label($"<color=#{ColorHex(r.colorId)}>●</color> " + (isBot ? "<color=#FF3B3B>[Bot]</color> " : "") + "<b>" + StripTags(r.name) + "</b>");
					GUILayout.FlexibleSpace();
					if(isBot)
					{
						if(GUILayout.Button("Un-bot", GUILayout.ExpandWidth(false))) antiBot.RemoveCustomBot(r.puid, r.friendCode);
					}
					else
					{
						if(GUILayout.Button("Add Bot", GUILayout.ExpandWidth(false))) antiBot.AddCustomBot(r);
					}
					GUILayout.EndHorizontal();

					// Detail lines: level / platform / color / last seen, then friend code + PUID.
					string lvl = r.level > 0 ? $"Lvl {r.level}" : "Lvl ?";
					string plat = string.IsNullOrEmpty(r.platform) ? "Unknown platform" : r.platform;
					GUILayout.Label($"{lvl}  ·  {plat}  ·  {ColorName(r.colorId)}  ·  seen {Ago(r.seenTicks)}", note);
					GUILayout.Label($"FC {(string.IsNullOrEmpty(r.friendCode) ? "none" : r.friendCode)}   ·   PUID {(string.IsNullOrEmpty(r.puid) ? "none" : r.puid)}", note);
					GUILayout.Space(5);
				}
				GUILayout.EndScrollView();
			}

			GUILayout.Space(8);
			GUILayout.BeginHorizontal();
			GUILayout.Label($"<b>Custom Bots ({_frameCustom.Count})</b>");
			GUILayout.FlexibleSpace();
			if(_frameCustom.Count > 0 && GUILayout.Button("Clear All", GUILayout.Width(70 * MainUI.fontRoom * MainUI.scale))) antiBot.ClearCustomBots();
			GUILayout.EndHorizontal();

			if(_frameCustom.Count == 0)
			{
				GUILayout.Label("<color=#888888>No custom bots yet. Mark a recorded player with Add Bot.</color>");
			}
			else
			{
				_customScroll = GUILayout.BeginScrollView(_customScroll, GUILayout.Height(140));
				foreach(var b in _frameCustom)
				{
					if(b == null) continue;
					GUILayout.BeginHorizontal();
					GUILayout.Label("<color=#FF3B3B>●</color> <b>" + (string.IsNullOrEmpty(b.name) ? "(unnamed)" : StripTags(b.name)) + "</b>");
					GUILayout.FlexibleSpace();
					if(GUILayout.Button("Remove", GUILayout.ExpandWidth(false))) antiBot.RemoveCustomBot(b.puid, b.friendCode);
					GUILayout.EndHorizontal();
					GUILayout.Label($"FC {(string.IsNullOrEmpty(b.friendCode) ? "none" : b.friendCode)}   ·   PUID {(string.IsNullOrEmpty(b.puid) ? "none" : b.puid)}", note);
					GUILayout.Space(4);
				}
				GUILayout.EndScrollView();
			}
		}
	}
}
