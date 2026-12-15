using BepInEx.Unity.IL2CPP.Utils.Collections;
using HydraMenu.network;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Things the host's dummies (see DummySpawner) can do besides moving: vanish and appear, kill a player,
	// report a body or call a meeting. A dummy shows as the player it copies, so everyone sees that player do it.
	//
	// All of them are messages the host normally sends for other players' bodies, sent for the dummy's body instead
	// (the dummy is host-owned):
	//   Vanish/Appear  - A teleport off the map and back (DummyMover.TeleportTo). The game's StartVanish/StartAppear
	//                    didn't hide dummies in testing (2026-12-15), and neither did dummy chat show on other
	//                    players' screens (the server drops it), so chat was removed.
	//   Kill           - A copy of a random other player spawns on the victim, kills them (MurderPlayer, like Hydra's
	//                    Framer) and is despawned straight away. The body vanishes on other players' screens (kept).
	//   Report/Meeting - The dummy walks to the body or the emergency button, then the host starts the meeting with
	//                    the dummy as the reporter (Utilities.OpenMeeting). Buggy: broke the meeting screen on a phone.
	// Report/Meeting run as DummyMover's Errand mode. Kill, Report and Meeting are under "Buggy Dummy" in the tab.
	internal static class DummyActions
	{
		// Which dummies: the picked one (DummyMover.controlIndex, shared with Control), or all of them. For the
		// walking actions "all" means the nearest one.
		public static bool all = false;
		// Who to kill (a real player), null until picked
		public static PlayerControl killTarget;

		public static void Reset()
		{
			killTarget = null;
			killEpoch++;
			KillRunning = false;
			vanishedFrom.Clear();
		}

		// The dummies an action applies to (hidden ones included: they're still dummies, just off the map)
		public static List<PlayerControl> Chosen()
		{
			if(all) return new List<PlayerControl>(DummySpawner.Live());
			PlayerControl one = DummyMover.ControlledDummy();
			return one == null ? new List<PlayerControl>() : new List<PlayerControl> { one };
		}

		// Vanish/Appear by teleporting: Vanish sends the dummies off the map (where discreet spawning keeps them) and
		// Appear brings them back where they vanished, or next to the target if they were spawned discreetly.
		public static void Vanish(bool vanish)
		{
			string title = vanish ? "Dummy Vanish" : "Dummy Appear";
			if(!CanUse(title)) return;

			List<PlayerControl> who = Chosen();
			if(who.Count == 0)
			{
				Hydra.notifications.Send(title, "There are no dummies. Spawn some first.", 4);
				return;
			}

			Vector2 near = DummyMover.ResolveTarget() != null ? (Vector2)DummyMover.ResolveTarget().transform.position : Vector2.zero;
			int count = 0;
			foreach(PlayerControl dummy in who)
			{
				if(dummy == null || !DummySpawner.IsDummy(dummy)) continue;
				if(vanish)
				{
					if(DummySpawner.IsHidden(dummy)) continue;
					vanishedFrom[dummy] = dummy.transform.position;
					DummyMover.TeleportTo(dummy, DummySpawner.HiddenSpot, DummyMover.TeleportKind.Vanish);
				}
				else
				{
					if(!DummySpawner.IsHidden(dummy)) continue;
					Vector2 spot = vanishedFrom.TryGetValue(dummy, out Vector2 from) ? from : near + AroundSpot(count);
					vanishedFrom.Remove(dummy);
					// Twice on a discreetly spawned dummy's first trip onto the map
					DummyMover.TeleportTo(dummy, spot, DummyMover.TeleportKind.Appear, DummySpawner.TakeFirstBringIn(dummy));
				}
				count++;
			}

			if(count == 0) Hydra.notifications.Send(title, vanish ? "They're already gone." : "None of them are hidden.", 4);
			else Hydra.notifications.Send(title, vanish
				? $"Sent {count} dumm{(count == 1 ? "y" : "ies")} off the map."
				: $"Brought {count} dumm{(count == 1 ? "y" : "ies")} back.", 4);
		}

		// Where vanished dummies were, so Appear puts them back there
		private static readonly Dictionary<PlayerControl, Vector2> vanishedFrom = new Dictionary<PlayerControl, Vector2>();

		// Spread around a spot, so dummies appearing together don't stack
		private static Vector2 AroundSpot(int i)
		{
			if(i == 0) return Vector2.zero;
			float angle = i * 2.4f;
			return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (0.35f * Mathf.Sqrt(i));
		}

		// The picked dummy, or with "all" the one nearest to `spot`; never one still hidden off the map
		private static PlayerControl ErrandDummy(Vector2 spot, string title)
		{
			if(!all)
			{
				PlayerControl one = DummyMover.ControlledDummy();
				if(one == null)
				{
					Hydra.notifications.Send(title, "There are no dummies. Spawn some first.", 4);
					return null;
				}
				if(DummySpawner.IsHidden(one))
				{
					Hydra.notifications.Send(title, "That dummy is hidden off the map. Press Appear (or pick a movement mode) to bring it in first.", 5);
					return null;
				}
				return one;
			}

			PlayerControl nearest = null;
			float best = float.MaxValue;
			foreach(PlayerControl dummy in DummySpawner.Live())
			{
				if(dummy == null || DummySpawner.IsHidden(dummy)) continue;
				float distance = Vector2.Distance(dummy.transform.position, spot);
				if(distance < best) { best = distance; nearest = dummy; }
			}
			if(nearest == null) Hydra.notifications.Send(title, "There are no dummies on the map. Spawn some (or bring hidden ones in) first.", 5);
			return nearest;
		}

		// Kill: a copy of a random other living player appears on the victim, kills them, and is despawned once the
		// kill animation is over. (The old version walked a dummy over first; the body then vanished on other
		// players' screens; that's kept on purpose, hence "No-Body Kill" under Buggy Dummy.)
		public static bool KillRunning { get; private set; }
		private const float KillDelay = 0.5f;
		public static void Kill()
		{
			const string title = "No-Body Kill";
			if(!CanUse(title)) return;

			PlayerControl victim = killTarget;
			if(victim == null || victim.Data == null || victim.Data.Disconnected || DummySpawner.IsDummy(victim))
			{
				Hydra.notifications.Send(title, "Pick who to kill first.", 4);
				return;
			}
			if(victim.Data.IsDead)
			{
				Hydra.notifications.Send(title, $"{victim.Data.PlayerName} is already dead.", 4);
				return;
			}
			if(MeetingHud.Instance != null || ExileController.Instance != null)
			{
				Hydra.notifications.Send(title, "Wait for the meeting to end.", 4);
				return;
			}
			if(KillRunning)
			{
				Hydra.notifications.Send(title, "Still busy with the last kill, wait a moment.", 4);
				return;
			}
			if(!DummySpawner.SpawningAllowed)
			{
				Hydra.notifications.Send(title, "Wait for the intro to finish.", 4);
				return;
			}

			// Anyone alive but the victim (a copy of a dead player would be a ghost)
			List<PlayerControl> killers = DummySpawner.RealPlayers().FindAll(p => p != victim && p.Data != null && !p.Data.IsDead);
			if(killers.Count == 0)
			{
				Hydra.notifications.Send(title, "There's nobody else alive to make the killer a copy of.", 5);
				return;
			}
			PlayerControl source = killers[Random.Range(0, killers.Count)];

			KillRunning = true;
			AmongUsClient.Instance.StartCoroutine(KillRoutine(source, victim, killEpoch).WrapToIl2Cpp());
		}

		// Bumped by Reset, so a kill still running when we leave does nothing more
		private static int killEpoch = 0;

		private static IEnumerator KillRoutine(PlayerControl source, PlayerControl victim, int epoch)
		{
			PlayerControl killer = null;
			try { killer = DummySpawner.SpawnReserved(source, victim.transform.position); }
			catch(System.Exception e) { Hydra.Log.LogError($"[Dummy Kill] {e}"); }
			if(killer == null)
			{
				if(epoch == killEpoch) KillRunning = false;
				yield break;
			}

			// Give everyone a moment to set the new body up before it acts
			yield return Effects.Wait(KillDelay);
			if(epoch != killEpoch) yield break;

			bool canKill = killer != null && victim != null && victim.Data != null && !victim.Data.Disconnected && !victim.Data.IsDead
				&& MeetingHud.Instance == null && ExileController.Instance == null;
			if(canKill)
			{
				try
				{
					string victimName = victim.Data.PlayerName;
					BatchedMessage batch = new BatchedMessage();
					batch.QueueMurderPlayer(killer, victim, MurderResultFlags.Succeeded);
					batch.FinishBatch();
					Hydra.notifications.Send("No-Body Kill", $"A dummy of {source?.Data?.PlayerName} killed {victimName}.", 4);
				}
				catch(System.Exception e) { Hydra.Log.LogError($"[Dummy Kill] {e}"); }

				// The despawn goes out right behind the kill. (Waiting for the kill animation first made no difference
				// in testing, 2026-12-15: the victim's ghost wasn't left frozen either way.)
			}

			try { DummySpawner.DespawnOne(killer); }
			catch(System.Exception e) { Hydra.Log.LogError($"[Dummy Kill] {e}"); }
			KillRunning = false;
		}

		public static void ReportBody()
		{
			const string title = "Dummy Report";
			if(!CanUse(title) || !InRound(title)) return;

			// Nearest body to the picked dummy (or to us, with "all": the nearest dummy to that body goes)
			PlayerControl picked = all ? null : DummyMover.ControlledDummy();
			Vector2 from = picked != null ? (Vector2)picked.transform.position : (Vector2)PlayerControl.LocalPlayer.transform.position;
			DeadBody body = NearestBody(from);
			if(body == null)
			{
				Hydra.notifications.Send(title, "There are no bodies to report.", 4);
				return;
			}

			PlayerControl dummy = ErrandDummy(body.TruePosition, title);
			if(dummy == null) return;
			DummyMover.StartErrand(DummyMover.ErrandKind.Report, dummy, body, body.TruePosition);
		}

		public static void CallMeeting()
		{
			const string title = "Dummy Meeting";
			if(!CanUse(title) || !InRound(title)) return;

			Vector2? button = EmergencyButton();
			if(!button.HasValue)
			{
				Hydra.notifications.Send(title, "Couldn't find the emergency button on this map.", 4);
				return;
			}

			PlayerControl dummy = ErrandDummy(button.Value, title);
			if(dummy == null) return;
			DummyMover.StartErrand(DummyMover.ErrandKind.Meeting, dummy, null, button.Value);
		}

		private static bool InRound(string title)
		{
			if(ShipStatus.Instance == null)
			{
				Hydra.notifications.Send(title, "Only works during a game (the lobby has no meetings).", 4);
				return false;
			}
			if(MeetingHud.Instance != null || ExileController.Instance != null)
			{
				Hydra.notifications.Send(title, "There's already a meeting going on.", 4);
				return false;
			}
			return true;
		}

		private static DeadBody NearestBody(Vector2 from)
		{
			DeadBody nearest = null;
			float best = float.MaxValue;
			foreach(DeadBody body in Object.FindObjectsOfType<DeadBody>())
			{
				if(body == null || body.Reported) continue;
				float distance = Vector2.Distance(from, body.TruePosition);
				if(distance < best) { best = distance; nearest = body; }
			}
			return nearest;
		}

		// Where the emergency button is: the console that opens the emergency minigame, or the meeting table as a fallback
		private static Vector2? EmergencyButton()
		{
			foreach(SystemConsole console in Object.FindObjectsOfType<SystemConsole>())
			{
				if(console == null || console.MinigamePrefab == null) continue;
				if(console.MinigamePrefab.TryCast<EmergencyMinigame>() == null) continue;
				return console.transform.position;
			}

			if(ShipStatus.Instance != null) return ShipStatus.Instance.MeetingSpawnCenter;
			return null;
		}

		private static bool CanUse(string title)
		{
			if(AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null)
			{
				Hydra.notifications.Send(title, "You need to be in a lobby or a game to use this.");
				return false;
			}
			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send(title, "This feature can only be used if you are the host of the lobby.");
				return false;
			}
			return true;
		}
	}
}
