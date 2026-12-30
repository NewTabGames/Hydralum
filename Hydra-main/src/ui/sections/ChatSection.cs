using System;
using UnityEngine;
using Message = HydraMenu.HydralumChat.Message;

namespace HydraMenu.ui.sections
{
	// Hydralum Chat: a global chat for everyone using the menu. Networking is in Utilities/HydralumChat.cs.
	internal class ChatSection : Section
	{
		public ChatSection() : base("Chat") { }

		// Click-to-type box (IMGUI's TextField is stripped from the game, so keys are read by hand)
		private static string input = "";
		private static bool typing = false;
		private static int lastRenderFrame;
		private static Vector2 listScroll;
		private static int seenVersion = -1;
		private static string localError = "";

		// The language list takes the message list's place while it's open. Buttons only ask for the change; it's made
		// at the next Layout, because IMGUI needs the same controls in every event of a frame.
		private static bool pickingLanguage = false;
		private static bool pickingLanguageNext = false;
		private static string languageNext = null;
		// Set when you translate the newest message: its translation appears below the visible part of the list
		private static string scrollForKey = null;

		// Messages from the same person within this long share one name header
		private const long GroupMs = 5 * 60 * 1000;

		public override void Render()
		{
			lastRenderFrame = Time.frameCount;
			HydralumChat.Tick();

			GUILayout.BeginVertical(GUILayout.Width(MainUI.FeaturePaneSize.x - 24));
			RenderContent();
			GUILayout.EndVertical();
		}

		private static System.Collections.Generic.List<Message> messages = new System.Collections.Generic.List<Message>();

		private static void RenderContent()
		{
			if(!HydralumChat.Configured)
			{
				GUILayout.Label("Chat isn't set up yet.");
				return;
			}

			BuildStyles();
			float s = MainUI.scale;

			if(Event.current.type == EventType.Layout)
			{
				pickingLanguage = pickingLanguageNext;
				if(languageNext != null) ChatTranslator.Language = languageNext;
				languageNext = null;
				ChatTranslator.ApplyFinished();
				// Only here: a message arriving between Layout and Repaint would change the number of rows mid-frame
				messages = HydralumChat.Snapshot();
				if(scrollForKey != null && ChatTranslator.Get(scrollForKey)?.Loading != true)
				{
					scrollForKey = null;
					listScroll.y = float.MaxValue;
				}
			}

			GUILayout.BeginHorizontal();
			HydralumChat.notificationsEnabled = GUILayout.Toggle(HydralumChat.notificationsEnabled, "Enable Notifications");
			GUILayout.FlexibleSpace();
			if(GUILayout.Button(pickingLanguage ? "Back to chat" : $"Translate to: {ChatTranslator.LanguageName}", languageStyle, GUILayout.ExpandWidth(false)))
			{
				pickingLanguageNext = !pickingLanguage;
			}
			GUILayout.EndHorizontal();

			if(seenVersion != HydralumChat.Version)
			{
				seenVersion = HydralumChat.Version;
				listScroll.y = float.MaxValue;   // new messages: jump to the bottom
			}

			// Message list on a darker panel, filling the tab down to the text box
			float listHeight = Mathf.Max(120f, MainUI.FeaturePaneSize.y - 104f * s);
			GUILayout.BeginVertical(panelStyle, GUILayout.Height(listHeight));
			if(pickingLanguage) RenderLanguages();
			else RenderMessages();
			GUILayout.EndVertical();

			GUILayout.Space(6 * s);
			RenderInput();
		}

		private static void RenderLanguages()
		{
			const int columns = 3;
			float s = MainUI.scale;
			float width = (MainUI.FeaturePaneSize.x - 24 - ButtonMargin * 2 - 16 * s) / columns - ButtonMargin * 2;

			GUILayout.Label("Translate messages to:", nameStyle);
			GUILayout.Space(4 * s);
			for(int i = 0; i < ChatTranslator.Languages.Length; i += columns)
			{
				GUILayout.BeginHorizontal();
				for(int j = i; j < i + columns && j < ChatTranslator.Languages.Length; j++)
				{
					var (code, name) = ChatTranslator.Languages[j];
					Color prevBackground = GUI.backgroundColor;
					if(code == ChatTranslator.Language) GUI.backgroundColor = UIHelpers.GetGradientColor();
					if(GUILayout.Button(name, GUILayout.Width(width), GUILayout.Height(24 * s)))
					{
						languageNext = code;
						pickingLanguageNext = false;
					}
					GUI.backgroundColor = prevBackground;
				}
				GUILayout.FlexibleSpace();
				GUILayout.EndHorizontal();
			}
			GUILayout.FlexibleSpace();
		}

