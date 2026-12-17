using AmongUs.Data;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HydraMenu.assets;
using HydraMenu.modules;
using HydraMenu.modules.self;
using HydraMenu.network;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	internal class SelfSection : Section
	{
		public SelfSection() : base("Self") { }

		public override void Render()
		{
			if(PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null)
			{
				GUILayout.Label("You are not currently in a game, these options will not work.");
			}
			else
			{
				GUILayout.Label($"Role: {PlayerControl.LocalPlayer.Data.RoleType}");
			}

			ModuleManager.alwaysShowTaskAnimations.Enabled = GUILayout.Toggle(ModuleManager.alwaysShowTaskAnimations.Enabled, "Always Show Task Animations");
			ModuleManager.immortality.Enabled = GUILayout.Toggle(ModuleManager.immortality.Enabled, "Become Immortal");
			ModuleManager.noLadderCooldown.Enabled = GUILayout.Toggle(ModuleManager.noLadderCooldown.Enabled, "No Ladder Cooldown");
			ModuleManager.noZiplineCooldown.Enabled = GUILayout.Toggle(ModuleManager.noZiplineCooldown.Enabled, "No Zipline Cooldown");
			ModuleManager.unlimitedMeetings.Enabled = GUILayout.Toggle(ModuleManager.unlimitedMeetings.Enabled, "Unlimited Meetings");
			ModuleManager.updateStatsFreeplay.Enabled = GUILayout.Toggle(ModuleManager.updateStatsFreeplay.Enabled, "Update Stats in Freeplay");
			ModuleManager.autoRejoinGame.Enabled = GUILayout.Toggle(ModuleManager.autoRejoinGame.Enabled, "Automatically rejoin lobby after game end");

			GUILayout.Space(5);
			GUILayout.Label("Avatar Controls:");
			if(GUILayout.Button("Randomize Avatar"))
			{
				if(AmongUsClient.Instance.AmConnected)
				{
					Utilities.RandomizePlayer(true);

					Hydra.notifications.Send("Player Randomizer", "Your avatar has been randomized for this game.", 5);
				}
				else
				{
					Utilities.RandomizePlayer();

					Hydra.notifications.Send("Player Randomizer", "Your name and avatar has been randomized.", 5);
				}
			}

			if(GUILayout.Button("Randomize Color"))
			{
				PlayerControl.LocalPlayer.CmdCheckColor((byte)Utilities.GetRandomUnusedColor());
			}

			if(GUILayout.Button("Restore Avatar"))
			{
				PlayerControl.LocalPlayer.CmdCheckColor(DataManager.Player.Customization.Color);
				PlayerControl.LocalPlayer.RpcSetHat(DataManager.Player.Customization.Hat);
				PlayerControl.LocalPlayer.RpcSetVisor(DataManager.Player.Customization.Visor);
				PlayerControl.LocalPlayer.RpcSetSkin(DataManager.Player.Customization.Skin);
				PlayerControl.LocalPlayer.RpcSetPet(DataManager.Player.Customization.Pet);
			}

			RenderBlockedBy();
		}

		// ---- Blocked You ------------------------------------------------------------------------------------------
		// Rebuilt only on the Layout event and reused for the rest of the frame, so the number of rows can't change
		// part-way through a frame (IMGUI errors if it does).
		private static readonly List<BlockedBy.Entry> blocked = new List<BlockedBy.Entry>();
		private static readonly List<string> blockedNames = new List<string>();
		private static BlockedBy.State blockedState = BlockedBy.State.NotLoaded;

		private static void RenderBlockedBy()
		{
			if(Event.current != null && Event.current.type == EventType.Layout)
			{
				blockedState = BlockedBy.Get(blocked);
				blockedNames.Clear();
				foreach(BlockedBy.Entry entry in blocked) blockedNames.Add(BlockedBy.NameInLobby(entry));
			}

			GUILayout.Space(5);
			GUILayout.Label(blockedState == BlockedBy.State.Loaded && blocked.Count > 0 ? $"Blocked You: <color=#9A9A9A>({blocked.Count})</color>" : "Blocked You:");

			if(blockedState == BlockedBy.State.Unavailable)
			{
				GUILayout.Label("<color=#9A9A9A>Your account can't use the friends list.</color>");
				return;
			}
			if(blockedState == BlockedBy.State.NotLoaded)
			{
				GUILayout.Label("<color=#9A9A9A>Not loaded yet.</color>");
				return;
			}
			if(blocked.Count == 0)
			{
				GUILayout.Label("<color=#9A9A9A>No one has blocked you.</color>");
				return;
			}

			// Plain menu labels and buttons: friend code over the PUID, with a Copy button for that player
			for(int i = 0; i < blocked.Count; i++)
			{
				BlockedBy.Entry entry = blocked[i];
				string name = i < blockedNames.Count ? blockedNames[i] : null;
				string code = entry.FriendCode.Length > 0 ? entry.FriendCode : "(no friend code)";
				string puid = entry.Puid.Length > 0 ? entry.Puid : "unknown";

				GUILayout.BeginHorizontal();
				GUILayout.BeginVertical();
				GUILayout.Label(name != null ? $"{code}  <color=#9A9A9A>({name}, in this lobby)</color>" : code);
				GUILayout.Label($"<color=#9A9A9A>PUID: {puid}</color>");
				GUILayout.EndVertical();
				GUILayout.FlexibleSpace();
				if(GUILayout.Button("Copy", GUILayout.Width(60 * MainUI.scale)))
				{
					GUIUtility.systemCopyBuffer = $"{entry.FriendCode} {entry.Puid}".Trim();
					Hydra.notifications.Send("Blocked You", $"Copied {code}.", 5);
				}
				GUILayout.EndHorizontal();
			}

			if(GUILayout.Button("Copy All"))
			{
				var text = new System.Text.StringBuilder();
				foreach(BlockedBy.Entry entry in blocked) text.Append(entry.FriendCode).Append(' ').Append(entry.Puid).Append('\n');
				GUIUtility.systemCopyBuffer = text.ToString().TrimEnd();
				Hydra.notifications.Send("Blocked You", $"Copied {blocked.Count} player(s) to the clipboard.", 5);
			}
		}
	}
}
