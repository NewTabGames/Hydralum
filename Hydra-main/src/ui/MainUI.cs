using HydraMenu.modules;
using HydraMenu.ui.sections;
using System;
using UnityEngine;

namespace HydraMenu.ui
{
	public class MainUI : MonoBehaviour
	{
		// Current window
		public KeyCode menuKey = KeyCode.Insert;
		public bool visible = false;
		public static float scale = 1.0f;

		
		

		public static Vector2 windowPosition = new Vector2(250, 100);
		private static string lastDrawError = "";
		public static Vector2 WindowSize
		{
			get { return new Vector2(500 * fontRoom, 470) * scale; }
		}

		// How much wider the window is than usual, so the widest rows still fit in the font you picked. The pages can't be
		// wider than the window, or they get a bar to scroll sideways.
		public static float fontRoom = 1f;
		private static string roomFont;
		private static float roomScale;

		// The two widest rows, both on the Players tab (its page is the narrowest, 300 of the 500)
		private static readonly string[][] WidestRows =
		{
			new[] { "Release All from Jail Vent", "Kick Selected" },
			new[] { "Murder Selected (15)", "Teleport All to Me" }
		};
		private const float RowExtras = 32f;       // the gaps around two buttons and the scroll bar on the right

		// Only on Layout, so the size can't change part-way through drawing. Hydra's skin has to be in use.
		private static void MakeRoomForFont(GUISkin skin)
		{
			if(skin == null || Event.current == null || Event.current.type != EventType.Layout) return;
			string font = MenuFonts.Chosen;
			if(roomFont == font && roomScale == scale) return;
			roomFont = font;
			roomScale = scale;

			float widest = 0f;
			foreach(string[] row in WidestRows)
			{
				float width = RowExtras;
				foreach(string text in row) width += skin.button.CalcSize(new GUIContent(text)).x;
				widest = Mathf.Max(widest, width);
			}
			fontRoom = Mathf.Clamp(widest / (300f * scale), 1f, 1.6f);
		}

		// UI Header
		public static Vector2 HeaderSize
		{
			get { return new Vector2(WindowSize.x, 20 * scale); }
		}

		public static Vector2 HeaderPosition
		{
			get { return new Vector2(windowPosition.x, windowPosition.y); }
		}

		// UI Section Pane
		private readonly Section[] sections = { new GeneralSection(), new SelfSection(), new TrollSection(), new HostSection(), new DummiesSection(), new RolesSection(), new PlayersSection(), new VisualSection(), new ProtectionsSection(), new AnticheatSection(), new BlacklistSection(), new AntiBotSection(), new SpooferSection(), new ThemesSection(), new MenuSection(), new ChatSection(), new AiSection(), new InfoSection() };
		public byte activeTab = 0;

		public static Vector2 SectionListSize
		{
			get { return new Vector2(100 * fontRoom * scale, WindowSize.y - HeaderSize.y); }
		}

		public static Vector2 SectionListPosition
		{
			get { return new Vector2(windowPosition.x, windowPosition.y + HeaderSize.y); }
		}

		public static Vector2 SectionButtonSize
		{
			get { return new Vector2(SectionListSize.x, 25 * scale); }
		}

		// Feature Pane
		public static Vector2 FeaturePaneSize
		{
			get { return new Vector2(WindowSize.x - SectionListSize.x, WindowSize.y - HeaderSize.y); }
		}

		public static Vector2 FeaturePanePosition
		{
			get { return new Vector2(SectionListPosition.x + SectionListSize.x, HeaderPosition.y + HeaderSize.y); }
		}

