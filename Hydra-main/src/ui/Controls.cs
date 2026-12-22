using AmongUs.GameOptions;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace HydraMenu.ui
{
	internal class Controls
	{
		// The RoleTypes enum has some weird gaps, everything from Crewmate (0) to Tracker (10) is normal, but then Detective is 12 and Viper is 18
		// https://www.innersloth.com/2026-roadmap-part-1/
		// The Among Us 2026 roadmap does state that there are currently 15 prototype roles in the works,
		// could these gaps be attributed to roles that have not been added to the retail version of the game?
		public static readonly List<RoleTypes> RolesList = new List<RoleTypes>()
		{
			RoleTypes.Crewmate,
			RoleTypes.Scientist,
			RoleTypes.Engineer,
			RoleTypes.Noisemaker,
			RoleTypes.Tracker,
			RoleTypes.Detective,
			RoleTypes.Judge,
			RoleTypes.Impostor,
			RoleTypes.Shapeshifter,
			RoleTypes.Phantom,
			RoleTypes.Viper,
			RoleTypes.CrewmateGhost,
			RoleTypes.GuardianAngel,
			(RoleTypes)21, // SpiritGuide (aka Influencer) - crewmate ghost role added in the 2026-09 update; not named in the pinned GameLibs yet
			RoleTypes.ImpostorGhost
		};

		public enum PlayerColors
		{
			Red,
			Blue,
			Green,
			Pink,
			Orange,
			Yellow,
			Black,
			White,
			Purple,
			Brown,
			Cyan,
			Lime,
			Maroon,
			Rose,
			Banana,
			Gray,
			Tan,
			Coral,
			Fortegreen
		}

		public static RoleTypes HorizontalRoleSlider(RoleTypes currentRole)
		{
			int currentValue = RolesList.IndexOf(currentRole);

			byte newValue = (byte)GUILayout.HorizontalSlider(currentValue, 0, RolesList.Count - 1);

			return RolesList[newValue];
		}

		public static PlayerColors HorizontalColorSlider(PlayerColors currentColor)
		{
			return (PlayerColors)GUILayout.HorizontalSlider((int)currentColor, 0, Palette.ColorNames.Length);
		}

		// A 1-200 slider for a level that can also be higher (typed in). The value is only replaced when the slider is
		// moved: passing a big level through the slider's float would round it.
		public static uint HorizontalLevelSlider(uint level)
		{
			float current = level;
			float moved = GUILayout.HorizontalSlider(current, 1, 200);
			return moved == current ? level : (uint)Mathf.Clamp(moved, 1, 200);
		}

		public static int HorizontalVentSlider(SortedDictionary<int, string> vents, int currentVent)
		{
			// Reset current vent if it is out ouf bounds
			int firstKey = vents.Keys.First();
			if(currentVent < firstKey || currentVent >= vents.Count) currentVent = firstKey;

			return (int)GUILayout.HorizontalSlider(currentVent, firstKey, vents.Count - 1);
		}

		// A button that looks like a ticked toggle. Made once per skin (a new style every call, every frame, made a
		// lot of throwaway memory while the menu was open).
		private static GUIStyle _toggleOn;
		private static System.IntPtr _toggleOnSkin;

		private static GUIStyle ToggleOnLook()
		{
			GUIStyle skinToggle = GUI.skin.toggle;
			if(_toggleOn == null || _toggleOnSkin != skinToggle.Pointer)
			{
				_toggleOnSkin = skinToggle.Pointer;
				_toggleOn = new GUIStyle(skinToggle);
				_toggleOn.normal = _toggleOn.onNormal;
				_toggleOn.active = _toggleOn.onActive;
				_toggleOn.hover = _toggleOn.onHover;
			}
			return _toggleOn;
		}

		public static bool PlayerSpecificToggle(string label, PlayerControl selectedPlayer, ref PlayerControl currentPlayer)
		{
			GUIStyle toggle;
			// We do not want the toggle to appear as enabled if selectedPlayer and currentPlayer are both null
			bool isCurrentSelection = selectedPlayer != null && selectedPlayer == currentPlayer;

			toggle = isCurrentSelection ? ToggleOnLook() : GUI.skin.toggle;

			// The GUILayout::Toggle function always returns the current state of the toggle
			// It is possible to determine when the toggle is changed, however it requires messy hacks involving getters and setters
			// Using a GUILayout.Button disguised as a toggle that triggers only when the button is pressed is more practical here
			if(GUILayout.Button(label, toggle))
			{
				currentPlayer = isCurrentSelection ? null : selectedPlayer;
			}

			// If current player is not null, then the module (or routine) should be enabled
			return currentPlayer != null;
		}

		public static bool PlayerSpecificToggle(string label, PlayerControl selectedPlayer, HashSet<int> currentPlayers)
		{
			GUIStyle toggle;
			bool isSelected = selectedPlayer != null && currentPlayers.Contains(selectedPlayer.GetHashCode());

			toggle = isSelected ? ToggleOnLook() : GUI.skin.toggle;

			// The GUILayout::Toggle function always returns the current state of the toggle
			// It is possible to determine when the toggle is changed, however it requires messy hacks involving getters and setters
			// Using a GUILayout.Button disguised as a toggle that triggers only when the button is pressed is more practical here
			if(GUILayout.Button(label, toggle) && selectedPlayer != null)
			{
				if(!isSelected)
				{
					currentPlayers.Add(selectedPlayer.GetHashCode());
				}
				else
				{
					currentPlayers.Remove(selectedPlayer.GetHashCode());
				}
			}

			return currentPlayers.Count != 0;
		}

		public static bool GlobalPlayerSpecificToggle(string label, HashSet<int> currentPlayers)
		{
			GUIStyle toggle;
			bool enabled = currentPlayers.Count != 0;

			toggle = enabled ? ToggleOnLook() : GUI.skin.toggle;

			if(GUILayout.Button(label, toggle))
			{
				if(!enabled)
				{
					currentPlayers.Add(int.MaxValue);
				}
				else
				{
					currentPlayers.Clear();
				}
			}

			return currentPlayers.Count != 0;
		}

		public static void DrawCrewmateColorBox(Rect rect, NetworkedPlayerInfo player)
		{
			string colorName = Utilities.GetPlayerColor(player);
			GUI.Box(rect, "", Styles.CreateCrewmateColorBox(colorName, colorName != "Fortegreen" ? player.Color : Color.black));
		}

		public static void DrawButtonCell<TKey, TValue>(Dictionary<TKey, TValue> buttons, Action<TValue> action, int columnsPerRow)
		{
			int currentColumn = 0;

			foreach(var (key, value) in buttons)
			{
				if(currentColumn == 0)
				{
					GUILayout.BeginHorizontal();
				}

				if(GUILayout.Button(key.ToString()))
				{
					action(value);
				}

				currentColumn++;
				if(currentColumn == columnsPerRow)
				{
					GUILayout.EndHorizontal();
					currentColumn = 0;
				}
			}

			// If the amount of buttons does not divide into the amount of columns per row then we won't be ending the horizontal layout
			// so we check if we need to end it here
			if(currentColumn != 0)
			{
				GUILayout.EndHorizontal();
			}
		}

		// ---- Player picker -------------------------------------------------------------------------------------
		// A grid of player name buttons, three to a row, picked ones tinted with the theme colour.

		private const int PickerPerRow = 3;

		public static float PickerButtonWidth
		{
			get { return (MainUI.FeaturePaneSize.x - 40) / PickerPerRow - 4; }
		}

		public static bool PickerButton(string label, bool isSelected, float tint)
		{
			Color defaultBg = GUI.backgroundColor;
			if(isSelected) UIHelpers.ApplyUIColor(tint);
			bool pressed = GUILayout.Button(label, GUILayout.Width(PickerButtonWidth));
			GUI.backgroundColor = defaultBg;
			return pressed;
		}

		public static bool CtrlHeld()
		{
			return (Event.current != null && Event.current.control) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
		}

		// Pick several players: click picks just that one (click them again to unpick), Ctrl+click adds or removes.
		// implicitId: shown as picked while nothing is picked (e.g. you), or -1 for none.
		public static void PlayerPicker(HashSet<byte> selected, int implicitId = -1)
		{
			// Read before any button: once a button takes the click, Ctrl no longer shows on the event
			bool ctrl = CtrlHeld();
			bool useImplicit = selected.Count == 0 && implicitId >= 0;
			PickerGrid(player => selected.Contains(player.PlayerId) || (useImplicit && player.PlayerId == implicitId), player =>
			{
				byte id = player.PlayerId;
				bool isSelected = selected.Contains(id) || (useImplicit && id == implicitId);
				if(ctrl)
				{
					if(useImplicit) selected.Add((byte)implicitId);
					if(!selected.Remove(id)) selected.Add(id);
				}
				else
				{
					bool onlyThisOne = isSelected && (useImplicit || selected.Count == 1);
					selected.Clear();
					if(!onlyThisOne) selected.Add(id);
				}
			});
		}

		// Pick one player. Returns the picked player id (or `current` if nothing was clicked).
		public static int PlayerPickerSingle(int current)
		{
			int result = current;
			PickerGrid(player => player.PlayerId == current, player => result = player.PlayerId);
			return result;
		}

		private static void PickerGrid(Func<PlayerControl, bool> isSelected, Action<PlayerControl> onClick)
		{
			if(PlayerControl.AllPlayerControls == null) return;

			int inRow = 0;
			bool any = false;
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected) continue;
				any = true;

				if(inRow == 0) GUILayout.BeginHorizontal();
				if(PickerButton(NameText.Safe(player.Data.PlayerName), isSelected(player), player.PlayerId * 35f)) onClick(player);
				if(++inRow == PickerPerRow)
				{
					GUILayout.EndHorizontal();
					inRow = 0;
				}
			}
			if(inRow > 0) GUILayout.EndHorizontal();

			if(!any) GUILayout.Label("<color=#9A9A9A>No players yet.</color>");
		}
	}
}