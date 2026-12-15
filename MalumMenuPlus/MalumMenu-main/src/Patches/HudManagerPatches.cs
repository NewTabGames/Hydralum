using HarmonyLib;
using System;
using UnityEngine;

namespace MalumMenu;

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Start))]
public static class HudManager_Start
{
	// Postfix patch of HudManager.Start to give minimap access to impostors too
	public static void Postfix(HudManager __instance)
	{
		try
		{
			if (__instance.MapButton != null && __instance.MapButton.OnClick != null)
			{
				__instance.MapButton.OnClick.RemoveAllListeners(); // Remove previous OnClick action

				// Always open normal map when map button is clicked
				// To access sabotage map, sabotage button can be used
				__instance.MapButton.OnClick.AddListener((Action)(() =>
				{
					__instance.ToggleMapVisible(new MapOptions
					{
						Mode = MapOptions.Modes.Normal
					});
				}));
			}
		}
		catch { }
	}
}

[HarmonyPatch(typeof(HudManager), "SetMapAndInfoButtonsEnabled")]
public static class HudManager_SetMapAndInfoButtonsEnabled
{
	// Keep Map and MatchInfo buttons enabled and properly aligned during meetings
	public static void Prefix(ref bool enabled)
	{
		enabled = true;
	}
}

[HarmonyPatch]
public static class MatchInfoHudButton_Update
{
	// Skip quietly if a game update renames the class
	public static bool Prepare() => TargetMethod() != null;

	public static System.Reflection.MethodBase TargetMethod()
	{
		// Looked up in the game's own assembly: AccessTools.Method("Type:Method") scans every loaded assembly,
		// and the unreadable interop ones fill the startup log with HarmonyX GetTypesFromAssembly warnings.
		var type = typeof(PlayerControl).Assembly.GetType("MatchInfoHudButton");
		return type == null ? null : AccessTools.Method(type, "Update");
	}

	// Keep the Match Info button pinned just left of the Chat + Settings box. Letting the game place it
	// (vanilla) drops it far to the left with a big gap, so we always override the offset here.
	// x is the distance from the RIGHT edge: smaller x = further right (closer to the Chat box).
	// Tune this one value if the spacing needs nudging: lower it to close the gap, raise it to open it.
	public static bool Prefix(Component __instance)
	{
		try
		{
			if (__instance != null)
			{
				var aspect = __instance.GetComponent<AspectPosition>();
				if (aspect != null)
				{
					Vector3 dist = aspect.DistanceFromEdge;
					dist.x = 2.85f;
					dist.y = 0.505f;
					dist.z = -400f;
					aspect.DistanceFromEdge = dist;
					aspect.AdjustPosition();
				}
			}
		}
		catch { }
		return false;
	}
}

// The game blocks opening any map (MapBehaviour.GenericShow) while PlayerControl.CanMove is false, and it
// is false inside a vent - so the map button clicks (you hear the sound) but the regular map never appears.
// Force CanMove true for just the duration of a ToggleMapVisible call made while we're in a vent, so the
// map opens. Scoped to that single call, so normal movement / vent behaviour is otherwise untouched.
[HarmonyPatch(typeof(HudManager), nameof(HudManager.ToggleMapVisible))]
public static class HudManager_ToggleMapVisible_VentMap
{
	public static bool ForceCanMove;

	public static void Prefix()
	{
		var lp = PlayerControl.LocalPlayer;
		ForceCanMove = lp != null && lp.inVent;
	}

	public static void Finalizer()
	{
		ForceCanMove = false;
	}
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CanMove), MethodType.Getter)]
public static class PlayerControl_CanMove_VentMap
{
	public static void Postfix(ref bool __result)
	{
		if (HudManager_ToggleMapVisible_VentMap.ForceCanMove) __result = true;
	}
}

[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class HudManager_Update
{
	public static void Postfix(HudManager __instance)
	{
		try
		{
			if (__instance == null) return;

			if (__instance.ShadowQuad != null && __instance.ShadowQuad.gameObject != null)
			{
				__instance.ShadowQuad.gameObject.SetActive(!MalumESP.IsFullbrightActive()); // Fullbright
			}

			// Only intervene with chat when the user has explicitly enabled the "Enable Chat" cheat
			if (CheatToggles.enableChat)
			{
				if (__instance.Chat != null && __instance.Chat.gameObject != null && !__instance.Chat.gameObject.activeSelf)
				{
					__instance.Chat.gameObject.SetActive(true);
				}
			}

			MalumCheats.UseVentCheat(__instance);
			FuckPlayer.Tick(); // Stuff tab: sidle behind the nearest player and thrust (joke toggle)
			MalumInvisibility.Tick(); // Self > Invisibility: snap back to real position when toggled off
				ChatSender.Tick(); // Chat > Chat Sender: repeat the queued message while Spam is enabled
			MalumDisco.Tick(); // Self > Disco: strobe the local player's color while enabled
				MalumLevelStrobe.Tick(); // Level: host-only self-shield strobe (rate-capped)
				MalumLevelLoop.Tick(); // Level: host-only auto game-cycle loop
			MalumESP.ZoomOut(__instance);
			MalumESP.FreecamCheat();
			MinimapHandler.TrackPositions(); // record positions so the map can freeze them during meetings
			KillCooldownEsp.Update(); // reset impostor cooldowns when gameplay resumes after a meeting/exile
			AdvancedRoleCooldownEsp.Update(); // freeze role-ability cooldown estimates while a player can't act
				GuardianAngelEsp.Update(); // freeze GA protect-cooldown estimate while the guardian can't act
			DoorControl.Tick(); // keep pinned doors (from the radar) shut
			VotekickHandler.Tick(); // Auto votekick cycle & condition checks

			// Close PlayerPickMenu if there is no PPM cheat enabled
			if (PlayerPickMenu.playerpickMenu != null && CheatToggles.ShouldPPMClose())
			{
				PlayerPickMenu.playerpickMenu.Close();
			}
		}
		catch { }
	}

	// The game's own HudManager.Update throws a NullReferenceException on some frames - most prolifically
	// during the horse (NormalFools) event around kills and sabotage, where the HUD draws cosmetics for a
	// body type it then overrides ("Overriding body type Horse with Normal because killstabplayer still
	// always draws normal player."). Our Postfix above is fully guarded, so this escapes the *original*
	// vanilla body, not our code. It's non-fatal - the game keeps running - but it floods the log thousands
	// of times a match (both as bare Unity NREs and as Il2CppInterop "HudManager.Update()" trampoline
	// errors). Swallow just that NRE here, the same finalizer technique already used for other vanilla NRE
	// floods, while letting any other genuinely new exception propagate so it stays visible.
	public static Exception Finalizer(Exception __exception)
	{
		if (__exception == null) return null;

		bool isNre = __exception is NullReferenceException
			|| (__exception.Message != null && __exception.Message.Contains("NullReferenceException"));

		return isNre ? null : __exception;
	}
}
