using HarmonyLib;
using HydraMenu.modules.host;
using System;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	// Host-only dummies: copies of a player that the host spawns and controls. See modules/host/DummySpawner.cs
	// (spawning, and why they have to be copies) and modules/host/DummyMover.cs (movement, shapes, hand patterns).
	internal class DummiesSection : Section
	{
		public DummiesSection() : base("Dummies") { }

		private static bool sourceListOpen = false;
		private static bool targetListOpen = false;

		// Click-to-type boxes (IMGUI's TextField is stripped from the game, so keys are read by hand)
		private static string amountInput = "1";
		private static bool typingAmount = false;
		private static bool typedAmount = false;
		private static bool typingText = false;
		private static bool victimListOpen = false;
		private static int lastRenderFrame;

		public override void Render()
		{
			lastRenderFrame = Time.frameCount;

			// Keep everything inside the panel: without a width cap one long row widens the whole tab and adds a
			// sideways scrollbar (the 24 leaves room for the vertical scrollbar)
			GUILayout.BeginVertical(GUILayout.Width(MainUI.FeaturePaneSize.x - 24));
			RenderContent();
			GUILayout.EndVertical();

			// The text box closes when it isn't on screen (shape or mode changed while typing)
			if(typingText && !TextBoxShown) typingText = false;
			PublishTyping();
		}

		private static void RenderContent()
		{

			if(PlayerControl.LocalPlayer == null)
			{
				GUILayout.Label("Not in a game, these won't work.");
			}
			else if(!AmongUsClient.Instance.AmHost)
			{
				GUILayout.Label("Host only: you are not the host.");
			}

			RenderSpawning();
			GUILayout.Space(5);
			RenderMovement();
			GUILayout.Space(5);
			RenderActions();
			GUILayout.Space(5);
			RenderBuggy();
		}

		private static void RenderSpawning()
		{
			GUILayout.Label("<color=#FFC857>Heads up: dummies will most likely lag your game a bit if you're not careful. Over 40 dummies, their movement has to be split up between them so you don't get kicked, so they move slower. They might also shake on your screen, but they move smoothly for everyone else.</color>");
			GUILayout.Label($"Dummies: {DummySpawner.Count}{(DummySpawner.IsSpawning || DummyOutfits.Running ? "  (working...)" : "")}");

			RenderSourceDropdown();

			GUILayout.BeginHorizontal();
			string amountLabel = typingAmount
				? (string.IsNullOrEmpty(amountInput) ? "Type, then Enter" : amountInput + "_")
				: $"Amount: {Amount()}";
			if(GUILayout.Button(amountLabel))
			{
				typingAmount = !typingAmount;
				typingText = false;
			}

			if(GUILayout.Button(DummySpawner.IsSpawning || DummyOutfits.Running ? "Spawning..." : "Spawn Dummy"))
			{
				typingAmount = false;
				if(DummyMover.autoSpawn && DummyMover.RequiredDummies() >= 0)
				{
					// These modes set the count themselves and would remove the extras again
					Hydra.notifications.Send("Spawn Dummy", "This mode picks the number of dummies itself. Change it with its Dummies slider.", 5);
				}
				else if(DummyOutfits.enabled)
				{
					if(!DummyOutfits.Active)
						Hydra.notifications.Send("Random Looks", "Random looks only work on copies of you. Set \"Copy of\" to you, or turn Random Looks off.", 5);
					else DummyOutfits.SpawnRandom(Amount());
				}
				else
				{
					DummySpawner.SpawnMany(DummySpawner.SpawnSource(), Amount());
				}
			}
			GUILayout.EndHorizontal();
			if(typingAmount) CaptureAmountInput();

			if(GUILayout.Button("Despawn All")) DummySpawner.DespawnAll();

			DummySpawner.discreet = GUILayout.Toggle(DummySpawner.discreet, "Discreet spawning (spawns off the map)");

			bool randomLooks = GUILayout.Toggle(DummyOutfits.enabled, "Random Looks");
			if(randomLooks != DummyOutfits.enabled)
			{
				DummyOutfits.enabled = randomLooks;
				// Like changing "Copy of": a mode that keeps its own set of dummies gets them replaced
				if(DummyOutfits.Active && DummyMover.ManagesDummyCount) DummySpawner.RespawnAll();
			}
			if(DummyOutfits.enabled)
			{
				GUILayout.Label($"Wait per dummy: {DummyOutfits.wearTime * 1000f:0} ms");
				DummyOutfits.wearTime = Mathf.Round(GUILayout.HorizontalSlider(DummyOutfits.wearTime, 0f, 0.25f) * 200f) / 200f;
			}
		}

		private static void RenderMovement()
		{
			GUILayout.Label("Movement:");

			GUILayout.BeginHorizontal();
			ModeButton(DummyMover.Mode.Off, "Off");
			ModeButton(DummyMover.Mode.Wander, "Wander");
			ModeButton(DummyMover.Mode.Follow, "Follow");
			ModeButton(DummyMover.Mode.CopyMovement, "Copy");
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			ModeButton(DummyMover.Mode.Formation, "Formation");
			ModeButton(DummyMover.Mode.Pattern, "Pattern");
			ModeButton(DummyMover.Mode.SurroundAll, "Surround All");
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			ModeButton(DummyMover.Mode.Swarm, "Swarm");
			ModeButton(DummyMover.Mode.Chase, "Chase");
			ModeButton(DummyMover.Mode.Tasks, "Do Tasks");
			ModeButton(DummyMover.Mode.Control, "Control");
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Gather (walk)")) StartOneShot(DummyMover.Mode.Gather);
			if(GUILayout.Button("Bring (instant)")) StartOneShot(DummyMover.Mode.Bring);
			if(GUILayout.Button("Vent")) StartOneShot(DummyMover.Mode.VentSync);
			GUILayout.EndHorizontal();

			if(DummyMover.mode == DummyMover.Mode.Gather) GUILayout.Label("<color=#9A9A9A>Gathering...</color>");
			if(DummyMover.mode == DummyMover.Mode.Bring) GUILayout.Label("<color=#9A9A9A>Bringing...</color>");
			if(DummyMover.mode == DummyMover.Mode.VentSync) GUILayout.Label("<color=#9A9A9A>Venting...</color>");
			if(DummyMover.ErrandRunning) GUILayout.Label($"<color=#9A9A9A>{DummyMover.ErrandStatus}</color>");
			if(DummyMover.mode == DummyMover.Mode.Tasks && ShipStatus.Instance == null) GUILayout.Label("<color=#9A9A9A>No tasks in the lobby: wandering until a game starts</color>");

			// Wander and Surround All don't use a target
			DummyMover.Mode mode = DummyMover.mode;
			if(mode != DummyMover.Mode.Wander && mode != DummyMover.Mode.SurroundAll && mode != DummyMover.Mode.Tasks && mode != DummyMover.Mode.VentSync && mode != DummyMover.Mode.Control && mode != DummyMover.Mode.Errand)
			{
				PlayerDropdown("Target", DummyMover.ResolveTarget(), ref targetListOpen, picked => DummyMover.target = picked);
			}

			if(mode == DummyMover.Mode.Formation) RenderFormation();
			if(mode == DummyMover.Mode.Pattern) RenderPattern();
			if(mode == DummyMover.Mode.SurroundAll) RenderSurround();
			if(mode == DummyMover.Mode.Follow)
			{
				bool leader = GUILayout.Toggle(DummyMover.followLeader, "Delay Follow");
				// Switching restarts Follow, so everyone lines up behind you again first
				if(leader != DummyMover.followLeader)
				{
					DummyMover.followLeader = leader;
					DummyMover.mode = DummyMover.Mode.Follow;
				}
				if(DummyMover.followLeader) DummyMover.leaderDelay = FloatSlider("Delay (s)", DummyMover.leaderDelay, 0.1f, 1.5f);
			}
			if(mode == DummyMover.Mode.Control) RenderControl();
			if(mode == DummyMover.Mode.Swarm) DummyMover.swarmSpread = FloatSlider("Spread", DummyMover.swarmSpread, 0.5f, 4f);
			if(mode == DummyMover.Mode.Chase) DummyMover.chaseDistance = FloatSlider("Stop at", DummyMover.chaseDistance, 0.3f, 3f);
		}

		private static void RenderControl()
		{
			GUILayout.Label("<color=#9A9A9A>Your movement keys walk the dummy; you stay where you are. Pick Off to stop.</color>");
			DummyMover.controlAll = GUILayout.Toggle(DummyMover.controlAll, "All dummies at once");
			if(DummyMover.controlAll) return;

			DummyPicker();
		}

		// "< Dummy 2 of 5 (Name) >": the picked dummy, shared by Control and the actions below
		private static void DummyPicker()
		{
			int count = DummySpawner.Count;
			PlayerControl picked = DummyMover.ControlledDummy();
			GUILayout.BeginHorizontal();
			if(GUILayout.Button("<", GUILayout.Width(28 * MainUI.scale))) DummyMover.controlIndex--;
			string hiddenNote = picked != null && DummySpawner.IsHidden(picked) ? ", hidden" : "";
			GUILayout.Label(picked == null ? "No dummies" : $"Dummy {DummyMover.controlIndex + 1} of {count}  ({NameText.Safe(picked.Data?.PlayerName)}{hiddenNote})");
			if(GUILayout.Button(">", GUILayout.Width(28 * MainUI.scale))) DummyMover.controlIndex++;
			GUILayout.EndHorizontal();
		}

		// Vanish/appear for the picked dummy or all of them (modules/host/DummyActions.cs); the rest is in RenderBuggy
		private static void RenderActions()
		{
			GUILayout.Label("Actions:");
			DummyActions.all = GUILayout.Toggle(DummyActions.all, "All dummies (walking actions send the nearest one)");
			if(!DummyActions.all) DummyPicker();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Vanish")) DummyActions.Vanish(true);
			if(GUILayout.Button("Appear")) DummyActions.Vanish(false);
			GUILayout.EndHorizontal();

		}

		// Actions that work, but either break the game for other players or are just buggy
		private static void RenderBuggy()
		{
			GUILayout.Label("Buggy Dummy:");
			// Kept to one line: a wrapped label re-wraps while the menu is dragged and twitches
			GUILayout.Label("<color=#FF8A65>Warning: these either break the game or are just buggy.</color>");

			// No-Body Kill: a copy of a random other player appears on the victim, kills them and is despawned
			PlayerControl victim = DummyActions.killTarget;
			if(victim != null && (victim.Data == null || victim.Data.Disconnected)) DummyActions.killTarget = victim = null;
			GUILayout.BeginHorizontal();
			if(GUILayout.Button($"Victim: {(victim == null ? "none" : NameText.Safe(victim.Data.PlayerName))}  {(victimListOpen ? "(close)" : "(pick)")}")) victimListOpen = !victimListOpen;
			if(GUILayout.Button(DummyActions.KillRunning ? "Killing..." : "No-Body Kill", GUILayout.ExpandWidth(false))) DummyActions.Kill();
			GUILayout.EndHorizontal();
			if(victimListOpen)
			{
				foreach(PlayerControl player in DummySpawner.RealPlayers())
				{
					if(player.Data.IsDead) continue;
					string name = player == PlayerControl.LocalPlayer ? $"{NameText.Safe(player.Data.PlayerName)} (you)" : NameText.Safe(player.Data.PlayerName);
					if(GUILayout.Button(name))
					{
						DummyActions.killTarget = player;
						victimListOpen = false;
					}
				}
			}
			GUILayout.Label("<color=#9A9A9A>Kills the player and leaves no body.</color>");

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Report Nearest Body")) DummyActions.ReportBody();
			if(GUILayout.Button("Call Meeting")) DummyActions.CallMeeting();
			GUILayout.EndHorizontal();
			GUILayout.Label("<color=#9A9A9A>Walks there first. Breaks the meeting screen.</color>");
		}

		private static void RenderSurround()
		{
			DummyMover.surroundPerPlayer = IntSlider("Per player", DummyMover.surroundPerPlayer, 1, 10);
			GUILayout.Label($"<color=#9A9A9A>{DummyMover.SurroundPlayers().Count} players, {DummyMover.SurroundPlayers().Count * DummyMover.surroundPerPlayer} dummies</color>");
		}

		// "Copy of": a player, or Mix (each new dummy copies the next player in the lobby)
		private static void RenderSourceDropdown()
		{
			PlayerControl source = DummySpawner.spawnSource;
			if(source == null || source.Data == null || source.Data.Disconnected) source = null;
			string current = DummySpawner.spawnMix ? "Everyone" : (source == null ? "You" : NameText.Safe(source.Data.PlayerName));
			if(GUILayout.Button($"Copy of: {current}  {(sourceListOpen ? "(close)" : "(change)")}")) sourceListOpen = !sourceListOpen;
			if(!sourceListOpen) return;

			// Picking someone else only changes who the next dummies copy. The exception is a mode that keeps its own
			// set of dummies (Formation, Pattern, Surround All): those are turned into copies of the new pick.
			if(GUILayout.Button("Everyone"))
			{
				bool changed = !DummySpawner.spawnMix;
				DummySpawner.spawnMix = true;
				sourceListOpen = false;
				if(changed && DummyMover.ManagesDummyCount) DummySpawner.RespawnAll();
			}

			foreach(PlayerControl player in DummySpawner.RealPlayers())
			{
				string name = player == PlayerControl.LocalPlayer ? $"{NameText.Safe(player.Data.PlayerName)} (you)" : NameText.Safe(player.Data.PlayerName);
				if(GUILayout.Button(name))
				{
					PlayerControl pick = player == PlayerControl.LocalPlayer ? null : player;
					bool changed = DummySpawner.spawnMix || DummySpawner.spawnSource != pick;
					DummySpawner.spawnMix = false;
					DummySpawner.spawnSource = pick;
					sourceListOpen = false;
					if(changed && DummyMover.ManagesDummyCount) DummySpawner.RespawnAll();
				}
			}
		}

		private static void RenderFormation()
		{
			GUILayout.BeginHorizontal();
			for(int i = 0; i < DummyShapes.ShapeNames.Length; i++)
			{
				// Three to a row, so they fit the panel
				if(i > 0 && i % 3 == 0)
				{
					GUILayout.EndHorizontal();
					GUILayout.BeginHorizontal();
				}

				bool active = (int)DummyMover.shape == i;
				if(GUILayout.Toggle(active, DummyShapes.ShapeNames[i]) && !active)
				{
					DummyMover.shape = (DummyShapes.Shape)i;
				}
			}
			GUILayout.EndHorizontal();

			if(DummyMover.shape == DummyShapes.Shape.Text)
			{
				string textLabel = typingText
					? (DummyMover.formationText.Length == 0 ? "Type, then Enter" : DummyMover.formationText + "_")
					: $"Text: {DummyMover.formationText}";
				if(GUILayout.Button(textLabel))
				{
					typingText = !typingText;
					typingAmount = false;
				}
				if(typingText) CaptureTextInput();
				GUILayout.Label($"<color=#9A9A9A>A-Z 0-9 space ! ? . -  (max {DummyMover.MaxTextLength})</color>");

				bool scroll = GUILayout.Toggle(DummyMover.textScroll, "Scroll");
				if(scroll != DummyMover.textScroll)
				{
					DummyMover.textScroll = scroll;
					// Back to a still text: only as much as it can spell at once
					if(!scroll && DummyMover.formationText.Length > 12) DummyMover.formationText = DummyMover.formationText.Substring(0, 12);
				}
				if(DummyMover.textScroll)
				{
					DummyMover.scrollWidth = IntSlider("Width", DummyMover.scrollWidth, 8, 40);
					DummyMover.scrollSpeed = FloatSlider("Scroll speed", DummyMover.scrollSpeed, 1f, 12f);
					GUILayout.Label($"<color=#9A9A9A>{DummyMover.FormationSpotCount()} dummies</color>");
				}
			}
			else if(DummyMover.shape == DummyShapes.Shape.Custom)
			{
				RenderCustomShape();
			}
			else if(DummyMover.shape == DummyShapes.Shape.Grid)
			{
				// The dummy count follows the size
				DummyMover.gridColumns = IntSlider("Columns", DummyMover.gridColumns, 1, 12);
				DummyMover.gridRows = IntSlider("Rows", DummyMover.gridRows, 1, 12);
				GUILayout.Label($"<color=#9A9A9A>{DummyMover.gridColumns * DummyMover.gridRows} dummies</color>");
			}
			else
			{
				DummyMover.formationCount = IntSlider("Dummies", DummyMover.formationCount, 3, 80);
			}

			DummyMover.formationSpacing = FloatSlider("Spacing", DummyMover.formationSpacing, 0.3f, 4f);
			if(DummyMover.shape == DummyShapes.Shape.Grid || DummyMover.shape == DummyShapes.Shape.Line)
			{
				DummyMover.formationRotation = Mathf.Round(FloatSlider("Rotation", DummyMover.formationRotation, 0f, 180f));
			}
			DummyMover.formationSpin = FloatSlider("Spin", DummyMover.formationSpin, 0f, 3f);
			GUILayout.BeginHorizontal();
			if(GUILayout.Toggle(DummyMover.formationClockwise, "Clockwise") && !DummyMover.formationClockwise) DummyMover.formationClockwise = true;
			if(GUILayout.Toggle(!DummyMover.formationClockwise, "Counter-clockwise") && DummyMover.formationClockwise) DummyMover.formationClockwise = false;
			GUILayout.EndHorizontal();
			DummyMover.formationPulse = GUILayout.Toggle(DummyMover.formationPulse, "Pulse");
		}

		// Shapes drawn in JSON files (modules/host/DummyCustomShapes.cs)
		private static void RenderCustomShape()
		{
			GUILayout.BeginHorizontal();
			if(GUILayout.Button("<", GUILayout.Width(28 * MainUI.scale))) DummyCustomShapes.Cycle(-1);
			GUILayout.Label(DummyCustomShapes.Count == 0 ? "No shapes yet: make a template" : $"{DummyCustomShapes.SelectedName}  ({DummyCustomShapes.SelectedCells} dummies)");
			if(GUILayout.Button(">", GUILayout.Width(28 * MainUI.scale))) DummyCustomShapes.Cycle(1);
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("New Template"))
			{
				string path = DummyCustomShapes.CreateTemplate();
				DummyCustomShapes.Reload();
				Hydra.notifications.Send("Custom Shapes", $"Made {System.IO.Path.GetFileName(path)}. Put X where dummies go, save, then press Reload.", 6);
				try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
			}
			if(GUILayout.Button("Reload"))
			{
				DummyCustomShapes.Reload();
				Hydra.notifications.Send("Custom Shapes", $"Loaded {DummyCustomShapes.Count} shape{(DummyCustomShapes.Count == 1 ? "" : "s")}.", 4);
			}
			if(GUILayout.Button("Open Folder"))
			{
				System.IO.Directory.CreateDirectory(DummyCustomShapes.FolderPath);
				try { System.Diagnostics.Process.Start("explorer.exe", $"\"{DummyCustomShapes.FolderPath}\""); } catch { }
			}
			GUILayout.EndHorizontal();

			if(!string.IsNullOrEmpty(DummyCustomShapes.LastError)) GUILayout.Label($"<color=#FF7070>{DummyCustomShapes.LastError}</color>");
		}

		private static void RenderPattern()
		{
			GUILayout.BeginHorizontal();
			if(GUILayout.Button("<", GUILayout.Width(28 * MainUI.scale))) DummyMover.pattern = (DummyMover.pattern + DummyHands.PatternNames.Length - 1) % DummyHands.PatternNames.Length;
			GUILayout.Label($"Pattern: {DummyHands.PatternNames[DummyMover.pattern]}");
			if(GUILayout.Button(">", GUILayout.Width(28 * MainUI.scale))) DummyMover.pattern = (DummyMover.pattern + 1) % DummyHands.PatternNames.Length;
			GUILayout.EndHorizontal();

			DummyMover.patternCount = IntSlider("Dummies", DummyMover.patternCount, 1, 20);
			DummyMover.patternSpeed = FloatSlider("Speed", DummyMover.patternSpeed, 0.2f, 3f);
			DummyMover.patternSize = FloatSlider("Size", DummyMover.patternSize, 0.5f, 4f);
			DummyMover.patternCycle = GUILayout.Toggle(DummyMover.patternCycle, "Cycle through patterns");
			if(DummyMover.patternCycle) DummyMover.patternCycleSeconds = FloatSlider("Every (s)", DummyMover.patternCycleSeconds, 2f, 20f);
		}

		private static void StartOneShot(DummyMover.Mode oneShot)
		{
			if(!CanUse()) return;
			if(DummySpawner.Count == 0)
			{
				Hydra.notifications.Send("Dummies", "There are no dummies to move. Spawn some first.", 5);
				return;
			}
			DummyMover.bringInHidden = true;
			DummyMover.mode = oneShot;
		}

		private static void ModeButton(DummyMover.Mode mode, string label)
		{
			bool isActive = DummyMover.mode == mode;
			if(GUILayout.Toggle(isActive, label) && !isActive)
			{
				if(mode != DummyMover.Mode.Off && !CanUse()) return;
				// Picking a mode brings any hidden (discreetly spawned) dummies in
				DummyMover.bringInHidden = mode != DummyMover.Mode.Off;
				DummyMover.mode = mode;
				// A mode that keeps its own set of dummies uses copies of whoever "Copy of" is set to
				if(DummyMover.ManagesDummyCount) DummySpawner.RespawnOthers();
			}
		}

		private static bool CanUse()
		{
			if(AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost) return true;

			Hydra.notifications.Send("Dummies", "This feature can only be used if you are the host of the lobby.");
			return false;
		}

		// A button showing the current pick; clicking it lists every real player in the lobby (dummies are copies,
		// so they're left out)
		private static void PlayerDropdown(string label, PlayerControl current, ref bool open, Action<PlayerControl> pick)
		{
			string currentName = current == null || current == PlayerControl.LocalPlayer ? "You" : NameText.Safe(current.Data?.PlayerName ?? "You");
			if(GUILayout.Button($"{label}: {currentName}  {(open ? "(close)" : "(change)")}")) open = !open;
			if(!open) return;

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected || DummySpawner.IsDummy(player)) continue;

				string name = player == PlayerControl.LocalPlayer ? $"{NameText.Safe(player.Data.PlayerName)} (you)" : NameText.Safe(player.Data.PlayerName);
				if(GUILayout.Button(name))
				{
					pick(player == PlayerControl.LocalPlayer ? null : player);
					open = false;
				}
			}
		}

		private static int IntSlider(string label, int value, int min, int max)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label($"{label}: {value}", GUILayout.Width(110 * MainUI.fontRoom * MainUI.scale));
			value = Mathf.RoundToInt(GUILayout.HorizontalSlider(value, min, max));
			GUILayout.EndHorizontal();
			return value;
		}

		private static float FloatSlider(string label, float value, float min, float max)
		{
			GUILayout.BeginHorizontal();
			GUILayout.Label($"{label}: {value:0.00}", GUILayout.Width(110 * MainUI.fontRoom * MainUI.scale));
			value = GUILayout.HorizontalSlider(value, min, max);
			GUILayout.EndHorizontal();
			return value;
		}

		private static int Amount()
		{
			return int.TryParse(amountInput, out int amount) && amount > 0 ? amount : 1;
		}

		private static void CaptureAmountInput()
		{
			Event e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)
			{
				if(string.IsNullOrEmpty(amountInput)) amountInput = "1";
				typingAmount = false;
				e.Use();
				return;
			}

			if(e.keyCode == KeyCode.Backspace)
			{
				if(!string.IsNullOrEmpty(amountInput)) amountInput = amountInput.Substring(0, amountInput.Length - 1);
				e.Use();
				return;
			}

			char c = e.character;
			// Digits only, up to 9999
			if(c >= '0' && c <= '9' && amountInput.Length < 4)
			{
				// Typing replaces the default "1" instead of appending to it
				if(amountInput == "1" && !typedAmount) amountInput = "";
				typedAmount = true;
				amountInput += c;
				e.Use();
			}
		}

		private static void CaptureTextInput()
		{
			Event e = Event.current;
			if(e == null || e.type != EventType.KeyDown) return;

			if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)
			{
				typingText = false;
				e.Use();
				return;
			}

			string text = DummyMover.formationText;
			if(e.keyCode == KeyCode.Backspace)
			{
				if(text.Length > 0) DummyMover.formationText = text.Substring(0, text.Length - 1);
				e.Use();
				return;
			}

			char c = e.character;
			if(c != '\0' && text.Length < DummyMover.MaxTextLength && DummyShapes.IsSupportedCharacter(c))
			{
				DummyMover.formationText = text + char.ToUpperInvariant(c);
				e.Use();
			}
		}

		// Only counts while the tab is actually on screen, so closing the menu mid-typing can't leave keys switched off
		public static bool IsTypingText
		{
			get { return typingText && TextBoxShown && Time.frameCount - lastRenderFrame <= 2; }
		}

		// Formation text, a Chat or AI message or a friend code being typed: the game's keys (and other menus' hotkeys) pause
		public static bool IsTypingAny
		{
			get { return IsTypingText || ChatSection.IsTyping || WhitelistView.IsTyping || AiSection.IsTyping; }
		}

		private static bool TextBoxShown
		{
			get { return DummyMover.mode == DummyMover.Mode.Formation && DummyMover.shape == DummyShapes.Shape.Text; }
		}

		private static bool publishedTyping = false;

		// Shared with MalumMenuPlus and the scripting add-on. We only ever clear it after setting it ourselves.
		public static void PublishTyping()
		{
			bool typing = IsTypingAny;
			if(typing == publishedTyping) return;
			publishedTyping = typing;
			try { AppDomain.CurrentDomain.SetData("HydralumTextInputActive", typing); } catch { }
		}

		// Leaving the lobby: never leave everyone's keys switched off
		public static void StopTyping()
		{
			typingText = false;
			typingAmount = false;
			ChatSection.StopTyping();
			WhitelistView.StopTyping();
			AiSection.StopTyping();
			PublishTyping();
		}

		// While typing formation text, the game's keyboard controls are paused (so "w" doesn't walk you up) and the
		// shared typing flag tells HydraMenu, MalumMenuPlus and the scripting add-on to keep their hotkeys quiet
		[HarmonyPatch(typeof(KeyboardJoystick), nameof(KeyboardJoystick.Update))]
		private static class PauseGameKeysWhileTyping
		{
			private static bool Prefix(KeyboardJoystick __instance)
			{
				// Also runs while the menu is closed, so a stale "typing" gets cleared here
				PublishTyping();

				if(!IsTypingAny) return true;
				__instance.del = Vector2.zero;
				return false;
			}

			// Control: the keys walk the dummy instead of us
			private static void Postfix(KeyboardJoystick __instance)
			{
				if(!DummyMover.Controlling)
				{
					DummyMover.controlInput = Vector2.zero;
					return;
				}

				DummyMover.controlInput = __instance.del;
				__instance.del = Vector2.zero;
			}
		}
	}
}
