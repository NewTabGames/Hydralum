using AmongUs.GameOptions;
using BepInEx.Unity.IL2CPP.Logging;
using HarmonyLib;
using InnerNet;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Routine = Il2CppSystem.Collections.IEnumerator;

namespace HydraMenu.modules.protections
{
	// Gets us out of a round that starts but stays on a black screen. The game shows the intro once every player has a role,
	// and opens the map when the intro is over. A role that never arrives, or one player's data breaking the intro, leaves
	// the screen black for the whole round. It only ever changes our own screen.
	//
	// Only functions that make a coroutine are hooked here: an error inside a hooked game function can end the whole game.
	internal static class RoundStart
	{
		// The game gives a late role 6 seconds itself, and the host waits about 10 for slow players before giving them out
		private const float RolesWait = 10f, MapWait = 15f, NoRoleWait = 40f;
		// Every step of a healthy intro is far shorter. One that failed doesn't come back, so that needs no waiting.
		private const float StepWait = 20f, FailedWait = 2f;
		// The Hide and Seek intro is a single step: it shows the seeker for this long, then counts down
		private const float SeekerShown = 6f;

		private static IntPtr map;
		private static bool finished = true, helped, ours, introSeen, intro, broke, told;
		private static volatile bool failed;
		private static float sinceMap, sinceStep, sinceRole, sinceBroke, opening = -1f;
		private static string step = "";
		private static Routine whole, cutscene;

		public static void Install(Harmony harmony)
		{
			// The Android version has its own
			if(Application.platform == RuntimePlatform.Android) return;

			Hook(harmony, typeof(HudManager), nameof(HudManager.CoShowIntro), nameof(IntroBegins), nameof(OnlyOnce));
			Hook(harmony, typeof(IntroCutscene), nameof(IntroCutscene.CoBegin), nameof(CutsceneBegins));
			Hook(harmony, typeof(IntroCutscene), nameof(IntroCutscene.ShowTeam), nameof(TeamShows));
			Hook(harmony, typeof(IntroCutscene), nameof(IntroCutscene.ShowRole), nameof(RoleShows));

			// Without this one a broken intro is still noticed, only later
			try { HookErrors(harmony); }
			catch(Exception ex) { Hydra.Log.LogWarning($"Round start can't see the game's errors: {ex.Message}"); }
		}

		private static void Hook(Harmony harmony, Type type, string name, string postfix, string prefix = null)
		{
			try
			{
				MethodInfo target = AccessTools.Method(type, name) ?? throw new MissingMethodException("the game changed");
				harmony.Patch(target, prefix: prefix == null ? null : new HarmonyMethod(typeof(RoundStart), prefix), postfix: new HarmonyMethod(typeof(RoundStart), postfix));
			}
			catch(Exception ex) { Hydra.Log.LogError($"Round start, {type.Name}.{name}: {ex.Message}"); }
		}

		private static void HookErrors(Harmony harmony)
		{
			MethodInfo target = AccessTools.Method(typeof(IL2CPPUnityLogSource), "UnityLogCallback") ?? throw new MissingMethodException("BepInEx changed");
			harmony.Patch(target, prefix: new HarmonyMethod(typeof(RoundStart), nameof(ErrorLogged)));
		}

		// A role that still arrives after we started the round would play the intro again over the running game
		private static bool OnlyOnce(ref Routine __result)
		{
			if(ours || !helped) return true;
			__result = Effects.Wait(0f);
			return false;
		}

		private static void IntroBegins(Routine __result)
		{
			if(helped && !ours) return;
			whole = __result;
			Next("starting");
		}

		private static void CutsceneBegins(Routine __result)
		{
			cutscene = __result;
			Next("loading everyone's outfits");
		}

		private static void TeamShows() => Next("showing the team");
		private static void RoleShows() => Next("showing your role");

		private static void Next(string name)
		{
			step = name;
			intro = true;
			sinceStep = 0f;
		}

		// From any thread, so nothing in here may write to the log. An error that got all the way out of the intro ended it.
		private static void ErrorLogged(string logLine, string exception)
		{
			if(finished) return;
			if(EndedIntro(logLine) || EndedIntro(exception)) failed = true;
		}

