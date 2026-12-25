using AmongUs.Data;
using AmongUs.GameOptions;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HydraMenu.assets;
using HydraMenu.modules;
using HydraMenu.network;
using HydraMenu.routines;
using Hazel;
using InnerNet;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	internal class PlayersSection : Section
	{
		private static GUIStyle wrapLabelStyle;
		private static System.IntPtr wrapLabelSkin;
		public PlayersSection() : base("Players") { }

		public static Vector2 PlayerPaneSize
		{
			get { return new Vector2(100 * MainUI.scale, MainUI.WindowSize.y - MainUI.HeaderSize.y); }
		}

		public static Vector2 PlayerPanePosition
		{
			get { return new Vector2(MainUI.SectionListPosition.x + MainUI.SectionListSize.x, MainUI.HeaderSize.y + MainUI.HeaderPosition.y); }
		}

		public static Vector2 PlayerButtonSize
		{
			get { return new Vector2(PlayerPaneSize.x, 30 * MainUI.scale); }
		}

		public static Vector2 PlayerOptionsSize
		{
			get { return new Vector2(MainUI.WindowSize.x - MainUI.SectionListSize.x - PlayerPaneSize.x, MainUI.WindowSize.y - MainUI.HeaderSize.y); }
		}

		public static Vector2 PlayerOptionsPosition
		{
			get { return new Vector2(PlayerPanePosition.x + PlayerPaneSize.x, MainUI.HeaderPosition.y + MainUI.HeaderSize.y); }
		}

		public static Vector2 PlayerColorBoxSize
		{
			get { return new Vector2(5 * MainUI.scale, PlayerButtonSize.y); }
		}

		public static PlayerControl selectedPlayer;
		public static readonly HashSet<byte> selectedPlayerIds = new();
		private Vector2 subsectionScrollVector;

		private Controls.PlayerColors selectedColor = Controls.PlayerColors.Red;
		private int selectedVent = 0;
		private uint selectedLevel = 200;
		private string levelInput = "";
		private bool typingLevel = false;

		// Jail Vent rows that come and go, decided on Layout so a click can't change the control count mid-event
		private bool jailShowRoomPicker = false;
		private bool jailShowFastWarning = false;

		public override void HandleSubsectionMove(int offset)
		{
			if(PlayerControl.AllPlayerControls.Count == 0) return;

			int currentPlayer = PlayerControl.AllPlayerControls.IndexOf(selectedPlayer);
			int newPosition = Math.Clamp(currentPlayer + offset, 0, PlayerControl.AllPlayerControls.Count - 1);

			selectedPlayer = PlayerControl.AllPlayerControls[newPosition];
			selectedPlayerIds.Clear();
			if(selectedPlayer != null)
			{
				selectedPlayerIds.Add(selectedPlayer.PlayerId);
			}
		}

		public override void Render()
		{
			if(PlayerControl.AllPlayerControls.Count == 0)
			{
				GUILayout.Label("There are currently no online players.");
				return;
			}

			GUI.Box(new Rect(0, 0, PlayerPaneSize.x, PlayerPaneSize.y), "", Styles.MainBox);

			// Clean up disconnected or despawned players from selection set
			selectedPlayerIds.RemoveWhere(id => {
				var p = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(pc => pc != null && pc.PlayerId == id);
				return p == null || p.Data == null || p.Data.Disconnected;
			});

			// If no player is selected at all and we have online players, default select the first player once
			if(selectedPlayerIds.Count == 0 && selectedPlayer == null && PlayerControl.AllPlayerControls.Count > 0)
			{
				var first = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p != null && p.Data != null && !p.Data.Disconnected);
				if(first?.Data != null)
				{
					selectedPlayerIds.Add(first.PlayerId);
					selectedPlayer = first;
				}
			}

			// Read before any button: once a button takes the click, Ctrl no longer shows on the event
			ctrlHeld = Controls.CtrlHeld();

			// Render all player selection buttons first (so button clicks update selectedPlayerIds immediately)
			byte visualIndex = 0;
			for(int i = 0; i < PlayerControl.AllPlayerControls.Count; i++)
			{
				PlayerControl player = PlayerControl.AllPlayerControls[i];
				if(player == null || player.Data == null) continue;

				RenderPlayerSelection(visualIndex++, player);
			}

			// Gather selected players AFTER buttons have updated selectedPlayerIds on this frame
			List<PlayerControl> selectedList = new();
			for(int i = 0; i < PlayerControl.AllPlayerControls.Count; i++)
			{
				PlayerControl player = PlayerControl.AllPlayerControls[i];
				if(player != null && player.Data != null && !player.Data.Disconnected && selectedPlayerIds.Contains(player.PlayerId))
				{
					selectedList.Add(player);
				}
			}

			GUILayout.BeginArea(new Rect(PlayerPaneSize.x, 0, PlayerOptionsSize.x, PlayerOptionsSize.y));
			subsectionScrollVector = GUILayout.BeginScrollView(subsectionScrollVector);

			if(selectedList.Count > 1)
			{
				RenderMultiPlayerControls(selectedList);
			}
			else if(selectedList.Count == 1)
			{
				selectedPlayer = selectedList[0];
				RenderPlayerControls(selectedList[0]);
			}
			else
			{
				GUILayout.Label("Select a player on the left.\n<color=#888888>(Hold Ctrl to select multiple)</color>");
			}

			GUILayout.EndScrollView();
			GUILayout.EndArea();
		}

		private bool ctrlHeld;

		private void RenderPlayerSelection(byte position, PlayerControl player)
		{
			Rect playerInfo = new Rect(0, position * PlayerButtonSize.y, PlayerButtonSize.x, PlayerButtonSize.y);

			string playerName = player.Data.PlayerName;
			if(AmongUsClient.Instance != null && player.OwnerId == AmongUsClient.Instance.HostId)
			{
				playerName = $"<color=#FFD700>{playerName}</color>";
			}
			playerName += $"\n<color=\"{GetRoleColor(player.Data.RoleType)}\">{player.Data.RoleType}</color>";

			bool isSelected = selectedPlayerIds.Contains(player.PlayerId);
			GUIStyle style = isSelected ? Styles.PlayerBoxActive : Styles.PlayerBox;

			Color defaultBg = GUI.backgroundColor;
			if (isSelected) UIHelpers.ApplyUIColor(position * 35f);
			if(GUI.Button(playerInfo, playerName, style))
			{
				if(ctrlHeld)
				{
					if(selectedPlayerIds.Contains(player.PlayerId))
					{
						selectedPlayerIds.Remove(player.PlayerId);
						if(selectedPlayer == player)
						{
							selectedPlayer = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(p => p?.Data != null && selectedPlayerIds.Contains(p.PlayerId));
						}
					}
					else
					{
						selectedPlayerIds.Add(player.PlayerId);
						selectedPlayer = player;
					}
				}
				else
				{
					selectedPlayerIds.Clear();
					selectedPlayerIds.Add(player.PlayerId);
					selectedPlayer = player;
				}
			}
			GUI.backgroundColor = defaultBg;

			Rect playerColor = new Rect(0, position * PlayerButtonSize.y, PlayerColorBoxSize.x, PlayerColorBoxSize.y);
			Controls.DrawCrewmateColorBox(playerColor, player.Data);
		}

		private string GetRoleColor(RoleTypes role)
		{
			return RoleManager.IsImpostorRole(role) ? "red" : "#8afcfc";
		}

		private void RenderPlayerControls(PlayerControl target)
		{
			if(target == null || target.Data == null)
			{
				GUILayout.Label("Specified target is not valid.");
				return;
			}

			bool hasAnticheat = Utilities.IsAnticheatPresent();

			string playerInfo =
				$"Name: {target.Data.PlayerName} ({Utilities.GetPlayerColor(target.Data)})" +
				$"\nRole: {target.Data.RoleType}" +
				$"\nState: " + (target.Data.IsDead ? "Dead" : "Alive") +
				$"\nClient: {(HydraMenu.anticheat.ModDetection.IsDetected(target.Data.PlayerId) ? HydraMenu.anticheat.ModDetection.GetClientLabel(target.Data.PlayerId) : "Unmodded")}";

			ClientData clientData = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromCharacter(target) : null;
			if(clientData != null)
			{
				var platform = clientData.PlatformData;
				bool streamerMode = DataManager.Settings.Gameplay.StreamerMode;
				string friendCodeStr = !string.IsNullOrEmpty(target.Data.FriendCode) ? target.Data.FriendCode : (clientData.FriendCode ?? "-");
				string puidStr = !string.IsNullOrEmpty(clientData.ProductUserId) ? clientData.ProductUserId : "-";

				playerInfo +=
					$"\nFriendcode: " + (streamerMode ? "REDACTED" : friendCodeStr) +
						$"\nPUID: " + (streamerMode ? "REDACTED" : puidStr) +
					$"\nLevel: {target.Data.PlayerLevel + 1}" +
					$"\nDevice: {(platform == null ? "-" : ((int)platform.Platform == 112 ? "Starlight" : platform.Platform.ToString()))}" +
					// Only Xbox, PlayStation and Switch players have a real account name here; everyone else gets "TESTNAME"
					(platform != null && !string.IsNullOrEmpty(platform.PlatformName) && !HydraMenu.anticheat.PlatformSpoofer.IsGenericPlatformName(platform.PlatformName)
						? "\nPlatform Name: " + (streamerMode ? "REDACTED" : platform.PlatformName) : "") +
					(AmongUsClient.Instance != null && target.OwnerId == AmongUsClient.Instance.HostId ? "\nHost: true" : "");
			}

			GUILayout.Label(playerInfo);

			if(GUILayout.Button("Copy Info"))
			{
				// Copy the whole info block shown above, as a clean plain-text list (tags stripped).
				GUIUtility.systemCopyBuffer = System.Text.RegularExpressions.Regex.Replace(playerInfo, "<.*?>", string.Empty);
			}

			ModuleManager.spectatePlayer.Enabled = Controls.PlayerSpecificToggle("Spectate", target, ref ModuleManager.spectatePlayer.target);
			ModuleManager.spectatePlayer.RefreshCameraTarget();
			ModuleManager.whisper.Enabled = Controls.PlayerSpecificToggle("Whisper", target, ref ModuleManager.whisper.target);

			Hydra.routines.petPlayer.Enabled = Controls.PlayerSpecificToggle("Pet Player", target, ref Hydra.routines.petPlayer.target);
			Hydra.routines.playerFollower.Enabled = Controls.PlayerSpecificToggle("Follow", target, ref Hydra.routines.playerFollower.target);
			Hydra.routines.jailVent.Enabled = Controls.PlayerSpecificToggle("Jail Vent", target, Hydra.routines.jailVent.targets);
			RenderJailVentSettings();

			bool wasImmortal = HydraMenu.modules.self.Immortality.IsImmortal(target.PlayerId);
			bool nowImmortal = GUILayout.Toggle(wasImmortal, "Immortal");
			if(nowImmortal != wasImmortal) HydraMenu.modules.self.Immortality.SetImmortal(target, nowImmortal);

			if(GUILayout.Button("Teleport"))
			{
				Teleporter.TeleportTo(target.transform.position);
			}

			if(GUILayout.Button("Teleport All To"))
			{
				if(AmongUsClient.Instance == null) { }
				else if(AmongUsClient.Instance.AmHost || !hasAnticheat)
				{
					Teleporter.TeleportAllTo(target.transform.position);
				}
				else
				{
					Hydra.notifications.Send("Teleport", "Teleporting all players requires Host authority on official servers.");
				}
			}

			if(GUILayout.Button("Murder"))
			{
				AttemptMurder(target);
			}

			if(GUILayout.Button("Telekill"))
			{
				AttemptTelekill(target);
			}

			if(GUILayout.Button("Copy Avatar"))
			{
				Utilities.CopyPlayer(target);
			}

			if(GUILayout.Button("Report Body"))
			{
				Utilities.AttemptStartMeeting(PlayerControl.LocalPlayer, target.Data);
			}

			if(GUILayout.Button("Kick Player"))
			{
				Utilities.KickPlayer(target);
			}

			SortedDictionary<int, string> vents = MapAssets.GetVents();

			int ventCount = vents != null && vents.Count > 0 ? vents.Count : (ShipStatus.Instance != null && ShipStatus.Instance.AllVents != null ? ShipStatus.Instance.AllVents.Count : 0);
			string ventName = vents != null && vents.ContainsKey(selectedVent) ? vents[selectedVent] : selectedVent.ToString();
			GUILayout.Label($"Teleport player to vent: {ventName}");
			selectedVent = (int)GUILayout.HorizontalSlider(selectedVent, 0, Math.Max(0, ventCount - 1));
			if(GUILayout.Button("Teleport") && ventCount > 0)
			{
				Teleporter.TeleportToVent(target, selectedVent);
			}

			GUILayout.Space(5);
			GUILayout.Label("Host Only Features:" + (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost ? "" : "\n(Using these will get you kicked!)"));

			Hydra.routines.discoHost.Enabled = Controls.PlayerSpecificToggle("Disco Mode", target, Hydra.routines.discoHost.targets);
			Hydra.routines.infiniteRoleCooldown.Enabled = Controls.PlayerSpecificToggle("Infinite Role Cooldown", target, Hydra.routines.infiniteRoleCooldown.targets);

			PlayerControl reportAs = ModuleManager.autoReportBodies.target;
			Controls.PlayerSpecificToggle("Auto Report Bodies As", target, ref reportAs);
			if(reportAs != ModuleManager.autoReportBodies.target) ModuleManager.autoReportBodies.SetTarget(reportAs);

			if(GUILayout.Button("Revive Player"))
			{
				Utilities.RevivePlayer(target);
			}

			if(GUILayout.Button("Give Noclip"))
			{
				Utilities.GiveNoclip(target);
			}

			if(GUILayout.Button("Force Meeting As"))
			{
				Utilities.AttemptStartMeeting(target, null);
			}

			if(GUILayout.Button("Invisible"))
			{
				SetPlayerInvisible(target);
			}

			if(GUILayout.Button("Kill (In Lobby)"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Kill In Lobby", "This feature can only be used if you are the host of the lobby.");
				}
				else
				{
					// Direct MurderPlayer (not the CheckMurder / murder-RPC path the anticheat blocks in the
					// pre-game lobby). As host our state is authoritative, so the target's dead flag syncs to
					// everyone, but the lobby has no body/ghost rendering, so clients just see them vanish.
					PlayerControl.LocalPlayer.MurderPlayer(target, MurderResultFlags.Succeeded);
					Hydra.notifications.Send("Kill In Lobby", $"Killed {target.Data.PlayerName} (lobby).", 5);
				}
			}

			GUILayout.Label("<color=#9A9A9A>(Clients can not see the body/ghost)</color>");

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Force All Votes To"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Vote Forcer", "This feature can only be used if you are the host of the lobby.");
				}
				else if(MeetingHud.Instance == null)
				{
					Hydra.notifications.Send("Vote Forcer", "This option can only be used when there is an active meeting.");
				}
				else
				{
					var voters = PlayerControl.AllPlayerControls.ToArray().Where(p => p != null && p.Data != null && !p.Data.Disconnected).ToList();
					MeetingHud.VoterState[] array = new MeetingHud.VoterState[voters.Count];

					for(int i = 0; i < array.Length; i++)
					{
						MeetingHud.VoterState state = new MeetingHud.VoterState();

						state.VoterId = voters[i].PlayerId;
						state.VotedForId = target.PlayerId;

						array[i] = state;
					}

					BatchedMessage batch = new BatchedMessage();
					batch.QueueVotingComplete(array, target.Data, false, false, 0);
					batch.FinishBatch();
				}
			}

			if(GUILayout.Button("Eject"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Eject Player", "You must be the host of the lobby in order to use this feature.");
				}
				else
				{
					BatchedMessage batch = new BatchedMessage();

					if(MeetingHud.Instance == null)
					{
						MeetingHud.Instance = UnityEngine.Object.Instantiate<MeetingHud>(HudManager.Instance.MeetingPrefab);
					}

					MeetingHud.VoterState[] votes = Array.Empty<MeetingHud.VoterState>();

					batch.QueueVotingComplete(votes, target.Data, false, false, 0);
					batch.QueueCloseMeeting();
					batch.FinishBatch();
				}
			}
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Frame Shapeshift"))
			{
				PlayerControl randomPl = Utilities.GetRandomPlayer(false, false, false, false);
				Utilities.ShapeshiftPlayer(target, randomPl);
			}

			if(GUILayout.Button("Frame for Killing All"))
			{
				AttemptFrameForKillingAll(target);
			}

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Flood Player with Tasks"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Assign Tasks", "You must be the host of the lobby in order to use this feature.");
				}
				else
				{
					byte[] taskIds = new byte[255];

					for(byte i = 0; i < 255; i++)
					{
						taskIds[i] = i;
					}

					target.Data.RpcSetTasks(taskIds);
				}
			}

			if(GUILayout.Button("Clear Tasks"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Assign Tasks", "You must be the host of the lobby in order to use this feature.");
				}
				else
				{
					target.Data.RpcSetTasks(Array.Empty<byte>());
				}
			}
			GUILayout.EndHorizontal();

			GUILayout.Space(5);
			GUILayout.Label("Game Options Modifier:");

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Blind"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					gameOptions.SetFloat(FloatOptionNames.CrewLightMod, -1.0f);
					gameOptions.SetFloat(FloatOptionNames.ImpostorLightMod, -1.0f);

					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}

			if(GUILayout.Button("Fullbright"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					gameOptions.SetFloat(FloatOptionNames.CrewLightMod, 1000f);
					gameOptions.SetFloat(FloatOptionNames.ImpostorLightMod, 1000f);

					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Slow Speed"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.1f);

					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}

			if(GUILayout.Button("Super Speed"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					float maxSpeed = Utilities.IsAnticheatPresent() ? 3.0f : 5.0f;

					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, maxSpeed);

					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Freeze (Host)"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.1e-10f);

					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}

			if(GUILayout.Button("Reset to Defaults"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
					GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
				}
			}

			GUILayout.Space(5);
			GUILayout.Label($"Change color to: {selectedColor}");
			selectedColor = Controls.HorizontalColorSlider(selectedColor);

			if(GUILayout.Button("Set Color"))
			{
				target.RpcSetColor((byte)selectedColor);
			}

			GUILayout.Space(5);
			GUILayout.Label($"Change level to: {selectedLevel}");
			selectedLevel = Controls.HorizontalLevelSlider(selectedLevel);

			string levelLabel = typingLevel
				? (string.IsNullOrEmpty(levelInput) ? "Type a level, then Enter..." : levelInput + "_")
				: "Type a level (click)";
			if(GUILayout.Button(levelLabel))
			{
				if(typingLevel) ApplyTypedLevel();
				typingLevel = !typingLevel;
			}
			if(typingLevel) CaptureLevelInput();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Funny Level"))
			{
				typingLevel = false;
				levelInput = "";
				selectedLevel = 69420;
			}

			if(GUILayout.Button("Set Level"))
			{
				// Use what's typed even if Enter wasn't pressed
				if(typingLevel) ApplyTypedLevel();
				typingLevel = false;
				Utilities.SetPlayerLevel(target, selectedLevel);
			}
			GUILayout.EndHorizontal();
		}

		// Builds the typed level from key presses (digits only). Enter applies it; Escape cancels.
		private void CaptureLevelInput()
		{
			MainUI.MarkTyping();
			Event e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
			{
				ApplyTypedLevel();
				typingLevel = false;
				e.Use();
			}
			else if(e.keyCode == KeyCode.Escape)
			{
				levelInput = "";
				typingLevel = false;
				e.Use();
			}
			else if(e.keyCode == KeyCode.Backspace)
			{
				if(levelInput.Length > 0) levelInput = levelInput.Substring(0, levelInput.Length - 1);
				e.Use();
			}
			else if(e.character >= '0' && e.character <= '9' && levelInput.Length < 10)
			{
				levelInput += e.character;
				e.Use();
			}
		}

		private void ApplyTypedLevel()
		{
			if(long.TryParse(levelInput, out long typed)) selectedLevel = Utilities.ClampLevel(typed);
			levelInput = "";
		}

		private void RenderMultiPlayerControls(List<PlayerControl> targets)
		{
			if(targets == null || targets.Count == 0)
			{
				GUILayout.Label("Select a player on the left.\n<color=#888888>(Hold Ctrl to select multiple)</color>");
				return;
			}
			if(targets.Count == 1)
			{
				selectedPlayer = targets[0];
				RenderPlayerControls(targets[0]);
				return;
			}

			bool hasAnticheat = Utilities.IsAnticheatPresent();
			var validTargets = targets.Where(p => p != null && p.Data != null && !p.Data.Disconnected).ToList();

			GUILayout.BeginHorizontal();
			GUILayout.Label($"<b>{targets.Count} Players Selected</b>");
			if(GUILayout.Button("Deselect All", GUILayout.Width(90)))
			{
				selectedPlayerIds.Clear();
				GUILayout.EndHorizontal();
				return;
			}
			GUILayout.EndHorizontal();

			string chips = string.Join(", ", targets.Where(p => p != null && p.Data != null).Select(p => $"<color=\"{GetRoleColor(p.Data.RoleType)}\">{p.Data.PlayerName}</color>"));
			if(wrapLabelStyle == null || wrapLabelSkin != GUI.skin.label.Pointer)
			{
				wrapLabelSkin = GUI.skin.label.Pointer;
				wrapLabelStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
			}
			GUIStyle wrapLabel = wrapLabelStyle;
			GUILayout.Label($"Targets: {chips}", wrapLabel);

			GUILayout.Space(5);
			GUILayout.Label("General Multi-Target Actions:");

			GUILayout.BeginHorizontal();
			if(GUILayout.Button($"Murder Selected ({targets.Count})"))
			{
				foreach(var target in validTargets)
				{
					AttemptMurder(target);
				}
			}

			if(GUILayout.Button("Teleport All to Me"))
			{
				if (AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) { }
				else if(AmongUsClient.Instance.AmHost || !hasAnticheat)
				{
					foreach(var target in validTargets)
					{
						Teleporter.TeleportPlayerTo(target, PlayerControl.LocalPlayer.transform.position);
					}
				}
				else
				{
					Hydra.notifications.Send("Teleport", "Teleporting other players requires Host authority on official servers.");
				}
			}
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			bool allJailed = validTargets.Count > 0 && validTargets.All(t => Hydra.routines.jailVent.targets.Contains(t.GetHashCode()));
			if(GUILayout.Button(allJailed ? "Release All from Jail Vent" : "Jail Vent Selected"))
			{
				if(allJailed)
				{
					foreach(var t in validTargets) Hydra.routines.jailVent.targets.Remove(t.GetHashCode());
				}
				else
				{
					foreach(var t in validTargets) Hydra.routines.jailVent.targets.Add(t.GetHashCode());
				}
				Hydra.routines.jailVent.Enabled = Hydra.routines.jailVent.targets.Count > 0;
			}

			if(GUILayout.Button("Kick Selected"))
			{
				foreach(var target in validTargets)
				{
					Utilities.KickPlayer(target);
				}
			}
			GUILayout.EndHorizontal();
			RenderJailVentSettings();

				bool allImmortal = validTargets.Count > 0 && validTargets.All(t => HydraMenu.modules.self.Immortality.IsImmortal(t.PlayerId));
				if(GUILayout.Button(allImmortal ? $"Make Selected Mortal ({validTargets.Count})" : $"Make Selected Immortal ({validTargets.Count})"))
				{
					foreach(var t in validTargets)
					{
						HydraMenu.modules.self.Immortality.SetImmortal(t, !allImmortal);
					}
				}

			SortedDictionary<int, string> vents = MapAssets.GetVents();
			int ventCount = vents != null && vents.Count > 0 ? vents.Count : (ShipStatus.Instance != null && ShipStatus.Instance.AllVents != null ? ShipStatus.Instance.AllVents.Count : 0);
			string ventName = vents != null && vents.ContainsKey(selectedVent) ? vents[selectedVent] : selectedVent.ToString();
			GUILayout.Label($"Teleport all selected to vent: {ventName}");
			selectedVent = (int)GUILayout.HorizontalSlider(selectedVent, 0, Math.Max(0, ventCount - 1));
			if(GUILayout.Button("Teleport to Vent") && ventCount > 0)
			{
				foreach(var target in validTargets)
				{
					Teleporter.TeleportToVent(target, selectedVent);
				}
			}

			GUILayout.Space(8);
			GUILayout.Label("Host Only Features:" + (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost ? "" : "\n(Using these will get you kicked!)"));

			bool allDisco = validTargets.Count > 0 && validTargets.All(t => Hydra.routines.discoHost.targets.Contains(t.GetHashCode()));
			if(GUILayout.Button(allDisco ? "Disable Disco Mode" : "Enable Disco Mode on Selected"))
			{
				if(allDisco)
				{
					foreach(var t in validTargets) Hydra.routines.discoHost.targets.Remove(t.GetHashCode());
				}
				else
				{
					foreach(var t in validTargets) Hydra.routines.discoHost.targets.Add(t.GetHashCode());
				}
				Hydra.routines.discoHost.Enabled = Hydra.routines.discoHost.targets.Count > 0;
			}

			if(GUILayout.Button("Eject Selected"))
			{
				BatchedMessage batch = new BatchedMessage();
				if(MeetingHud.Instance == null)
				{
					MeetingHud.Instance = UnityEngine.Object.Instantiate<MeetingHud>(HudManager.Instance.MeetingPrefab);
				}

				foreach(var target in validTargets)
				{
					batch.QueueVotingComplete(Array.Empty<MeetingHud.VoterState>(), target.Data, false, false, 0);
				}
				batch.QueueCloseMeeting();
				batch.FinishBatch();
			}

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Flood Tasks"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Assign Tasks", "You must be the host of the lobby in order to use this feature.");
				}
				else
				{
					byte[] taskIds = new byte[255];
					for(byte i = 0; i < 255; i++) taskIds[i] = i;

					foreach(var target in validTargets)
					{
						target.Data.RpcSetTasks(taskIds);
					}
				}
			}

			if(GUILayout.Button("Clear Tasks"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Assign Tasks", "You must be the host of the lobby in order to use this feature.");
				}
				else
				{
					foreach(var target in validTargets)
					{
						target.Data.RpcSetTasks(Array.Empty<byte>());
					}
				}
			}
			GUILayout.EndHorizontal();

			GUILayout.Space(4);
			GUILayout.Label("Host Options Modifier (Selected):");

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Blind"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						gameOptions.SetFloat(FloatOptionNames.CrewLightMod, -1.0f);
						gameOptions.SetFloat(FloatOptionNames.ImpostorLightMod, -1.0f);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}

			if(GUILayout.Button("Fullbright"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						gameOptions.SetFloat(FloatOptionNames.CrewLightMod, 1000f);
						gameOptions.SetFloat(FloatOptionNames.ImpostorLightMod, 1000f);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Slow Speed"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.1f);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}

			if(GUILayout.Button("Super Speed"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					float maxSpeed = Utilities.IsAnticheatPresent() ? 3.0f : 5.0f;
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, maxSpeed);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Freeze"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						gameOptions.SetFloat(FloatOptionNames.PlayerSpeedMod, 0.1e-10f);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}

			if(GUILayout.Button("Reset Options to Defaults"))
			{
				if (GameManager.Instance?.LogicOptions?.currentGameOptions != null)
				{
					foreach(var target in validTargets)
					{
						IGameOptions gameOptions = GameOptions.CreateCloneOptions(GameManager.Instance.LogicOptions.currentGameOptions);
						GameOptions.SendGameOptionsToClient(gameOptions, target.OwnerId);
					}
				}
			}

			GUILayout.Space(4);
			GUILayout.Label($"Change color of all selected to: {selectedColor}");
			selectedColor = Controls.HorizontalColorSlider(selectedColor);

			if(GUILayout.Button("Set Color"))
			{
				foreach(var target in validTargets)
				{
					target.RpcSetColor((byte)selectedColor);
				}
			}
		}

		// Despawns a single player's NetTransform + MyPhysics so their body disappears for everyone, and hides
		// them locally. Host-only; the despawns are broadcast to all clients.
		// Jail Vent settings, shared by the single-player and multi-select views
		private void RenderJailVentSettings()
		{
			var jail = Hydra.routines.jailVent;

			if(Event.current.type == EventType.Layout)
			{
				jailShowRoomPicker = !jail.RandomRoom && jail.GetVentRooms().Count > 0;
				jailShowFastWarning = jail.Delay < 0.2f;
			}

			GUILayout.Label($"Jail Vent Delay: {jail.Delay:F2}s");
			float delay = GUILayout.HorizontalSlider(jail.Delay, JailVentRoutine.MinDelay, JailVentRoutine.MaxDelay);
			jail.Delay = Mathf.Clamp(Mathf.Round(delay * 20f) / 20f, JailVentRoutine.MinDelay, JailVentRoutine.MaxDelay);
			if(jailShowFastWarning)
				GUILayout.Label("<color=#FFC857>Delays this short can get you kicked if more than one player is jailed.</color>");

			List<SystemTypes> rooms = jail.GetVentRooms();
			string roomName = rooms.Count == 0 ? "" : RoomLockRoutine.RoomName(jail.CurrentRoom());

			GUILayout.BeginHorizontal();
			bool random = GUILayout.Toggle(jail.RandomRoom, "Random Room");
			bool selected = GUILayout.Toggle(!jail.RandomRoom, "Selected Room");
			GUILayout.EndHorizontal();
			if(random != jail.RandomRoom) jail.RandomRoom = random;
			else if(selected == jail.RandomRoom) jail.RandomRoom = !selected;

			GUILayout.Label(rooms.Count == 0 ? "Jail Room: <color=#9A9A9A>(available once the game starts)</color>" : $"Jail Room: {roomName}");
			if(jailShowRoomPicker && rooms.Count == 0)
			{
				GUILayout.HorizontalSlider(0, 0, 0);   // keeps the control count the same as on Layout
			}
			else if(jailShowRoomPicker)
			{
				int index = rooms.IndexOf(jail.room);
				if(index < 0)
				{
					index = 0;
					jail.room = rooms[0];
				}
				int newIndex = Mathf.Clamp(Mathf.RoundToInt(GUILayout.HorizontalSlider(index, 0, rooms.Count - 1)), 0, rooms.Count - 1);
				if(newIndex != index) jail.room = rooms[newIndex];
			}
		}

		private static void SetPlayerInvisible(PlayerControl target)
		{
			AmongUsClient instance = AmongUsClient.Instance;
			if(instance == null || !instance.AmHost || target == null) return;

			if(target != PlayerControl.LocalPlayer) target.Visible = false;
			if(target.NetTransform != null) instance.Despawn(target.NetTransform);
			if(target.MyPhysics != null) instance.Despawn(target.MyPhysics);
		}

		private static void AttemptMurder(PlayerControl target)
		{
			if (AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;
			bool hasAnticheat = Utilities.IsAnticheatPresent();

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Murder Player", $"You can only kill players once the game has started.");
				return;
			}

			if(AmongUsClient.Instance.AmHost)
			{
				Hydra.Log.LogInfo($"Attempting to murder {target.Data.PlayerName}, we are the host so we can use the MurderPlayer RPC");
				PlayerControl.LocalPlayer.RpcMurderPlayer(target, true);
				Hydra.notifications.Send("Murder Player", $"Killed {target.Data.PlayerName}.", 5);
				return;
			}

			if(!hasAnticheat)
			{
				Hydra.Log.LogInfo($"Attempting to murder {target.Data.PlayerName}, we are are in a host-authoritative lobby so we can use the MurderPlayer RPC");
				PlayerControl.LocalPlayer.RpcMurderPlayer(target, true);
				Hydra.notifications.Send("Murder Player", $"Killed {target.Data.PlayerName}.", 5);
				return;
			}

			Hydra.Log.LogInfo($"Attempting to kill {target.Data.PlayerName}, we are not the host so we have to use the CheckMurder RPC");

			if(!RoleManager.IsImpostorRole(PlayerControl.LocalPlayer.Data.RoleType))
			{
				Hydra.notifications.Send("Murder Player", "You can only murder players when you are an Impostor, unless you are the host of the lobby.");
				return;
			}

			if(MeetingHud.Instance != null)
			{
				Hydra.notifications.Send("Murder Player", "You can only murder players outside of meetings, unless you are the host of the lobby.");
				return;
			}

			Hydra.notifications.Send("Murder Player", $"Attempted to kill {target.Data.PlayerName}.", 5);
			PlayerControl.LocalPlayer.CmdCheckMurder(target);
		}

		// Telekill: save our spot, flash onto the target, request the kill, then flash home. The SnapTo and
		// kill RPCs go out in order on the same frame, so the host validates the kill while we're standing on
		// the target (passing its distance check). RpcSnapTo is used directly (not Teleporter.TeleportTo) so
		// the snap is always networked even if the "Use SnapTo RPC" teleport option is off - a local-only snap
		// would never move us on the host and the CheckMurder distance check would fail.
		//
		// The flash-back is DEFERRED (see CoTelekillReturn): a same-frame snap-back is overridden by the
		// vanilla kill animation, which snaps the killer onto the victim while it plays. When we're not the
		// host the kill only resolves a few frames later (CmdCheckMurder -> host -> MurderPlayer), so the
		// animation runs after our snap and left us stranded on the target. Returning after the kill lands
		// makes it reliable.
		private static void AttemptTelekill(PlayerControl target)
		{
			if (AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return;
			if (ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Telekill", "This feature can only be used inside of a game.");
				return;
			}
			if (target.Data == null || target.Data.IsDead)
			{
				Hydra.notifications.Send("Telekill", "Target is not alive.");
				return;
			}

			var netTransform = PlayerControl.LocalPlayer.NetTransform;
			if (netTransform == null) return;

			Vector2 origin = PlayerControl.LocalPlayer.transform.position;
			Vector2 targetPos = target.transform.position;

			netTransform.RpcSnapTo(targetPos);
			AttemptMurder(target);

			PlayerControl.LocalPlayer.StartCoroutine(CoTelekillReturn(target, origin).WrapToIl2Cpp());
		}

		private static IEnumerator CoTelekillReturn(PlayerControl target, Vector2 origin)
		{
			// Wait for the target to actually die (host-confirmed), capped so we never hang if the kill is
			// refused.
			float elapsed = 0f;
			while (elapsed < 2f)
			{
				if (target == null || target.Data == null) yield break;
				if (target.Data.IsDead) break;
				elapsed += Time.deltaTime;
				yield return null;
			}

			// Let the kill animation's one-shot reposition apply, then snap home - but only if the kill
			// actually landed, so a refused kill never yanks a still-living player back across the map.
			// Kept short so the telekill snaps back quickly; the wait-for-IsDead above already overlaps the
			// animation, so this only needs to outlast the one-shot reposition. Raise it if the snap-back
			// ever lands too early and strands the killer on the victim.
			yield return new WaitForSeconds(0.2f);

			PlayerControl local = PlayerControl.LocalPlayer;
			if (target != null && target.Data != null && target.Data.IsDead
				&& local != null && local.NetTransform != null && local.Data != null && !local.Data.IsDead)
			{
				local.NetTransform.RpcSnapTo(origin);
			}
		}

		private static void AttemptFrameForKillingAll(PlayerControl target)
		{
			if (AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) return;
			Hydra.Log.LogInfo($"Attempting to frame {target.Data.PlayerName} for killing all players...");

			bool hasAnticheat = Utilities.IsAnticheatPresent();
			if(hasAnticheat && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Framer", "You must be the host of the lobby in order to use this option.");
				return;
			}

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Framer", "The game must have started for this option for this option to work.");
				return;
			}

			if(target != PlayerControl.LocalPlayer)
			{
				Utilities.ShapeshiftPlayer(PlayerControl.LocalPlayer, target, false);
			}

			BatchedMessage batch = new BatchedMessage();
			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == target) continue;

				if(batch.msgCount >= packingLimit)
				{
					batch.FinishBatch();
					batch = new BatchedMessage();
				}

				batch.QueueMurderPlayer(target, player, MurderResultFlags.Succeeded);
			}

			batch.FinishBatch();
			Hydra.notifications.Send("Framer", $"Framed {target.Data.PlayerName} for killing all players!");
		}
	}
}