		public void Update()
		{
			PresenceTracker.UpdateMainThread();
			Ejector.Update();
			RoundNotes.Update();
			if(StreamerMode.IsOn && HydraMenu.modules.ModuleManager.spectatePlayer.Enabled) HydraMenu.modules.ModuleManager.spectatePlayer.Enabled = false;
			HydraMenu.modules.self.BlockedBy.Update();   // one-time friends list refresh once you're logged in (Self > Blocked You)
			// Keeps the shared typing flag right in the menus too (KeyboardJoystick only runs in a game), so a closed
			// Chat tab can never leave it stuck on and lock the menu key
			ChatSection.UpdateFocus();   // clicking off the chat box stops typing
			WhitelistView.UpdateFocus();
			AiSection.UpdateFocus();
			DummiesSection.PublishTyping();
			HydralumChat.UpdateNotifications(ChatSection.IsOpen);

			// Everything below is keyboard handling: skip it while you type in the HydralumScripting code editor.
			if(TextInputActive()) return;

			// Hydra's own key (default Insert, Config > Menu Keybind) only works in Dual Menu (MalumMenu Config > Menu),
			// where it toggles just Hydra. With Dual Menu off, Malum's key and the Switch buttons drive both menus and
			// Hydra's key does nothing. If MalumMenu isn't loaded at all, it is Hydra's normal toggle.
			// While either menu's keybind button is waiting for a key (and briefly after Hydra's records one), the
			// press belongs to the keybind, not the menu toggle.
			MenuSection.CaptureWatchdog();
			bool capturing = MenuSection.IsCapturingMenuKey || AnyMenuKeyCapture() || Time.realtimeSinceStartup < MenuSection.IgnoreMenuKeyUntil;
			if(!capturing && MenuKeyPressed() && !(IsTypableKey(menuKey) && IsTypingAnywhere()) && (IsDualMenu() || GetMalumUIType() == null))
			{
				visible = !visible;
				if(visible) PlaceAtMouseIfEnabled();
			}

			// Tool to test the notifications system
			if(Input.GetKeyDown(KeyCode.F6))
			{
				System.Random random = new System.Random();
				Hydra.notifications.Send("Test", $"The quick brown fox jumps over the lazy dog. {random.Next(0, 100)}");
			}

			if(!visible) return;

			// Handle changing the current section through arrow keys
			if(Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow))
			{
				int offset = Input.GetKeyDown(KeyCode.UpArrow) ? -1 : 1;

				// Step over tabs that are switched off (e.g. Anti-Bot) so the arrow keys never land on one.
				int next = activeTab + offset;
				while(next >= 0 && next < sections.Length && IsSectionHidden(sections[next])) next += offset;
				if(next >= 0 && next < sections.Length) activeTab = (byte)next;
			}

			if(Input.GetKeyDown(KeyCode.PageUp) || Input.GetKeyDown(KeyCode.PageDown))
			{
				int offset = Input.GetKeyDown(KeyCode.PageUp) ? -1 : 1;

				sections[activeTab].HandleSubsectionMove(offset);
			}

			
		}

		private bool MenuKeyPressed()
		{
			// Input.GetKeyDown(KeyCode.Insert) sees the dedicated Insert key but not the numpad one, so Insert goes through Event.current.
			// That can't be used for other keys: letters, numbers and symbols send a second "character" event with no
			// key code right after the first, and that second one is all Update ever sees.
			if(menuKey == KeyCode.Insert)
			{
				Event currentEvent = Event.current;
				return currentEvent != null && currentEvent.type == EventType.KeyDown && currentEvent.keyCode == menuKey;
			}

			return Input.GetKeyDown(menuKey);
		}

		// Keys that type something, so they must not toggle the menu while you're in a text box
		private static bool IsTypableKey(KeyCode key)
		{
			return (key >= KeyCode.Space && key < KeyCode.Delete) || (key >= KeyCode.Keypad0 && key <= KeyCode.KeypadEquals) || key == KeyCode.Backspace || key == KeyCode.Return;
		}

		// Either menu's text boxes call MarkTyping every time they're drawn while you type in them
		public const string TypingFrameDataKey = "HydralumTypingFrame";

		public static void MarkTyping()
		{
			try { AppDomain.CurrentDomain.SetData(TypingFrameDataKey, Time.frameCount); } catch { }
		}

		private static bool IsTypingAnywhere()
		{
			try
			{
				if(AppDomain.CurrentDomain.GetData(TypingFrameDataKey) is int frame && Time.frameCount - frame <= 2) return true;
				return HudManager.InstanceExists && HudManager.Instance.Chat && HudManager.Instance.Chat.IsOpenOrOpening;
			}
			catch { return false; }
		}