		private static void RenderMessages()
		{
			float s = MainUI.scale;
			// What's left for a message's text after the panel's padding, the color bar, the scrollbar and the Translate link
			float linkWidth = 62 * s;
			float rowWidth = MainUI.FeaturePaneSize.x - 24 - ButtonMargin * 2 - 16 * s - 10 * s - 20;

			listScroll = GUILayout.BeginScrollView(listScroll);
			if(messages.Count == 0)
			{
				GUILayout.FlexibleSpace();
				GUILayout.Label("No messages in the last 12 hours.\nSay hi!", emptyStyle);
				GUILayout.FlexibleSpace();
			}

			bool groupOpen = false;
			Message prev = null;
			foreach(var m in messages)
			{
				bool newGroup = prev == null || prev.Uid != m.Uid || prev.Name != m.Name || prev.Color != m.Color || m.Ts - prev.Ts > GroupMs;
				if(newGroup)
				{
					if(groupOpen)
					{
						GUILayout.EndVertical();
						GUILayout.EndHorizontal();
						GUILayout.Space(7 * s);
					}

					string color = Readable(m.Color.Length > 0 ? m.Color : "#00FFAA");
					GUILayout.BeginHorizontal();
					GUILayout.Label("", BarStyle(color), GUILayout.Width(3 * s), GUILayout.ExpandHeight(true));
					GUILayout.Space(7 * s);
					GUILayout.BeginVertical();
					GUILayout.BeginHorizontal();
					GUILayout.Label($"<b><color={color}>{m.Name}</color></b>", nameStyle, GUILayout.ExpandWidth(false));
					GUILayout.Label(DateTimeOffset.FromUnixTimeMilliseconds(m.Ts).ToLocalTime().ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture), timeStyle, GUILayout.ExpandWidth(false));
					GUILayout.FlexibleSpace();
					GUILayout.EndHorizontal();
					groupOpen = true;
				}
				RenderMessage(m, rowWidth, linkWidth, m == messages[messages.Count - 1]);
				prev = m;
			}
			if(groupOpen)
			{
				GUILayout.EndVertical();
				GUILayout.EndHorizontal();
				// The colour bars expand to their group's height, which makes each group "stretchy": with only a few
				// messages, the leftover space in the box was handed to them and one group filled the whole box.
				// A flexible space here outweighs them (Unity weights it 10000:1) and takes that leftover instead.
				GUILayout.FlexibleSpace();
			}
			GUILayout.EndScrollView();
		}

		private static void RenderMessage(Message m, float rowWidth, float linkWidth, bool newest)
		{
			// Nothing to translate in your own messages, or in ones with no words
			if(m.Uid == HydralumChat.MyUid || !HasLetters(m.Text))
			{
				GUILayout.Label(m.Text, textStyle);
				return;
			}

			var translation = ChatTranslator.Get(m.Key);
			bool shown = translation != null && translation.Shown;
			string link = translation == null ? "Translate" : translation.Loading ? "..." : translation.Failed ? "Try again" : shown ? "Hide" : "Translate";

			GUILayout.BeginHorizontal();
			GUILayout.Label(m.Text, textStyle, GUILayout.Width(rowWidth - linkWidth));
			if(GUILayout.Button(link, linkStyle, GUILayout.Width(linkWidth)))
			{
				ChatTranslator.Toggle(m);
				if(newest) scrollForKey = m.Key;
			}
			GUILayout.EndHorizontal();
			if(shown) GUILayout.Label(translation.Text, translation.Failed ? translateErrorStyle : translationStyle, GUILayout.Width(rowWidth));
		}

		private static bool HasLetters(string text)
		{
			foreach(char c in text) if(char.IsLetter(c)) return true;
			return false;
		}