		private static bool EndedIntro(string error) =>
			error != null && error.Contains("MoveNext") && (error.Contains("IntroCutscene") || error.Contains("CoShowIntro"));

		// ---- Every frame ----

		public static void Tick()
		{
			try
			{
				Look();
			}
			catch(Exception ex)
			{
				finished = true;        // until the next map
				Hydra.Log.LogError($"Round start can't be watched: {ex}");
			}
		}

		private static void Look()
		{
			ShipStatus ship = ShipStatus.Instance;
			IntPtr now = ship == null ? IntPtr.Zero : ship.Pointer;
			if(now != map) Changed(now);
			if(finished) return;

			AmongUsClient client = AmongUsClient.Instance;
			GameManager game = GameManager.Instance;
			PlayerControl me = PlayerControl.LocalPlayer;
			HudManager hud = HudManager.InstanceExists ? HudManager.Instance : null;      // Instance alone would make an empty one
			if(client == null || client.NetworkMode == NetworkModes.FreePlay || client.GameState != InnerNetClient.GameStates.Started || game == null || me == null || hud == null) return;

			// A long freeze doesn't count as waiting
			float time = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
			sinceMap += time;

			if(opening >= 0f)
			{
				Opening(ship, game, me, hud, time);
				return;
			}

			if(game.GameHasStarted)
			{
				finished = true;
				Forget();
				return;
			}

			if(intro)
			{
				bool there = IntroCutscene.Instance != null;
				if(introSeen && !there) Next("opening the map");
				introSeen = there;

				if(failed)
				{
					failed = false;
					broke = true;
				}

				sinceStep += time;
				if(broke) sinceBroke += time;
				if(sinceBroke >= FailedWait || sinceStep >= LongestStep(game)) SkipIntro(ship, hud);
				return;
			}

			sinceRole = me.roleAssigned ? sinceRole + time : 0f;
			if(sinceRole >= RolesWait && sinceMap >= MapWait)
			{
				StartIntro(me, hud);
			}
			else if(!me.roleAssigned && !told && sinceMap >= NoRoleWait)
			{
				told = true;
				Hydra.Log.LogWarning($"Round start: no role for you after {sinceMap:0} s\n{Everyone()}");
				Hydra.notifications.Send("Round Start", "The host hasn't given you a role yet.");
			}
		}

		private static float LongestStep(GameManager game)
		{
			LogicOptionsHnS hideAndSeek = game.LogicOptions?.TryCast<LogicOptionsHnS>();
			return hideAndSeek == null ? StepWait : StepWait + SeekerShown + hideAndSeek.GetCrewmateLeadTime();
		}

		private static void Changed(IntPtr now)
		{
			map = now;
			finished = now == IntPtr.Zero;
			helped = ours = introSeen = intro = broke = told = failed = false;
			sinceMap = sinceStep = sinceRole = sinceBroke = 0f;
			opening = -1f;
			step = "";
			Forget();
		}

		private static void Forget() => whole = cutscene = null;

		// ---- A role is missing ----

		private static void StartIntro(PlayerControl me, HudManager hud)
		{
			List<PlayerControl> without = Players().Where(p => p.Data == null || (!p.roleAssigned && !p.Data.Disconnected)).ToList();
			Hydra.Log.LogWarning($"Round start: still waiting after {sinceMap:0} s, so the round was started here. Without a role: {without.Count} of {Players().Count}\n{Everyone()}");
			helped = ours = true;
			try
			{
				// The intro reads everyone's role. If the real one still comes, the game puts it over this one.
				foreach(PlayerControl p in without)
				{
					if(p.Data != null && p.Data.Role == null) Try("role", () => RoleManager.Instance.SetRole(p, RoleTypes.Crewmate));
				}
				me.StopAllCoroutines();
				hud.StartCoroutine(hud.CoShowIntro());
				hud.HideGameLoader();
			}
			finally
			{
				ours = false;
			}
			Hydra.notifications.Send("Round Start", "A player's role never arrived, so Hydralum started the round for you.");
		}

		// ---- The intro broke ----

