using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace HydraMenu.anticheat
{
	// Draws a red "[Flagged]" label above a blacklisted player's floating world name, or a white "[Whitelisted]" one
	// above a whitelisted player's.
	//
	// It's rendered as its OWN TextMeshPro child object (not by editing cosmetics.nameText). MalumMenu
	// rewrites every player's nameText in PlayerPhysics.LateUpdate, so prepending to the name would fight
	// it and flicker; a separate object sidesteps that entirely and works whether or not Malum is loaded.
	// Driven per-player from PlayerControl.FixedUpdate.
	internal static class BlacklistEsp
	{
		private const string TagObjectName = "HydraFlagTag";

		private enum Tag { None, Flagged, Whitelisted }

		private static string TagText(Tag tag) => tag == Tag.Whitelisted ? "<color=#FFFFFF>[Whitelisted]</color>" : "<color=#FF3B3B>[Flagged]</color>";

		// IsBlacklisted does a client lookup + string work; calling it every frame for every player was
		// steady per-frame churn (a likely contributor to the periodic GC stutter). Cache the result per
		// player instead - a flag/unflag shows up within a few seconds, which is fine for a label.
		private static readonly Dictionary<byte, (Tag tag, float at)> _tagCache = new Dictionary<byte, (Tag tag, float at)>();
		private const float FlagCacheTtl = 3.0f;

		// Makes a whitelist change show up right away
		public static void Refresh() => _tagCache.Clear();

		private static Tag GetTagCached(PlayerControl p)
		{
			if (p == null || p.Data == null || p.Data.Disconnected) return Tag.None;
			byte id = p.PlayerId;
			float now = Time.unscaledTime;
			if (_tagCache.TryGetValue(id, out var c) && now - c.at < FlagCacheTtl) return c.tag;
			Tag tag = Whitelist.IsWhitelisted(p) ? Tag.Whitelisted : Blacklist.IsBlacklisted(p) ? Tag.Flagged : Tag.None;
			_tagCache[id] = (tag, now);
			// On (re)encountering a listed player, keep the stored name current if they've renamed since we
			// last saw them. Runs only on a cache refresh (~every FlagCacheTtl seconds per player), and only
			// writes to disk when the name actually differs, so it is not per-frame churn.
			if (tag == Tag.Flagged) Blacklist.SyncName(p);
			else if (tag == Tag.Whitelisted) Whitelist.SyncName(p);
			return tag;
		}

		// Players that currently own a tag object, and which one. Lets the untagged fast-path skip the transform lookups
		// entirely instead of calling Find() (which allocates an interop wrapper) for everyone every tick.
		private static readonly Dictionary<byte, Tag> _active = new Dictionary<byte, Tag>();

		public static void Update(PlayerControl player)
		{
			try
			{
				if (player == null) return;

				// Most players, most of the time: checked recently, not listed and no tag to hide
				byte id = player.PlayerId;
				if (_tagCache.TryGetValue(id, out var cached) && cached.tag == Tag.None && Time.unscaledTime - cached.at < FlagCacheTtl
					&& !_active.ContainsKey(id)) return;

				if (player.Data == null || player.cosmetics == null) return;

				Tag tag = GetTagCached(player);

				if (tag == Tag.None)
				{
					// Fast path for the common case (not listed): only touch the transform tree if we
					// actually created a tag for this player earlier, so untagged players cost ~nothing.
					if (_active.ContainsKey(id))
					{
						var t = player.transform.Find(TagObjectName);
						if (t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false);
						_active.Remove(id);
					}
					return;
				}

				// This player is flagged: if Auto-Kick is on and we're host, remove them (throttled inside).
				if (tag == Tag.Flagged) Blacklist.EnforceAutoKick(player);

				if (ui.StreamerMode.IsOn)
				{
					if (_active.Remove(id))
					{
						var t = player.transform.Find(TagObjectName);
						if (t != null) t.gameObject.SetActive(false);
					}
					return;
				}

				var nameText = player.cosmetics.nameText;
				if (nameText == null) return;

				var tagTransform = player.transform.Find(TagObjectName);
				bool sameTag = _active.TryGetValue(id, out Tag shown) && shown == tag;
				_active[id] = tag;

				if (tagTransform == null)
				{
					var go = new GameObject(TagObjectName);
					go.transform.SetParent(player.transform, false);
					go.transform.localScale = Vector3.one;

					var tmp = go.AddComponent<TextMeshPro>();
					tmp.alignment = TextAlignmentOptions.Center;
					tmp.fontSize = nameText.fontSize;
					tmp.font = nameText.font;
					tmp.fontSharedMaterial = nameText.fontSharedMaterial;
					tmp.sortingLayerID = nameText.sortingLayerID;
					tmp.sortingOrder = 32767; // always on top of walls/shadows/other players
					tmp.enableWordWrapping = false;
					tmp.text = TagText(tag);

					tagTransform = go.transform;
				}
				else if (!sameTag)
				{
					// Hidden until now, or the player moved from one list to the other
					tagTransform.GetComponent<TextMeshPro>().text = TagText(tag);
					tagTransform.gameObject.SetActive(true);
				}

				// Sit above the TOP of the whole name block, not just the name line. Other menus (and Malum)
				// stack role / friend code / cooldown tags as extra lines that grow upward inside nameText,
				// so we read the name's world-space rendered bounds and place the tag just above the
				// highest pixel. Using the renderer's world bounds makes this anchor-, scale- and line-count-
				// agnostic and automatically accounts for however the name has been lifted.
				var nameRenderer = nameText.GetComponent<Renderer>();
				Vector3 namePos = nameText.transform.position;
				if (nameRenderer != null && nameRenderer.bounds.size.y > 0f)
				{
					var b = nameRenderer.bounds;
					tagTransform.position = new Vector3(b.center.x, b.max.y + 0.12f, namePos.z);
				}
				else
				{
					// Fallback if the name hasn't rendered a mesh yet this frame.
					tagTransform.position = namePos + new Vector3(0f, 0.3f, 0f);
				}
			}
			catch { }
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
		private static class PlayerControl_FixedUpdate_FlagTag
		{
			private static void Postfix(PlayerControl __instance) => Update(__instance);
		}
	}
}
