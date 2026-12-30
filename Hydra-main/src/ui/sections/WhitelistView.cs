using HydraMenu.anticheat;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	// The Whitelist list in the Blacklist tab: players the anticheat leaves alone. The logic is in anticheat/Whitelist.cs.
	internal static class WhitelistView
	{
		private static string StripTags(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(s, "<.*?>", string.Empty);

		// Click-to-type box (IMGUI's TextField is stripped from the game, so keys are read by hand)
		private const int MaxInputLength = 40;
		private static string input = "";
		private static bool typing = false;
		private static int lastRenderFrame;
		private static GUIStyle inputStyle;
		private static System.IntPtr inputSkin;

		public static void Render()
		{
			if (!IsShown) typing = false;   // the list was closed while typing
			lastRenderFrame = Time.frameCount;

			if (inputStyle == null || inputSkin != GUI.skin.button.Pointer)
			{
				inputSkin = GUI.skin.button.Pointer;
				inputStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, richText = true };
			}

			float s = MainUI.scale;
			string caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f ? "|" : "";
			string boxText = input.Length > 0 ? StripTags(input) + (typing ? caret : "")
				: typing ? caret : "<color=#888888>Friend code (name#1234)</color>";

			GUILayout.BeginHorizontal();
			bool pressed = BeginClickCheck();
			if (GUILayout.Button(boxText, inputStyle, GUILayout.Width(MainUI.FeaturePaneSize.x - 50 - 120 * s), GUILayout.Height(24 * s))) typing = true;
			if (GUILayout.Button("Paste", GUILayout.Width(60 * s), GUILayout.Height(24 * s)))
			{
				input = "";
				Append(GUIUtility.systemCopyBuffer);
			}
			if (GUILayout.Button("Add", GUILayout.Width(50 * s), GUILayout.Height(24 * s))) AddTyped();
			EndClickCheck(pressed);
			GUILayout.EndHorizontal();
			if (typing) CaptureInput();

			GUILayout.Space(3);

			RenderLobbyPlayers();

			GUILayout.Space(5);
			GUILayout.Label($"<b>Whitelisted ({Whitelist.Entries.Count})</b>");
			if (Whitelist.Entries.Count == 0)
			{
				GUILayout.Label("<color=#888888>Nobody is whitelisted.</color>");
			}

			// Snapshot so a Remove click doesn't change the list while it's being drawn
			foreach (var e in Whitelist.Entries.ToList())
			{
				bool hasName = !string.IsNullOrEmpty(e.Name);
				string code = StripTags(e.FriendCode);
				GUILayout.BeginHorizontal();
				GUILayout.BeginVertical();
				GUILayout.Label(hasName ? StripTags(e.Name) : code);
				if (hasName && code.Length > 0) GUILayout.Label($"<size=10><color=#888888>{code}</color></size>");
				GUILayout.EndVertical();
				GUILayout.FlexibleSpace();
				if (GUILayout.Button("Remove", GUILayout.ExpandWidth(false))) Whitelist.Remove(e);
				GUILayout.EndHorizontal();
			}

			GUILayout.Space(5);
			if (GUILayout.Button("Open Whitelist Folder"))
			{
				// The same folder as the blacklist
				try { Process.Start("explorer.exe", Blacklist.FOLDER_PATH); } catch { }
			}
		}

		// Everyone in the lobby, to whitelist with one click
		private static void RenderLobbyPlayers()
		{
			GUILayout.Label("<b>In This Lobby</b>");

			int shown = 0;
			var players = PlayerControl.AllPlayerControls;
			for (int i = 0; players != null && i < players.Count; i++)
			{
				var p = players[i];
				if (p == null || p.Data == null || p.Data.Disconnected || p == PlayerControl.LocalPlayer) continue;
				shown++;

				bool whitelisted = Whitelist.IsWhitelisted(p);
				GUILayout.BeginHorizontal();
				GUILayout.Label((whitelisted ? "[Whitelisted] " : "") + StripTags(p.Data.PlayerName));
				GUILayout.FlexibleSpace();
				if (GUILayout.Button(whitelisted ? "Remove" : "Whitelist", GUILayout.ExpandWidth(false)))
				{
					if (whitelisted) Whitelist.RemovePlayer(p);
					else if (Whitelist.AddPlayer(p) == Whitelist.AddResult.Invalid)
						Hydra.notifications.Send("Whitelist", "Can't whitelist this player - no PUID or friend code available.", 5);
				}
				GUILayout.EndHorizontal();
			}

			if (shown == 0) GUILayout.Label("<color=#888888>No online players.</color>");
		}

		private static void AddTyped()
		{
			switch (Whitelist.AddFriendCode(input))
			{
				case Whitelist.AddResult.Added:
					Hydra.notifications.Send("Whitelist", $"Added {input.Trim()}.", 5);
					input = "";
					typing = false;
					break;
				case Whitelist.AddResult.AlreadyAdded:
					Hydra.notifications.Send("Whitelist", "That friend code is already whitelisted.", 5);
					break;
				default:
					Hydra.notifications.Send("Whitelist", "That isn't a full friend code. It should look like name#1234.", 5);
					break;
			}
		}

		private static void Append(string text)
		{
			if (string.IsNullOrEmpty(text)) return;
			foreach (char c in text)
			{
				if (input.Length >= MaxInputLength) break;
				if (c == '#' || char.IsLetterOrDigit(c)) input += c;
			}
		}

		private static void CaptureInput()
		{
			Event e = Event.current;
			if (e == null || e.type != EventType.KeyDown) return;

			if (e.keyCode == KeyCode.Escape) typing = false;
			else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) AddTyped();
			else if (e.keyCode == KeyCode.Backspace) { if (input.Length > 0) input = input.Substring(0, input.Length - 1); }
			else if ((e.control || e.command) && e.keyCode == KeyCode.V) Append(GUIUtility.systemCopyBuffer);
			else if (e.character != '\0' && !char.IsControl(e.character) && !e.control && !e.command) Append(e.character.ToString());
			else return;
			e.Use();
		}

		// Clicking anywhere else stops typing, same as the Chat tab: Update notes the press, the row claims it in OnGUI,
		// and a press nobody claimed was somewhere else.
		private static bool clickPending;
		private static bool clickOnInput;

		public static void UpdateFocus()
		{
			if (clickPending && !clickOnInput) typing = false;
			clickPending = false;
			clickOnInput = false;
			if (typing && Input.GetMouseButtonDown(0)) clickPending = true;
		}

		private static bool BeginClickCheck() => Event.current.type == EventType.MouseDown;

		private static void EndClickCheck(bool wasMouseDown)
		{
			if (wasMouseDown && Event.current.type == EventType.Used) clickOnInput = true;
		}

		// Only counts while the list is on screen, so closing the menu mid-typing can't leave keys switched off
		private static bool IsShown => Time.frameCount - lastRenderFrame <= 2;

		public static bool IsTyping => typing && IsShown;

		public static void StopTyping() => typing = false;
	}
}