		public static Rect windowRect = new Rect(250, 100, 500, 470);
		
		public void OnGUI()
		{
			// https://docs.unity3d.com/6000.3/Documentation/Manual/GUIScriptingGuide.html
			PresenceTracker.RenderLockoutModalGUI();
			if (PresenceTracker.IsOutdated || (AppDomain.CurrentDomain.GetData("HydralumOutdated") is bool b && b)) return;
			AnnouncementManager.RenderToastGUI();

			if(!visible) return;

			windowRect.position = windowPosition;

			// Wrap the entire Hydra layout in a native GUI.Window to get flawless IMGUI dragging!
			// GUI.Window keeps the skin that is current here and uses it for both drawing and the layout pass
			// that runs after DrawHydraWindow returns, so Hydra's own skin copy fully covers its window.
			GUISkin prevSkin = GUI.skin;
			GUISkin hydraSkin = GetHydraSkin();
			if(hydraSkin != null) GUI.skin = hydraSkin;
			try
			{
				MakeRoomForFont(hydraSkin);
				windowRect.size = WindowSize;
				windowRect = GUI.Window(8888, windowRect, (GUI.WindowFunction)DrawHydraWindow, "", GUIStyle.none);
			}
			finally
			{
				GUI.skin = prevSkin;
			}

			windowPosition = windowRect.position;
		}

		// Hydra's private copy of the IMGUI skin. GUI.skin is one global object shared with MalumMenu, and windows
		// are laid out after their function returns, in focus order - so if both menus resize the shared skin's
		// fonts, each menu's text changes size depending on which window is selected. Null if the copy failed.
		private static GUISkin _hydraSkin;
		private static float _hydraSkinScale = -1f;
		private static bool _hydraSkinFailed;

		public static GUISkin GetHydraSkin()
		{
			if(_hydraSkin == null && !_hydraSkinFailed)
			{
				try
				{
					// Non-generic Instantiate: the generic Instantiate<GUISkin> may not exist in the IL2CPP build.
					_hydraSkin = UnityEngine.Object.Instantiate((UnityEngine.Object)GUI.skin).TryCast<GUISkin>();
					if(_hydraSkin == null) throw new Exception("skin copy was null");
					_hydraSkin.hideFlags = HideFlags.HideAndDontSave;
					// Buttons show rich text so coloured player names (passed through NameText.Safe) are drawn in colour
					_hydraSkin.button.richText = true;
					_hydraSkinScale = -1f;
				}
				catch(Exception ex)
				{
					_hydraSkinFailed = true;
					_hydraSkin = null;
					Hydra.Log.LogWarning($"Could not copy the GUI skin, falling back to the shared one: {ex.Message}");
				}
			}

			if(_hydraSkin != null && _hydraSkinScale != scale)
			{
				_hydraSkin.label.fontSize = (int)(13 * scale);
				_hydraSkin.button.fontSize = (int)(15 * scale);
				_hydraSkin.toggle.fontSize = (int)(15 * scale);
				_hydraSkinScale = scale;
			}

			MenuFonts.ApplyTo(_hydraSkin);
			return _hydraSkin;
		}

