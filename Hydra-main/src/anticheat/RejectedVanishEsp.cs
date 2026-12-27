using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace HydraMenu.anticheat
{
	// As host, the anticheat throws away a StartVanish / StartAppear sent by a non-host (only the host may send them).
	// The server still relays that RPC to every other client, so for everyone else the player IS invisible, while on
	// our screen they stay visible. This tracks those rejected vanishes and shows "VANISHED" above the player's head
	// until they appear again, so we know what everyone else is seeing.
	//
	// Same approach as BlacklistEsp: its own TextMeshPro child object, placed above the name block (and above the
	// "[Flagged]" tag when that's showing), driven from PlayerControl.FixedUpdate.
	internal static class RejectedVanishEsp
	{
		private const string TagObjectName = "HydraVanishedTag";
		private const string FlagTagObjectName = "HydraFlagTag";
		private const string TagText = "<color=#B36BFF>VANISHED</color>";

		private static readonly HashSet<byte> _vanished = new HashSet<byte>();
		private static readonly HashSet<byte> _active = new HashSet<byte>();

		// Called from Anticheat.HandleRpc when a non-host's host-only RPC is rejected.
		public static void OnRejected(PlayerControl player, RpcCalls rpc)
		{
			if(player == null) return;
			if(rpc == RpcCalls.StartVanish) _vanished.Add(player.PlayerId);
			else if(rpc == RpcCalls.StartAppear) _vanished.Remove(player.PlayerId);
		}

		public static void Clear()
		{
			_vanished.Clear();
		}

		private static void Update(PlayerControl player)
		{
			try
			{
				if(_vanished.Count == 0 && _active.Count == 0) return; // nobody to mark and no tag to hide

				if(player == null || player.Data == null || player.cosmetics == null) return;
				byte id = player.PlayerId;

				// Dead / gone players can't stay vanished.
				if(_vanished.Contains(id) && (player.Data.IsDead || player.Data.Disconnected)) _vanished.Remove(id);

				bool show = _vanished.Contains(id) && !ui.StreamerMode.IsOn;
				if(!show)
				{
					if(_active.Contains(id))
					{
						var t = player.transform.Find(TagObjectName);
						if(t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false);
						_active.Remove(id);
					}
					return;
				}

				var nameText = player.cosmetics.nameText;
				if(nameText == null) return;

				var tagTransform = player.transform.Find(TagObjectName);
				_active.Add(id);

				if(tagTransform == null)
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
					tmp.sortingOrder = 32767;
					tmp.enableWordWrapping = false;
					tmp.text = TagText;

					tagTransform = go.transform;
				}
				else if(!tagTransform.gameObject.activeSelf)
				{
					tagTransform.gameObject.SetActive(true);
				}

				// Above the top of the name block, one line higher if the "[Flagged]" tag is showing there.
				float top;
				var nameRenderer = nameText.GetComponent<Renderer>();
				Vector3 namePos = nameText.transform.position;
				if(nameRenderer != null && nameRenderer.bounds.size.y > 0f) top = nameRenderer.bounds.max.y + 0.12f;
				else top = namePos.y + 0.3f;

				var flagTag = player.transform.Find(FlagTagObjectName);
				if(flagTag != null && flagTag.gameObject.activeSelf) top += 0.3f;

				tagTransform.position = new Vector3(namePos.x, top, namePos.z);
			}
			catch { }
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
		private static class PlayerControl_FixedUpdate_VanishTag
		{
			private static void Postfix(PlayerControl __instance) => Update(__instance);
		}

		// A meeting makes every Phantom visible again, and a new game starts fresh.
		[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
		private static class MeetingHud_Start_ClearVanished
		{
			private static void Postfix() => Clear();
		}

		[HarmonyPatch(typeof(IntroCutscene), "CoBegin")]
		private static class IntroCutscene_CoBegin_ClearVanished
		{
			private static void Prefix() => Clear();
		}
	}
}
