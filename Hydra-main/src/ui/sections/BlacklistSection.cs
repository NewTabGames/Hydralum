using HydraMenu.anticheat;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace HydraMenu.ui.sections
{
	internal class BlacklistSection : Section
	{
		public BlacklistSection() : base("Blacklist") { }

		private static string StripTags(string s) => string.IsNullOrEmpty(s) ? "" : Regex.Replace(s, "<.*?>", string.Empty);

		// Which list is shown. The lists used to stack (long scroll); now only one shows at a time.
		private enum View { Online, Flagged, Whitelist }
		private View view = View.Online;
		private static GUIStyle _badgeStyle;

		public override void Render()
		{
			var players = PlayerControl.AllPlayerControls;
			var entries = Blacklist.Entries;

			int onlineCount = 0;
			if (players != null)
			{
				for (int i = 0; i < players.Count; i++)
				{
					var pc = players[i];
					// Exclude yourself - you can't flag yourself, so don't count/list your own row.
					if (pc != null && pc.Data != null && !pc.Data.Disconnected && pc != PlayerControl.LocalPlayer) onlineCount++;
				}
			}

			// Title + Auto-Flag on one row.
			GUILayout.BeginHorizontal();
			GUILayout.Label("<b>Blacklist</b>");
			GUILayout.FlexibleSpace();
			bool auto = GUILayout.Toggle(Blacklist.AutoDetect, "Auto-Flag");
			if (auto != Blacklist.AutoDetect)
			{
				Blacklist.AutoDetect = auto;
				Blacklist.Save();
			}
			GUILayout.EndHorizontal();

			// Modded servers (and their custom RPCs/features) can trip the detectors, so suggest turning
			// Auto-Flag off when playing modded to avoid false flags.
			GUILayout.Label("<size=10><color=#888888>Tip: turn Auto-Flag off if you're playing on a modded server.</color></size>");

			// What the anticheat auto-flags (blacklists) players for.
			Anticheat.CheckSpoofedPlatforms = GUILayout.Toggle(Anticheat.CheckSpoofedPlatforms, "Flag Spoofed Platform Data");
			Anticheat.CheckIllegalCosmetics = GUILayout.Toggle(Anticheat.CheckIllegalCosmetics, "Flag Illegal Cosmetics");
			Anticheat.FlagSabotageInMeeting = GUILayout.Toggle(Anticheat.FlagSabotageInMeeting, "Flag Sabotage During Meeting");

			// Auto-remove flagged players. As host this bans them from the lobby on sight; as a non-host it uses
			// the server-authoritative kick (same as Players > Kick Player), which kicks in once the round has
			// started. Persisted; always available.
			bool ak = GUILayout.Toggle(Blacklist.AutoKick, "Auto-Kick Flagged");
			if (ak != Blacklist.AutoKick)
			{
				Blacklist.AutoKick = ak;
				Blacklist.Save();
			}

			GUILayout.Space(3);

			// Segmented switch: pick a list instead of showing both at once.
			GUILayout.BeginHorizontal();
			View current = view;
			if (GUILayout.Toggle(current == View.Online, $"Online ({onlineCount})", GUI.skin.button) && current != View.Online) view = View.Online;
			if (GUILayout.Toggle(current == View.Flagged, $"Flagged ({entries.Count})", GUI.skin.button) && current != View.Flagged) view = View.Flagged;
			if (GUILayout.Toggle(current == View.Whitelist, $"Whitelist ({Whitelist.Entries.Count})", GUI.skin.button) && current != View.Whitelist) view = View.Whitelist;
			GUILayout.EndHorizontal();

			GUILayout.Space(3);

			if (view == View.Whitelist)
			{
				WhitelistView.Render();
			}
			else if (view == View.Online)
			{
				if (onlineCount == 0)
				{
					GUILayout.Label("<color=#888888>No online players.</color>");
				}
				else
				{
					for (int i = 0; i < players.Count; i++)
					{
						var p = players[i];
						if (p == null || p.Data == null || p.Data.Disconnected) continue;
						if (p == PlayerControl.LocalPlayer) continue; // can't flag yourself

						bool whitelisted = Whitelist.IsWhitelisted(p);
						bool flagged = !whitelisted && Blacklist.IsBlacklisted(p);
						string nm = StripTags(p.Data.PlayerName);

						GUILayout.BeginHorizontal();
						GUILayout.Label((whitelisted ? "[Whitelisted] " : flagged ? "<color=#FF3B3B>[Flagged]</color> " : "") + nm);
						GUILayout.FlexibleSpace();
						// Whitelisted players can't be flagged
						if (!whitelisted && GUILayout.Button(flagged ? "Unflag" : "Flag", GUILayout.ExpandWidth(false)))
						{
							if (flagged) Blacklist.RemovePlayer(p);
							else if (!Blacklist.AddManual(p))
								Hydra.notifications.Send("Blacklist", "Can't flag this player - no PUID or friend code available.", 5);
						}
						GUILayout.EndHorizontal();
					}
				}
			}
			else
			{
				if (entries.Count == 0)
				{
					GUILayout.Label("<color=#888888>Nothing flagged.</color>");
				}
				else
				{
					// Snapshot so a Remove click doesn't mutate the list we're iterating this frame.
					if (_badgeStyle == null)
						_badgeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, richText = true };

					foreach (var e in entries.ToList())
					{
						string shownName = string.IsNullOrEmpty(e.Name) ? "(unknown)" : StripTags(e.Name);
						// A clean right-aligned badge: amber "Auto" for auto-flags, blue "Manual" for manual ones.
						string badge = e.Auto
							? "<color=#E0A62E>Auto</color>"
							: "<color=#7FB0E8>Manual</color>";

						GUILayout.BeginHorizontal();
						GUILayout.BeginVertical();
						GUILayout.Label((Whitelist.Contains(e.Puid, e.FriendCode) ? "[Whitelisted] " : "") + shownName);
						if (!string.IsNullOrEmpty(e.Reason))
							GUILayout.Label($"<size=10><color=#888888>{StripTags(e.Reason)}</color></size>");
						GUILayout.EndVertical();
						GUILayout.FlexibleSpace();
						GUILayout.Label(badge, _badgeStyle, GUILayout.Width(66 * MainUI.fontRoom * MainUI.scale));
						if (GUILayout.Button("Remove", GUILayout.ExpandWidth(false)))
						{
							Blacklist.Remove(e);
						}
						GUILayout.EndHorizontal();
					}
				}

				GUILayout.Space(5);
				if (GUILayout.Button("Open Blacklist Folder"))
				{
					try { Process.Start("explorer.exe", Blacklist.FOLDER_PATH); } catch { }
				}
			}
		}
	}
}