		private static void RenderInput()
		{
			float s = MainUI.scale;

			// Text box + Send. Both get fixed widths: a box sized to its text would push the row wider than the tab.
			float sendWidth = 70 * s;
			float gap = 4 * s;
			float boxWidth = MainUI.FeaturePaneSize.x - 24 - sendWidth - gap - ButtonMargin * 4;
			GUILayout.BeginHorizontal();
			string caret = typing && Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f ? "<color=#FFFFFF>|</color>" : "<color=#00000000>|</color>";
			string boxText;
			if(input.Length > 0) boxText = Tail(input, wasTypingStyle(), boxWidth) + (typing ? caret : "");
			else if(typing) boxText = caret + "<color=#6E6E6E> Type a message, Enter to send</color>";
			else boxText = "<color=#6E6E6E>Click here to chat...</color>";

			// While typing, the box is 2px shorter and a theme-colored underline fills that space, so the row keeps its
			// height. (Drawn as a layout element: GUILayoutUtility.GetLastRect is stripped from the game.)
			bool wasTyping = typing;
			GUILayout.BeginVertical(GUILayout.Width(boxWidth));
			bool pressed = BeginClickCheck();
			if(GUILayout.Button(boxText, wasTyping ? inputActiveStyle : inputStyle, GUILayout.Width(boxWidth), GUILayout.Height((wasTyping ? 24 : 26) * s)))
			{
				typing = true;
			}
			EndClickCheck(pressed);
			if(wasTyping)
			{
				Color prevColor = GUI.color;
				GUI.color = UIHelpers.GetGradientColor();
				GUILayout.Label("", underlineStyle, GUILayout.Width(boxWidth), GUILayout.Height(2 * s));
				GUI.color = prevColor;
			}
			GUILayout.EndVertical();

			GUILayout.Space(gap);
			Color prevBackground = GUI.backgroundColor;
			GUI.backgroundColor = UIHelpers.GetGradientColor();
			bool sendPressed = BeginClickCheck();
			if(GUILayout.Button(HydralumChat.Sending ? "..." : "Send", GUILayout.Width(sendWidth), GUILayout.Height(26 * s))) TrySend();
			EndClickCheck(sendPressed);   // clicking Send keeps you typing
			GUI.backgroundColor = prevBackground;
			GUILayout.EndHorizontal();
			if(typing) CaptureInput();

			string status = localError.Length > 0 ? localError : HydralumChat.Status;
			if(status.Length > 0) GUILayout.Label($"<color=#FF7070>{status}</color>", noteStyle);
			else GUILayout.Label("Messages disappear after 12 hours. Uses your Among Us username.", noteStyle);
		}

		// The box only fits so much: show the end of what's being typed
		private static GUIStyle wasTypingStyle() => typing ? inputActiveStyle : inputStyle;

		// The end of the message, as much as fits the box: what you're typing always stays in view. Measured with
		// the box's own font, so it fits at any menu size (a fixed character count ran past the box's right edge).
		private static string tailCacheInput, tailCacheResult;
		private static float tailCacheWidth;

		internal static string Tail(string s, GUIStyle style, float boxWidth)
		{
			// Not Clean(): that trims, and a space you just typed should show
			string clean = s.Replace('<', '\u2039').Replace('>', '\u203A');
			if(clean == tailCacheInput && Mathf.Approximately(boxWidth, tailCacheWidth)) return tailCacheResult;

			// Room for the text: the box, less a little slack (CalcSize already counts the style's side padding)
			float room = boxWidth - 6f;
			string result = clean;
			if(style != null && Width(style, clean + "|") > room)
			{
				// Smallest number of leading characters to drop so "..." + the rest fits
				int lo = 1, hi = clean.Length;
				while(lo < hi)
				{
					int mid = (lo + hi) / 2;
					if(Width(style, "..." + clean.Substring(mid) + "|") <= room) hi = mid;
					else lo = mid + 1;
				}
				result = "..." + clean.Substring(lo);
			}

			tailCacheInput = clean;
			tailCacheWidth = boxWidth;
			tailCacheResult = result;
			return result;
		}

		private static float Width(GUIStyle style, string text)
		{
			try { return style.CalcSize(new GUIContent(text)).x; }
			catch { return text.Length * style.fontSize * 0.55f; }   // rough fallback if measuring isn't available
		}

		// ---- Look ---------------------------------------------------------------------------------------------

		// The AI tab uses the same look
		internal static GUIStyle panelStyle, nameStyle, textStyle, emptyStyle, noteStyle, inputStyle, inputActiveStyle, underlineStyle, languageStyle;
		private static GUIStyle timeStyle, linkStyle, translationStyle, translateErrorStyle;
		private static float stylesScale = -1f;
		// Unity's default button margin. It has to be a constant: RectOffset's getters (.left etc.) are stripped from
		// the game, so reading GUI.skin.button.margin throws "Method unstripping failed" every frame. Setting is fine.
		internal const int ButtonMargin = 4;
		private static readonly System.Collections.Generic.Dictionary<string, Texture2D> textures = new System.Collections.Generic.Dictionary<string, Texture2D>();
		private static readonly System.Collections.Generic.Dictionary<string, GUIStyle> barStyles = new System.Collections.Generic.Dictionary<string, GUIStyle>();
		private static readonly System.Collections.Generic.Dictionary<string, string> readable = new System.Collections.Generic.Dictionary<string, string>();