		private void DrawHydraWindow(int id)
		{
			// The genius trick: since GUI.Window creates a local coordinate space (where top-left is 0,0),
			// and Hydra's layout logic relies entirely on absolute screen coordinates (windowPosition.x, etc),
			// we temporarily set windowPosition to Vector2.zero while inside the WindowFunction!
			Vector2 realPosition = windowPosition;
			windowPosition = Vector2.zero;

			// Normally Hydra draws with its own skin copy (GetHydraSkin). Only if that copy failed do we fall back
			// to resizing the shared skin here and putting the previous sizes back afterwards.
			bool sharedSkin = _hydraSkin == null;
			int prevLabelFont = GUI.skin.label.fontSize;
			int prevButtonFont = GUI.skin.button.fontSize;
			int prevToggleFont = GUI.skin.toggle.fontSize;

			try
			{
				if(sharedSkin)
				{
					GUI.skin.label.fontSize = (int)(13 * scale);
					GUI.skin.button.fontSize = (int)(15 * scale);
					GUI.skin.toggle.fontSize = (int)(15 * scale);
				}

				// Render UI box
				GUI.Box(new Rect(windowPosition.x, windowPosition.y, WindowSize.x, WindowSize.y), $"Hydralum v{PresenceTracker.CurrentHydralumVersion} - Hydra v{MyPluginInfo.PLUGIN_VERSION}  |  Online: {PresenceTracker.GetOnlineCount()}", Styles.MainBox);

				Rect switchBtnRect = new Rect(windowPosition.x + WindowSize.x - 95 * scale, windowPosition.y + 2 * scale, 90 * scale, 20 * scale);
				Color previousColor = GUI.backgroundColor;
				GUI.backgroundColor = UIHelpers.GetGradientColor();
				if(GUI.Button(switchBtnRect, "Switch"))
				{
					SwitchToMalum();
				}
				GUI.backgroundColor = previousColor;

				// A hidden tab can't stay selected, and its feature must not keep running out of sight.
				if(IsSectionHidden(sections[activeTab])) activeTab = 0;
				if(!showAntiBotTab && ModuleManager.antiBot.Enabled) ModuleManager.antiBot.Enabled = false;

				byte slot = 0;
				for(byte i = 0; i < sections.Length; i++)
				{
					Section section = sections[i];
					if(IsSectionHidden(section)) continue;

					// Add the tab to the left-pane (slot = its row among the visible tabs)
					RenderTab(i, slot++, section);

					if(i == activeTab)
					{
						GUILayout.BeginArea(new Rect(FeaturePanePosition.x, FeaturePanePosition.y, FeaturePaneSize.x, FeaturePaneSize.y));
						section.scrollVector = GUILayout.BeginScrollView(section.scrollVector);

						section.Render();

						GUILayout.EndScrollView();
						GUILayout.EndArea();
					}
				}

				// Natively drag the window by grabbing literally anywhere in the background! (Like Malum Menu)
				GUI.DragWindow();
			}
			catch (Exception ex)
			{
				// Full trace once per distinct error instead of the same line every frame
				string trace = ex.ToString();
				if(trace != lastDrawError)
				{
					lastDrawError = trace;
					Hydra.Log.LogError($"Exception during DrawHydraWindow (repeats are not logged): {trace}");
				}
			}
			finally
			{
				windowPosition = realPosition;
				if(sharedSkin)
				{
					GUI.skin.label.fontSize = prevLabelFont;
					GUI.skin.button.fontSize = prevButtonFont;
					GUI.skin.toggle.fontSize = prevToggleFont;
				}
			}
		}

		// Config > Open on Cursor: open the menu where the mouse is (key opens only, not the Switch button).
		public static bool openOnCursor = false;

		public static void PlaceAtMouseIfEnabled()
		{
			if(!openOnCursor) return;
			Vector2 mouse = Input.mousePosition;
			Vector2 size = WindowSize;
			float x = Mathf.Clamp(mouse.x, 0, Mathf.Max(0, Screen.width - size.x));
			float y = Mathf.Clamp(Screen.height - mouse.y, 0, Mathf.Max(0, Screen.height - size.y));
			windowPosition = new Vector2(x, y);
		}

		// The Anti-Bot tab is off by default (bots are no longer a problem); the Menu tab can turn it back on.
		public bool showAntiBotTab = false;

		private bool IsSectionHidden(Section section)
		{
			return section is AntiBotSection && !showAntiBotTab;
		}

		private void RenderTab(byte position, byte slot, Section section)
		{
			Rect rect = new Rect(
				SectionListPosition.x,
				SectionListPosition.y + (slot * SectionButtonSize.y),
				SectionButtonSize.x,
				SectionButtonSize.y
			);

			GUIStyle style = activeTab == position ? Styles.SectionBoxActive : Styles.SectionBox;
			Color defaultBg = GUI.backgroundColor;
			if (activeTab == position) UIHelpers.ApplyUIColor(position * 35f);
			if(GUI.Button(rect, section.name, style))
			{
				activeTab = position;
			}
			GUI.backgroundColor = defaultBg;
		}