		private static void SkipIntro(ShipStatus ship, HudManager hud)
		{
			Hydra.Log.LogWarning($"Round start: the intro got stuck while {step}, so it was skipped {sinceMap:0} s after the map loaded\n{Everyone()}");
			helped = true;
			Try("intro", () =>
			{
				if(whole != null) hud.StopCoroutine(whole);
				if(cutscene != null) hud.StopCoroutine(cutscene);
			});
			Try("cutscene", () =>
			{
				if(IntroCutscene.Instance != null) UnityEngine.Object.Destroy(IntroCutscene.Instance.gameObject);
			});
			Try("emblem", () => hud.shhhEmblem.gameObject.SetActive(false));
			Try("loader", hud.HideGameLoader);

			// From here on the same things the game does after its intro
			Try("kill cooldown", () => PlayerControl.LocalPlayer.SetKillTimer(10f));
			Try("sabotages", () =>
			{
				if(ship.Systems.TryGetValue(SystemTypes.Sabotage, out ISystemType s)) s.TryCast<SabotageSystemType>()?.SetInitialSabotageCooldown();
			});
			Try("doors", () =>
			{
				if(ship.Systems.TryGetValue(SystemTypes.Doors, out ISystemType s)) s.TryCast<IDoorSystem>()?.SetInitialSabotageCooldown();
			});
			// On the Airship this asks where to spawn
			Try("spawn", () =>
			{
				if(Minigame.Instance == null) hud.StartCoroutine(ship.PrespawnStep());
			});
			opening = 0f;
			Hydra.notifications.Send("Round Start", "The intro got stuck, so Hydralum skipped it.");
		}

		private static void Opening(ShipStatus ship, GameManager game, PlayerControl me, HudManager hud, float time)
		{
			opening += time;
			if(ship.TryCast<AirshipStatus>() != null && (opening < 1f || (Minigame.Instance != null && opening < 20f))) return;

			opening = -1f;
			finished = true;
			Forget();
			Try("light", me.AdjustLighting);
			Try("black screen", () =>
			{
				hud.StartCoroutine(hud.CoFadeFullScreen(Color.black, Color.clear, 0.2f, false));
				hud.FullScreen.transform.localPosition = new Vector3(0f, 0f, -500f);
			});
			Try("buttons", () =>
			{
				hud.IsIntroDisplayed = false;
				hud.SetMapAndInfoButtonsEnabled(true);
				hud.SetHudActive(true);
			});
			Try("kill counter", () => hud.CrewmatesKilled.gameObject.SetActive(game.ShowCrewmatesKilled()));
			if(!game.GameHasStarted) Try("start", game.StartGame);
		}

		private static void Try(string what, Action action)
		{
			try
			{
				action();
			}
			catch(Exception ex)
			{
				Hydra.Log.LogError($"Round start, {what}: {ex}");
			}
		}

		// ---- Who it was, for the log ----

		private static List<PlayerControl> Players()
		{
			List<PlayerControl> all = new List<PlayerControl>();
			foreach(PlayerControl p in PlayerControl.AllPlayerControls)
			{
				if(p != null) all.Add(p);
			}
			return all;
		}

		private static string Everyone()
		{
			try
			{
				return string.Join("\n", Players().Select(Describe));
			}
			catch(Exception ex)
			{
				return $"(the players can't be read: {ex.Message})";
			}
		}

		private static string Describe(PlayerControl p)
		{
			string text = $"  player {p.PlayerId}";
			try
			{
				NetworkedPlayerInfo data = p.Data;
				if(data == null) return $"{text}: NO DATA";

				text += $" {data.PlayerName}{(p.AmOwner ? " (you)" : "")}: {(p.roleAssigned ? $"role {data.RoleType}" : "NO ROLE")}{(data.Role == null ? ", ROLE NOT MADE" : "")}{(data.Disconnected ? ", left" : "")}";
				NetworkedPlayerInfo.PlayerOutfit look = data.DefaultOutfit;
				return look == null ? $"{text}, NO OUTFIT" : $"{text}, color {look.ColorId}, {look.HatId}, {look.SkinId}, {look.VisorId}, {look.PetId}, {look.NamePlateId}";
			}
			catch(Exception ex)
			{
				return $"{text}, CAN'T BE READ: {ex.Message}";
			}
		}
	}
}