		internal static void BuildStyles()
		{
			// Rebuilt on a scale change, or if a scene change threw our textures away
			if(panelStyle != null && stylesScale == MainUI.scale && panelStyle.normal.background != null) return;
			stylesScale = MainUI.scale;
			float s = MainUI.scale;
			barStyles.Clear();

			panelStyle = new GUIStyle();
			panelStyle.normal.background = Tex("#0B0B0BC8");
			panelStyle.padding.left = panelStyle.padding.right = (int)(8 * s);
			panelStyle.padding.top = panelStyle.padding.bottom = (int)(6 * s);
			// Same side margins as the text box/buttons, so every left and right edge lines up
			panelStyle.margin.left = panelStyle.margin.right = ButtonMargin;

			nameStyle = Text(13, "#FFFFFF");
			nameStyle.padding.bottom = 0;
			timeStyle = Text(10, "#6E6E6E");
			timeStyle.padding.left = (int)(6 * s);
			timeStyle.padding.top = (int)(3 * s);
			textStyle = Text(13, "#DCDCDC");
			textStyle.wordWrap = true;
			textStyle.padding.top = 0;
			emptyStyle = Text(13, "#6E6E6E");
			emptyStyle.alignment = TextAnchor.MiddleCenter;
			emptyStyle.wordWrap = true;
			noteStyle = Text(11, "#7A7A7A");
			noteStyle.wordWrap = true;
			noteStyle.padding.top = (int)(4 * s);
			noteStyle.padding.left = ButtonMargin;

			linkStyle = LinkStyle(2);
			linkStyle.alignment = TextAnchor.UpperRight;
			// Sits beside a checkbox, so it needs the same margins: a row takes its smallest one, and with none the
			// message panel slid up over the checkbox
			languageStyle = LinkStyle(4);
			languageStyle.padding.bottom = (int)(3 * s);
			languageStyle.margin.top = languageStyle.margin.bottom = languageStyle.margin.right = ButtonMargin;
			translationStyle = Text(12, "#8FC7FF");
			translationStyle.fontStyle = FontStyle.Italic;
			translationStyle.wordWrap = true;
			translationStyle.padding.bottom = (int)(3 * s);
			translateErrorStyle = Text(11, "#FF7070");
			translateErrorStyle.wordWrap = true;

			inputStyle = InputStyle("#1A1A1A", "#222222");
			inputActiveStyle = InputStyle("#242424", "#242424");
			inputActiveStyle.margin.bottom = 0;   // the underline sits directly under it

			underlineStyle = new GUIStyle();
			underlineStyle.normal.background = Tex("#FFFFFF");
			underlineStyle.margin.left = underlineStyle.margin.right = underlineStyle.margin.bottom = ButtonMargin;
			underlineStyle.margin.top = 0;
		}

		private static GUIStyle Text(int size, string hex)
		{
			var st = new GUIStyle();
			st.richText = true;
			st.fontSize = (int)(size * MainUI.scale);
			st.normal.textColor = Parse(hex);
			st.padding.top = st.padding.bottom = (int)(1 * MainUI.scale);
			st.margin.top = st.margin.bottom = 0;
			return st;
		}

		private static GUIStyle LinkStyle(int paddingTop)
		{
			var st = Text(11, "#8A8A8A");
			st.hover.background = st.active.background = Tex("#FFFFFF14");   // hover colors only apply when there's a hover background
			st.hover.textColor = st.active.textColor = Color.white;
			st.padding.top = (int)(paddingTop * MainUI.scale);
			st.padding.left = st.padding.right = (int)(4 * MainUI.scale);
			return st;
		}

		private static GUIStyle InputStyle(string bg, string hoverBg)
		{
			var st = new GUIStyle();
			st.richText = true;
			st.clipping = TextClipping.Clip;
			st.alignment = TextAnchor.MiddleLeft;
			st.fontSize = (int)(13 * MainUI.scale);
			st.padding.left = st.padding.right = (int)(9 * MainUI.scale);
			st.normal.background = Tex(bg);
			st.hover.background = Tex(hoverBg);
			st.active.background = Tex(hoverBg);
			st.normal.textColor = st.hover.textColor = st.active.textColor = Parse("#EEEEEE");
			// Same margins as the game's buttons, so the box lines up with Send
			st.margin.left = st.margin.right = st.margin.top = st.margin.bottom = ButtonMargin;
			return st;
		}