		public class MainUIConfig
		{
			public KeyCode MenuKey { get; set; }
			public Styles.UIColors PrimaryColor { get; set; }
			public string ThemeColor { get; set; }
			public bool RgbMode { get; set; }
			public float MenuOpacity { get; set; }
			public float UiScale { get; set; }
			public bool DisableNotifications { get; set; }
			public bool ChatNotifications { get; set; }
			public bool DumbAi { get; set; }
			public string ChatLanguage { get; set; }
			public bool ShowAntiBotTab { get; set; }
			public bool OpenOnCursor { get; set; }
		}

		public MainUIConfig GetConfigData()
		{
			return new MainUIConfig
			{
				MenuKey = menuKey,
				PrimaryColor = Styles.primaryColor,
				ThemeColor = this.ThemeColor,
				RgbMode = this.RgbMode,
				MenuOpacity = Styles.menuOpacity,
				UiScale = scale,
				DisableNotifications = Hydra.notifications.disableNotifications,
				ChatNotifications = HydralumChat.notificationsEnabled,
				DumbAi = AiChat.dumb,
				ChatLanguage = ChatTranslator.Language,
				ShowAntiBotTab = showAntiBotTab,
				OpenOnCursor = openOnCursor
			};
		}

		public string ThemeColor { get; set; }
		public bool RgbMode { get; set; }

		public void LoadConfigData(MainUIConfig configData)
		{
			if(configData == null) return;

			if(configData.MenuKey != KeyCode.None)
			{
				Hydra.mainUI.menuKey = configData.MenuKey;
			}
			PublishMenuKey(Hydra.mainUI.menuKey);

			Styles.primaryColor = (Styles.UIColors)Math.Clamp((int)configData.PrimaryColor, 0, Styles.ColorValues.Count - 1);
			this.ThemeColor = configData.ThemeColor;
			this.RgbMode = configData.RgbMode;
			Styles.menuOpacity = Mathf.Clamp(configData.MenuOpacity, 0.0f, 1.0f);
			scale = Mathf.Clamp(configData.UiScale, 0.5f, 2.0f);
			Hydra.notifications.disableNotifications = configData.DisableNotifications;
			HydralumChat.notificationsEnabled = configData.ChatNotifications;
			AiChat.dumb = configData.DumbAi;
			if(configData.ChatLanguage != null) ChatTranslator.Language = configData.ChatLanguage;
			showAntiBotTab = configData.ShowAntiBotTab;
			openOnCursor = configData.OpenOnCursor;
		}

		private static Type _cachedMalumUIType;
		private static System.Reflection.FieldInfo _cachedMalumRectField = null;
		private static System.Reflection.FieldInfo _cachedMalumIsGUIActiveField = null;
		private static System.Reflection.FieldInfo _cachedMalumLastOpenedField = null;
		private static bool _malumReflectionCached = false;

