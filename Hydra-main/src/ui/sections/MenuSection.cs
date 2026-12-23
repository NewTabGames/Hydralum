using System;
using System.Diagnostics;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	internal class MenuSection : Section
	{
		public MenuSection() : base("Config") { }

		private byte configIndex = 0;
		private string configNameInput = "";
		private bool typingConfigName = false;

		// Start the selector on the ACTIVE config (the one loaded at launch), not just the first file in
		// the list. Otherwise Save/Load/Delete default to configList[0], so saving silently writes to the
		// wrong config and your changes are gone on the next launch (which reloads the active one).
		private bool syncedToActiveConfig = false;

		// Builds the config name from raw GUI key events. GUILayout.TextField is unstripped under IL2CPP
		// and crashes ("Method unstripping failed"), so we capture typed characters ourselves instead.
		private void CaptureConfigNameInput()
		{
			MainUI.MarkTyping();
			var e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)
			{
				typingConfigName = false;
				e.Use();
				return;
			}

			if(e.keyCode == KeyCode.Backspace)
			{
				if(!string.IsNullOrEmpty(configNameInput))
					configNameInput = configNameInput.Substring(0, configNameInput.Length - 1);
				e.Use();
				return;
			}

			char c = e.character;
			if(c != '\0' && !char.IsControl(c) && configNameInput.Length < 32)
			{
				configNameInput += c;
				e.Use();
			}
		}

		// ---- Menu Keybind (Hydra's own menu key; only used in Dual Menu, see MainUI.Update) ----
		private static bool listeningForMenuKey = false;
		private static int listenDrawnFrame;
		private static string menuKeyError;
		private static float menuKeyErrorUntil;

		// Read by MainUI.Update: Hydra's key does nothing while waiting for a key, and for a moment after one is
		// recorded (so the press that set the key doesn't also toggle the menu).
		public static bool IsCapturingMenuKey => listeningForMenuKey;
		public static float IgnoreMenuKeyUntil;

		private static void SetListening(bool on)
		{
			listeningForMenuKey = on;
			if(on) listenDrawnFrame = Time.frameCount;
			MainUI.SetHydraKeyCapture(on);
		}

		// Called every frame from MainUI.Update: if the Config tab stopped drawing (menu closed or tab changed)
		// while waiting for a key, stop waiting - otherwise both menus' keys would stay blocked.
		public static void CaptureWatchdog()
		{
			if(listeningForMenuKey && Time.frameCount - listenDrawnFrame > 3) SetListening(false);
		}

		private void RenderMenuKeybind()
		{
			GUILayout.Label("Menu Keybind:");
			string btnText = listeningForMenuKey
				? "<color=yellow>Press any key... (Esc to cancel)</color>"
				: $"Key: <b>{Hydra.mainUI.menuKey}</b>";
			if(GUILayout.Button(btnText)) SetListening(!listeningForMenuKey);

			if(listeningForMenuKey)
			{
				listenDrawnFrame = Time.frameCount;
				var e = Event.current;
				if(e != null && e.isKey && e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
				{
					string malumKey = MainUI.MalumKeyName();
					if(e.keyCode == KeyCode.Escape)
					{
						SetListening(false);
					}
					else if(malumKey != null && string.Equals(e.keyCode.ToString(), malumKey, StringComparison.OrdinalIgnoreCase))
					{
						// Both menus on one key would toggle together in Dual Menu - keep them apart.
						menuKeyError = $"{e.keyCode} is MalumMenu's key - pick another";
						menuKeyErrorUntil = Time.realtimeSinceStartup + 4f;
						SetListening(false);
					}
					else
					{
						Hydra.mainUI.menuKey = e.keyCode;
						MainUI.PublishMenuKey(e.keyCode);
						IgnoreMenuKeyUntil = Time.realtimeSinceStartup + 0.4f;
						SetListening(false);
					}
					e.Use();
				}
			}

			if(!string.IsNullOrEmpty(menuKeyError) && Time.realtimeSinceStartup < menuKeyErrorUntil)
				GUILayout.Label($"<color=#ff6666>{menuKeyError}</color>");

			GUILayout.Label("<color=#9A9A9A>The menu keybind is for Dual Mode in MalumMenu > Config. Press Save to keep it.</color>");
		}

		public override void Render()
		{
			// GUILayout.Label($"Texture 2D memory usage: {Texture2D.currentTextureMemory}");
			Hydra.notifications.disableNotifications = GUILayout.Toggle(Hydra.notifications.disableNotifications, "Disable Notifications");
			MainUI.openOnCursor = GUILayout.Toggle(MainUI.openOnCursor, "Open on Cursor");

			RenderMenuKeybind();

			GUILayout.BeginHorizontal();
			Hydra.mainUI.showAntiBotTab = GUILayout.Toggle(Hydra.mainUI.showAntiBotTab, "Enable Anti-Bot Tab", GUILayout.ExpandWidth(false));
			GUILayout.Label("<color=#9A9A9A>(bots are no longer a problem)</color>");
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Eject"))
			{
				Hydra.Eject();
			}

			GUILayout.Space(5);
			GUILayout.Label($"Config:\nCurrent Config: {Hydra.config.currentConfig}");

			// One-time: point the selector at the active config so Save targets the config you're using.
			if(!syncedToActiveConfig)
			{
				int activeIndex = Hydra.config.configList.IndexOf(Hydra.config.currentConfig);
				if(activeIndex >= 0) configIndex = (byte)activeIndex;
				syncedToActiveConfig = true;
			}

			// Keep the selection in range (a delete can shrink the list beneath the old index)
			if(configIndex >= Hydra.config.configList.Count) configIndex = (byte)(Hydra.config.configList.Count - 1);

			GUILayout.Label($"Selected Config: {Hydra.config.configList[configIndex]}");
			configIndex = (byte)GUILayout.HorizontalSlider(configIndex, 0, Hydra.config.configList.Count - 1);

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Save"))
			{
				Hydra.config.SaveConfig(Hydra.config.configList[configIndex]);
				Hydra.notifications.Send("Config", $"Saved '{Hydra.config.configList[configIndex]}'.");
			}

			if(GUILayout.Button("Load"))
			{
				Hydra.config.LoadConfig(Hydra.config.configList[configIndex]);
				Hydra.notifications.Send("Config", $"Loaded '{Hydra.config.configList[configIndex]}'.");
			}

			if(GUILayout.Button("Delete"))
			{
				string toDelete = Hydra.config.configList[configIndex];
				if(Hydra.config.DeleteConfig(toDelete))
				{
					if(configIndex >= Hydra.config.configList.Count) configIndex = (byte)(Hydra.config.configList.Count - 1);
					Hydra.notifications.Send("Config", $"Deleted '{toDelete}'.");
				}
				else
				{
					Hydra.notifications.Send("Config", "Can't delete the last config.");
				}
			}
			GUILayout.EndHorizontal();

			// Name field used by New (named) and Rename. TextField is unstripped under IL2CPP, so this
			// is a click-to-type button backed by manual key capture instead.
			string nameLabel = typingConfigName
				? (string.IsNullOrEmpty(configNameInput) ? "Type a name..." : configNameInput + "_")
				: (string.IsNullOrEmpty(configNameInput) ? "Name: (click to type)" : "Name: " + configNameInput);
			if(GUILayout.Button(nameLabel)) typingConfigName = !typingConfigName;
			if(typingConfigName) CaptureConfigNameInput();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("New"))
			{
				// Use the typed name if given, otherwise auto-generate one ("Hydra 1", "Hydra 2", ...)
				if(!string.IsNullOrWhiteSpace(configNameInput))
				{
					if(Hydra.config.CreateNamedConfig(configNameInput))
					{
						configIndex = (byte)Hydra.config.configList.IndexOf(Hydra.config.currentConfig);
						Hydra.notifications.Send("Config", $"Created '{Hydra.config.currentConfig}'.");
						configNameInput = "";
						typingConfigName = false;
					}
					else
					{
						Hydra.notifications.Send("Config", "Name is empty or already exists.");
					}
				}
				else
				{
					string configName = Hydra.config.GetUnusedConfigName();
					// I doubt anyone will actually have 255 configs with the pattern of "Hydra [1-255]", but just in case...
					if(configName == null)
					{
						Hydra.notifications.Send("Config", "Failed to find an unused config name.");
						return;
					}

					Hydra.config.CreateNewConfig(configName);
					configIndex = (byte)Hydra.config.configList.IndexOf(Hydra.config.currentConfig);
				}
			}

			if(GUILayout.Button("Rename"))
			{
				string oldName = Hydra.config.configList[configIndex];
				if(Hydra.config.RenameConfig(oldName, configNameInput))
				{
					configIndex = (byte)Hydra.config.configList.IndexOf(Hydra.config.SanitizeConfigName(configNameInput));
					Hydra.notifications.Send("Config", $"Renamed '{oldName}'.");
					configNameInput = "";
					typingConfigName = false;
				}
				else
				{
					Hydra.notifications.Send("Config", "Name is empty or already exists.");
				}
			}
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Open Config Folder"))
			{
				Process.Start("explorer.exe", Hydra.config.CONFIG_PATH);
			}
		}
	}
}