		internal static GUIStyle BarStyle(string hex)
		{
			if(barStyles.TryGetValue(hex, out var st) && st.normal.background != null) return st;
			st = new GUIStyle();
			st.normal.background = Tex(hex);
			st.margin.top = st.margin.bottom = st.margin.left = st.margin.right = 0;
			barStyles[hex] = st;
			return st;
		}

		private static Texture2D Tex(string hex)
		{
			if(textures.TryGetValue(hex, out var t) && t != null) return t;
			t = new Texture2D(1, 1);
			t.SetPixel(0, 0, Parse(hex));
			t.Apply();
			t.hideFlags = HideFlags.HideAndDontSave;
			textures[hex] = t;
			return t;
		}

		private static Color Parse(string hex)
		{
			return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
		}

		// Among Us has some very dark colors (Black, Blue, Brown...). Lift those toward white so names stay readable
		// on the dark menu; bright colors are left exactly as they are.
		internal static string Readable(string hex)
		{
			if(readable.TryGetValue(hex, out string r)) return r;
			Color c = Parse(hex);
			float luminance = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
			if(luminance < 0.45f) c = Color.Lerp(c, Color.white, (0.45f - luminance) / 0.45f * 0.6f);
			r = "#" + ColorUtility.ToHtmlStringRGB(c);
			readable[hex] = r;
			return r;
		}

		private static void TrySend()
		{
			string error = HydralumChat.Send(input, PresenceTracker.LocalPlayerName, MyColorHex());
			localError = error ?? "";
			if(error == null) input = "";
		}

		// Your current Among Us color: the one you have in the lobby/game, else the one picked in the menus
		internal static string MyColorHex()
		{
			try
			{
				int id = -1;
				var local = PlayerControl.LocalPlayer;
				if(local != null && local.Data != null && local.Data.DefaultOutfit != null) id = local.Data.DefaultOutfit.ColorId;
				if(id < 0) id = AmongUs.Data.DataManager.Player.Customization.Color;
				var colors = Palette.PlayerColors;
				if(colors == null || id < 0 || id >= colors.Length) return "";
				Color32 c = colors[id];
				return $"#{c.r:X2}{c.g:X2}{c.b:X2}";
			}
			catch { return ""; }
		}

		private static void CaptureInput()
		{
			Event e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Escape)
			{
				typing = false;
				e.Use();
				return;
			}

			if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
			{
				TrySend();
				e.Use();
				return;
			}

			if(e.keyCode == KeyCode.Backspace)
			{
				if(input.Length > 0) input = input.Substring(0, input.Length - 1);
				e.Use();
				return;
			}

			if((e.control || e.command) && e.keyCode == KeyCode.V)
			{
				Append(GUIUtility.systemCopyBuffer);
				e.Use();
				return;
			}

			char c = e.character;
			if(c != '\0' && !char.IsControl(c) && !e.control && !e.command)
			{
				Append(c.ToString());
				e.Use();
			}
		}

		private static void Append(string s)
		{
			if(string.IsNullOrEmpty(s)) return;
			foreach(char c in s)
			{
				if(input.Length >= HydralumChat.MaxTextLength) break;
				input += char.IsControl(c) ? ' ' : c;
			}
			localError = "";
		}

		// ---- Click-off to stop typing ----------------------------------------------------------------------------
		// A mouse press is noted in Update (it sees clicks anywhere, even outside the menu window). The text box and
		// Send mark it as theirs when IMGUI hands the press to them in OnGUI, later that same frame. Next Update, a
		// press nobody claimed means you clicked somewhere else, so typing stops.
		// (Button rects can't be read here: GUILayoutUtility.GetLastRect is stripped from the game.)
		private static bool clickPending;
		private static bool clickOnInput;

		public static void UpdateFocus()
		{
			if(clickPending && !clickOnInput) typing = false;
			clickPending = false;
			clickOnInput = false;
			if(typing && Input.GetMouseButtonDown(0)) clickPending = true;
		}

		private static bool BeginClickCheck()
		{
			return Event.current.type == EventType.MouseDown;
		}

		private static void EndClickCheck(bool wasMouseDown)
		{
			// A button that takes the press uses the event and grabs the mouse
			if(wasMouseDown && (Event.current.type == EventType.Used || GUIUtility.hotControl != 0)) clickOnInput = true;
		}

		// Only counts while the tab is actually on screen, so closing the menu mid-typing can't leave keys switched off
		public static bool IsOpen
		{
			get { return Time.frameCount - lastRenderFrame <= 2; }
		}

		public static bool IsTyping
		{
			get { return typing && IsOpen; }
		}

		public static void StopTyping()
		{
			typing = false;
		}
	}
}