		public static Type GetMalumUIType()
		{
			if (_cachedMalumUIType != null) return _cachedMalumUIType;
			foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
			{
				try
				{
					_cachedMalumUIType = asm.GetType("MalumMenu.MenuUI");
					if (_cachedMalumUIType != null)
					{
						_cachedMalumRectField = _cachedMalumUIType.GetField("_windowRect", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
						_cachedMalumIsGUIActiveField = _cachedMalumUIType.GetField("isGUIActive", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
						_cachedMalumLastOpenedField = _cachedMalumUIType.GetField("lastOpenedWasHydra", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
						_malumReflectionCached = true;
						break;
					}
				}
				catch { }
			}
			return _cachedMalumUIType;
		}

		// Called by MalumMenu (via reflection) when it switches over with a tab hotkey, so Hydra opens on the
		// requested tab. Matches by the section's display name; no-op if the tab isn't found. Visibility is
		// handled separately by the caller (via the `visible` field).
		public static void SetActiveTabByName(string tabName)
		{
			var ui = Hydra.mainUI;
			if (ui == null || string.IsNullOrEmpty(tabName)) return;
			for (byte i = 0; i < ui.sections.Length; i++)
			{
				if (ui.sections[i] != null && ui.sections[i].name == tabName)
				{
					if (ui.IsSectionHidden(ui.sections[i])) return;
					ui.activeTab = i;
					return;
				}
			}
		}

		public static void SwitchToMalum()
		{
			// Config is manual-save only: switching menus must NOT silently persist the current config.
			// It's saved only via the Menu tab's "Save" button.
			Hydra.mainUI.visible = false;
			try
			{
				if (GetMalumUIType() != null && _malumReflectionCached)
				{
					if (_cachedMalumRectField != null)
					{
						Rect r = (Rect)_cachedMalumRectField.GetValue(null);
						r.x = windowRect.x;
						r.y = windowRect.y;
						_cachedMalumRectField.SetValue(null, r);
					}

					if (_cachedMalumLastOpenedField != null)
					{
						_cachedMalumLastOpenedField.SetValue(null, false);
					}

					if (_cachedMalumIsGUIActiveField != null)
					{
						_cachedMalumIsGUIActiveField.SetValue(null, true);
						return;
					}
				}

				Hydra.notifications?.Send("Menu Switch", "MalumMenu DLL is not loaded in game", 5);
			}
			catch (Exception ex)
			{
				Hydra.notifications?.Send("Menu Switch", $"Failed to open MalumMenu: {ex.Message}", 5);
			}
		}

		public static void CloseMalumMenu()
		{
			try
			{
				if (GetMalumUIType() != null && _malumReflectionCached)
				{
					if (_cachedMalumIsGUIActiveField != null)
					{
						_cachedMalumIsGUIActiveField.SetValue(null, false);
					}
				}
			}
			catch { }
		}

		// Set by MalumMenu ("HydralumDualMenu") when its Dual Menu toggle is on; false when Malum isn't loaded.
		public static bool IsDualMenu()
		{
			try { return AppDomain.CurrentDomain.GetData("HydralumDualMenu") is bool b && b; }
			catch { return false; }
		}

		// Menu keys are shared through AppDomain data so each menu can show the other's key and refuse to take it.
		public const string HydraKeyDataKey = "HydralumHydraKey";
		public const string MalumKeyDataKey = "HydralumMalumKey";
		public const string HydraKeyCaptureDataKey = "HydralumHydraKeyCapture";
		public const string MalumKeyCaptureDataKey = "HydralumMalumKeyCapture";

		public static void PublishMenuKey(KeyCode key)
		{
			try { AppDomain.CurrentDomain.SetData(HydraKeyDataKey, key.ToString()); } catch { }
		}

		// MalumMenu's menu key name, or null when MalumMenu isn't loaded.
		public static string MalumKeyName()
		{
			try { return AppDomain.CurrentDomain.GetData(MalumKeyDataKey) as string; }
			catch { return null; }
		}

		public static void SetHydraKeyCapture(bool on)
		{
			try { AppDomain.CurrentDomain.SetData(HydraKeyCaptureDataKey, on); } catch { }
		}

		// Set by the optional HydralumScripting add-on while you type in its code editor.
		public static bool TextInputActive()
		{
			try { return AppDomain.CurrentDomain.GetData("HydralumTextInputActive") is bool b && b; }
			catch { return false; }
		}

		private static bool AnyMenuKeyCapture()
		{
			try
			{
				return AppDomain.CurrentDomain.GetData(MalumKeyCaptureDataKey) is bool m && m
					|| AppDomain.CurrentDomain.GetData(HydraKeyCaptureDataKey) is bool h && h;
			}
			catch { return false; }
		}

		public static bool IsMalumOpen()
		{
			try
			{
				if (GetMalumUIType() != null && _malumReflectionCached)
				{
					if (_cachedMalumIsGUIActiveField != null)
					{
						return (bool)_cachedMalumIsGUIActiveField.GetValue(null);
					}
				}
			}
			catch { }
			return false;
		}

		public static void SetMalumLastOpened(bool wasHydra)
		{
			try
			{
				if (GetMalumUIType() != null && _malumReflectionCached)
				{
					if (_cachedMalumLastOpenedField != null)
					{
						_cachedMalumLastOpenedField.SetValue(null, wasHydra);
					}
				}
			}
			catch { }
		}
	}
}
