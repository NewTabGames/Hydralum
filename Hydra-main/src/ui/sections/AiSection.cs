using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	// AI tab: you type, it gives a short answer. Networking is in Utilities/AiChat.cs, the look is the
	// Chat tab's.
	internal class AiSection : Section
	{
		public AiSection() : base("AI") { }

		private const string AiColor = "#00FFAA";

		// Click-to-type box (IMGUI's TextField is stripped from the game, so keys are read by hand)
		private static string input = "";
		private static bool typing = false;
		private static int lastRenderFrame;
		private static Vector2 listScroll;

		// What's drawn. Only changes on Layout, because IMGUI needs the same controls in every event of a frame.
		private static List<AiChat.Message> messages = new List<AiChat.Message>();
		private static bool waiting;
		private static bool toBottom;

		public override void Render()
		{
			lastRenderFrame = Time.frameCount;
			ChatSection.BuildStyles();
			float s = MainUI.scale;

			if(Event.current.type == EventType.Layout)
			{
				if(AiChat.ApplyFinished()) toBottom = true;
				messages = new List<AiChat.Message>(AiChat.Messages);
				waiting = AiChat.Waiting && messages.Count > 0;   // not after Clear
				if(toBottom) listScroll.y = float.MaxValue;
				toBottom = false;
			}

			GUILayout.BeginVertical(GUILayout.Width(MainUI.FeaturePaneSize.x - 24));

			GUILayout.BeginHorizontal();
			AiChat.dumb = GUILayout.Toggle(AiChat.dumb, "Dumb AI");
			GUILayout.FlexibleSpace();
			if(GUILayout.Button("Clear", ChatSection.languageStyle, GUILayout.ExpandWidth(false))) AiChat.Clear();
			GUILayout.EndHorizontal();

			// Filling the tab down to the text box, like the Chat tab, with room for two more lines below it
			float listHeight = Mathf.Max(120f, MainUI.FeaturePaneSize.y - 140f * s);
			GUILayout.BeginVertical(ChatSection.panelStyle, GUILayout.Height(listHeight));
			RenderMessages(s);
			GUILayout.EndVertical();

			GUILayout.Space(6 * s);
			RenderInput(s);
			GUILayout.EndVertical();
		}

		private static void RenderMessages(float s)
		{
			listScroll = GUILayout.BeginScrollView(listScroll);
			if(messages.Count == 0)
			{
				GUILayout.FlexibleSpace();
				GUILayout.Label("Say something.", ChatSection.emptyStyle);
				GUILayout.FlexibleSpace();
			}

			string myColor = null;
			foreach(var m in messages)
			{
				if(m.Mine && myColor == null)
				{
					string hex = ChatSection.MyColorHex();
					myColor = ChatSection.Readable(hex.Length > 0 ? hex : "#FFFFFF");
				}
				RenderMessage(m.Mine ? "You" : "AI", m.Mine ? myColor : AiColor, m.Text, s);
			}
			if(waiting) RenderMessage("AI", AiColor, "<color=#6E6E6E>...</color>", s);
			// Takes the leftover space, which the color bars would stretch into otherwise (see ChatSection)
			if(messages.Count > 0) GUILayout.FlexibleSpace();
			GUILayout.EndScrollView();
		}

		private static void RenderMessage(string name, string color, string text, float s)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label("", ChatSection.BarStyle(color), GUILayout.Width(3 * s), GUILayout.ExpandHeight(true));
			GUILayout.Space(7 * s);
			GUILayout.BeginVertical();
			GUILayout.Label($"<b><color={color}>{name}</color></b>", ChatSection.nameStyle);
			GUILayout.Label(text, ChatSection.textStyle);
			GUILayout.EndVertical();
			GUILayout.EndHorizontal();
			GUILayout.Space(7 * s);
		}

		private static void RenderInput(float s)
		{
			// Fixed widths, and an underline that takes 2px of the box while typing (see ChatSection)
			float sendWidth = 70 * s;
			float gap = 4 * s;
			float boxWidth = MainUI.FeaturePaneSize.x - 24 - sendWidth - gap - ChatSection.ButtonMargin * 4;
			bool wasTyping = typing;
			GUIStyle style = wasTyping ? ChatSection.inputActiveStyle : ChatSection.inputStyle;

			GUILayout.BeginHorizontal();
			string caret = wasTyping && Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f ? "<color=#FFFFFF>|</color>" : "<color=#00000000>|</color>";
			string boxText;
			if(input.Length > 0) boxText = ChatSection.Tail(input, style, boxWidth) + (wasTyping ? caret : "");
			else if(wasTyping) boxText = caret + "<color=#6E6E6E> Type a message, Enter to send</color>";
			else boxText = "<color=#6E6E6E>Click here to type...</color>";

			GUILayout.BeginVertical(GUILayout.Width(boxWidth));
			bool pressed = Event.current.type == EventType.MouseDown;
			if(GUILayout.Button(boxText, style, GUILayout.Width(boxWidth), GUILayout.Height((wasTyping ? 24 : 26) * s))) typing = true;
			ClaimClick(pressed);
			if(wasTyping)
			{
				Color prevColor = GUI.color;
				GUI.color = UIHelpers.GetGradientColor();
				GUILayout.Label("", ChatSection.underlineStyle, GUILayout.Width(boxWidth), GUILayout.Height(2 * s));
				GUI.color = prevColor;
			}
			GUILayout.EndVertical();

			GUILayout.Space(gap);
			Color prevBackground = GUI.backgroundColor;
			GUI.backgroundColor = UIHelpers.GetGradientColor();
			int left = AiChat.SecondsLeft;
			pressed = Event.current.type == EventType.MouseDown;
			if(GUILayout.Button(left > 0 ? $"{left}s" : AiChat.Waiting ? "..." : "Send", GUILayout.Width(sendWidth), GUILayout.Height(26 * s))) TrySend();
			ClaimClick(pressed);   // clicking Send keeps you typing
			GUI.backgroundColor = prevBackground;
			GUILayout.EndHorizontal();
			if(wasTyping) CaptureInput();

			// Always there, so the tab doesn't change size when there's something to say
			string error = AiChat.Error.Length > 0 ? $"<color=#FF7070>{AiChat.Error}</color>  " : "";
			string typed = wasTyping || input.Length > 0 ? $"{input.Length}/{HydralumChat.MaxTextLength} characters  " : "";
			GUILayout.Label(error + typed + AiChat.LimitText() + " ", ChatSection.noteStyle);
			GUILayout.Label("Check AI responses, it is not perfect.", ChatSection.noteStyle);
			GUILayout.Label("Chats last for 12 hours.", ChatSection.noteStyle);
		}

		private static void TrySend()
		{
			if(!AiChat.Send(input)) return;
			input = "";
			toBottom = true;
		}

		private static void CaptureInput()
		{
			Event e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Escape) typing = false;
			else if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) TrySend();
			else if(e.keyCode == KeyCode.Backspace) { if(input.Length > 0) input = input.Substring(0, input.Length - 1); }
			else if((e.control || e.command) && e.keyCode == KeyCode.V) Append(GUIUtility.systemCopyBuffer);
			else if(e.character != '\0' && !char.IsControl(e.character) && !e.control && !e.command) Append(e.character.ToString());
			else return;
			e.Use();
		}

		private static void Append(string s)
		{
			if(string.IsNullOrEmpty(s)) return;
			foreach(char c in s)
			{
				if(input.Length >= HydralumChat.MaxTextLength) break;
				input += char.IsControl(c) ? ' ' : c;
			}
		}

		// Clicking anywhere else stops typing, same as the Chat tab: Update notes the press, the box and Send claim it in
		// OnGUI, and a press nobody claimed was somewhere else.
		private static bool clickPending;
		private static bool clickOnInput;

		public static void UpdateFocus()
		{
			if(clickPending && !clickOnInput) typing = false;
			clickPending = false;
			clickOnInput = false;
			if(typing && Input.GetMouseButtonDown(0)) clickPending = true;
		}

		private static void ClaimClick(bool wasMouseDown)
		{
			if(wasMouseDown && (Event.current.type == EventType.Used || GUIUtility.hotControl != 0)) clickOnInput = true;
		}

		// Only counts while the tab is on screen, so closing the menu mid-typing can't leave keys switched off
		public static bool IsTyping => typing && Time.frameCount - lastRenderFrame <= 2;

		public static void StopTyping() => typing = false;
	}
}
