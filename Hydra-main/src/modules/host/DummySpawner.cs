using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using HydraMenu.network;
using InnerNet;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Host-only dummies that everyone in the lobby can see.
	//
	// A dummy is an extra body (PlayerControl) linked to an EXISTING player's info, so it looks exactly like that
	// player: same name, colour and cosmetics, which all live in the player info. It stands still and does nothing.
	//
	// Why not a dummy with its own name and colour, the way Freeplay makes them: that needs a new player info
	// (GameData.AddDummy), and the official server kicks the host the moment a player info is spawned that has no
	// real client behind it. Tested 2026-12-08: spawning only the player info got the host kicked, and so did a new
	// player info with its body owned by the host's own client id. A second body for a player who already exists is
	// accepted.
	internal static class DummySpawner
	{
		// The dummies we spawned this session, so Despawn All never touches a real player.
		private static readonly List<PlayerControl> dummies = new List<PlayerControl>();

		public static int Count
		{
			get
			{
				Prune();
				return dummies.Count;
			}
		}

		// The dummies that still exist, in the order they were spawned (DummyMover's Follow line uses this order).
		// Reserved ones (a Kill's one-off killer) are left out, so movement and actions never touch them.
		public static List<PlayerControl> Live()
		{
			Prune();
			if(reserved.Count == 0) return dummies;
			return dummies.FindAll(d => !reserved.Contains(d));
		}

		private static readonly HashSet<PlayerControl> reserved = new HashSet<PlayerControl>();

		// Spawns one copy of `source` at `spot` for a one-off job (DummyActions.Kill), kept out of Live(). null if it
		// couldn't be made. Remove it with DespawnOne.
		public static PlayerControl SpawnReserved(PlayerControl source, Vector2 spot)
		{
			if(!CanUse("Spawn Dummy") || !SpawningAllowed || PlayerControl.LocalPlayer == null || source == null || source.Data == null) return null;

			BatchedMessage batch = new BatchedMessage();
			PlayerControl dummy = Create(source, spot, batch);
			if(batch.msgCount > 0) batch.FinishBatch(); else batch.writer.Recycle();
			if(dummy != null) reserved.Add(dummy);
			return dummy;
		}

		public static void DespawnOne(PlayerControl dummy)
		{
			if(dummy == null || !dummies.Contains(dummy) || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;

			BatchedMessage batch = new BatchedMessage();
			List<NetTransformLeftover> leftovers = new List<NetTransformLeftover>();
			if(QueueDespawn(dummy, batch, leftovers))
			{
				dummies.Remove(dummy);
				reserved.Remove(dummy);
			}
			if(batch.msgCount > 0) batch.FinishBatch(); else batch.writer.Recycle();
			FinishDespawns(leftovers);
		}

		public static bool IsDummy(PlayerControl player)
		{
			return player != null && dummies.Contains(player);
		}

		public static bool IsSpawning { get; private set; }

		// Discreet spawning: a dummy spawned by hand (no spot given) appears far off the map, where nobody can see it
		// pop in, and stays there until a movement mode is picked in the Dummies tab (DummyMover then brings it next
		// to the target with the same snap Bring uses). Nothing on the server checks positions; there are no walls
		// out there for other clients' physics to push it out of.
		public static bool discreet = false;
		public static readonly Vector2 HiddenSpot = new Vector2(-150f, -150f);
		private static readonly HashSet<PlayerControl> hidden = new HashSet<PlayerControl>();

		public static bool IsHidden(PlayerControl dummy)
		{
			return dummy != null && hidden.Contains(dummy);
		}

		public static void Unhide(PlayerControl dummy)
		{
			hidden.Remove(dummy);
		}

		// Spawned discreetly and not brought onto the map yet. Its first trip in (Appear, or a mode bringing it in) runs
		// the teleport twice: once wasn't enough for other players' games (the user's call, 2026-12-15).
		private static readonly HashSet<PlayerControl> neverBroughtIn = new HashSet<PlayerControl>();

		// Whether this is the dummy's first trip onto the map since it was spawned discreetly (and marks it as done)
		public static bool TakeFirstBringIn(PlayerControl dummy)
		{
			return dummy != null && neverBroughtIn.Remove(dummy);
		}

		// Vanish (DummyActions): back off the map, left alone by movement until it appears again
		public static void Hide(PlayerControl dummy)
		{
			if(dummy != null) hidden.Add(dummy);
		}


		public static int HiddenCount
		{
			get
			{
				Prune();
				return hidden.Count;
			}
		}

		// Bumped to stop any running spawn/despawn routine (Despawn All, leaving the lobby, the game starting). A
		// routine only keeps going while the number it started with is current, and never relies on its finally
		// block to clear IsSpawning: a coroutine stopped by Unity never runs it.
		private static int routineEpoch = 0;

		// Between the host starting the game and the intro finishing, no dummy may exist (see DespawnBeforeGameStart)
		private static bool gameStarting = false;
		private static float gameStartingSince;

		public static bool SpawningAllowed
		{
			get
			{
				// Safety net in case the intro-finished hook is missed
				if(gameStarting && Time.realtimeSinceStartup - gameStartingSince > 30f) gameStarting = false;
				return !gameStarting;
			}
		}

		private static void StopRoutines()
		{
			routineEpoch++;
			IsSpawning = false;
			DummyOutfits.Stop();
		}

		// Who new dummies are copies of ("Copy of" in the Dummies tab). null means us.
		public static PlayerControl spawnSource;
		// "Copy of: Mix": every new dummy copies the next player in the lobby, round-robin
		public static bool spawnMix = false;
		private static int mixIndex = 0;

		// Everyone really in the lobby (no dummies), us included
		public static List<PlayerControl> RealPlayers()
		{
			List<PlayerControl> players = new List<PlayerControl>();
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected || IsDummy(player)) continue;
				players.Add(player);
			}
			return players;
		}

		// Who the next dummy copies
		public static PlayerControl SpawnSource()
		{
			if(spawnMix)
			{
				List<PlayerControl> players = RealPlayers();
				if(players.Count > 0) return players[mixIndex++ % players.Count];
			}

			PlayerControl s = spawnSource;
			if(s == null || s.Data == null || s.Data.Disconnected || IsDummy(s)) return PlayerControl.LocalPlayer;
			return s;
		}

		// How many spawns / despawns go out packed into one network message, one message every 0.05s. Sending
		// dozens of messages in one go risks the server's rate limit kicking us, but the game itself packs several
		// messages into one (capped by GetMaxMessagePackingLimit), so a few per message is still one send.
		private const int SpawnsPerMessage = 3;
		private const int DespawnsPerMessage = 6;
		private const float MessageInterval = 0.05f;

		private static int PackLimit(int wanted)
		{
			int limit = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetMaxMessagePackingLimit() : 1;
			return Mathf.Clamp(wanted, 1, Mathf.Max(1, limit));
		}

		// Spawns `count` copies of `source`, a few per message (see SpawnsPerMessage)
		// `spotFor` (optional) picks where each one appears, given the dummy's index in Live() - automatic spawning
		// for formations uses it to put each dummy straight onto its spot. Otherwise they appear where we stand.
		public static void SpawnMany(PlayerControl source, int count, System.Func<int, Vector2?> spotFor = null, bool notify = true)
		{
			if(count <= 0) return;

			// Mix: the caller's pick (from SpawnSource) is the first, then a different player for each one
			bool mix = spawnMix;

			if(count == 1 && spotFor == null)
			{
				Spawn(source, notify);
				return;
			}

			if(IsSpawning)
			{
				if(notify) Hydra.notifications.Send("Spawn Dummy", "Still spawning the last batch, wait for it to finish.");
				return;
			}

			if(!CanUse("Spawn Dummy")) return;
			IsSpawning = true;
			bool first = true;
			System.Func<PlayerControl> sourceFor = () =>
			{
				if(first) { first = false; return source; }
				return mix ? SpawnSource() : source;
			};
			// Only hand spawns hide: automatic spawning gives every dummy its spot
			bool hide = discreet && spotFor == null;
			string label = (mix ? "of different players" : $"of {source?.Data?.PlayerName}") + (hide ? " off the map (pick a mode to bring them in)" : "");
			AmongUsClient.Instance.StartCoroutine(SpawnManyRoutine(sourceFor, count, spotFor, notify, routineEpoch, label, hide).WrapToIl2Cpp());
		}

		private static IEnumerator SpawnManyRoutine(System.Func<PlayerControl> sourceFor, int count, System.Func<int, Vector2?> spotFor, bool notify, int epoch, string label, bool hide)
		{
			int spawned = 0;
			int i = 0;
			bool failed = false;
			while(i < count && !failed && epoch == routineEpoch)
			{
				if(!CanUse("Spawn Dummy") || !SpawningAllowed || PlayerControl.LocalPlayer == null) break;
				Prune();

				// An error must not kill the routine: IsSpawning would stay on and block every later spawn
				try
				{
					int perMessage = PackLimit(SpawnsPerMessage);
					BatchedMessage batch = new BatchedMessage();
					for(int packed = 0; packed < perMessage && i < count; i++)
					{
						PlayerControl source = sourceFor();
						// Someone who left mid-way is skipped
						if(source == null || source.Data == null || source.Data.Disconnected) continue;
						Vector2? spot = spotFor?.Invoke(dummies.Count);
						if(Create(source, spot, batch, hide) == null) { failed = true; break; }
						packed++;
						spawned++;
					}
					batch.FinishBatch();
				}
				catch(System.Exception e)
				{
					Hydra.Log.LogError($"Failed to spawn dummies: {e}");
					failed = true;
				}

				yield return Effects.Wait(MessageInterval);
			}

			// A newer epoch means someone else stopped us and owns IsSpawning now
			if(epoch != routineEpoch) yield break;
			IsSpawning = false;

			if(notify && spawned > 0) Hydra.notifications.Send("Spawn Dummy", $"Spawned {spawned} dumm{(spawned == 1 ? "y" : "ies")} {label}.", 5);
		}

		// Turns every dummy into a copy of the current "Copy of" pick (Everyone mixes them), each one reappearing
		// where it stood. Used when "Copy of" changes: a dummy's look comes from the player it was spawned from,
		// so the only way to change it is to replace it.
		public static void RespawnAll()
		{
			Prune();
			Respawn(new List<PlayerControl>(dummies), true);
		}

		// Starting a mode that keeps its own set of dummies (Formation, Pattern, Surround All) with one player picked in
		// "Copy of": the dummies that are copies of someone else are replaced with copies of the pick, where they stood.
		// With Everyone picked, any copy fits, so nothing changes.
		public static void RespawnOthers()
		{
			if(spawnMix) return;
			PlayerControl source = SpawnSource();
			if(source == null) return;

			Prune();
			List<PlayerControl> others = new List<PlayerControl>();
			foreach(PlayerControl dummy in dummies)
			{
				if(dummy != null && dummy.PlayerId != source.PlayerId) others.Add(dummy);
			}
			Respawn(others, false);
		}

		private static void Respawn(List<PlayerControl> toReplace, bool notifyBusy)
		{
			if(toReplace.Count == 0 || !SpawningAllowed || !CanUse("Spawn Dummy")) return;
			if(IsSpawning || DummyOutfits.Running)
			{
				if(notifyBusy) Hydra.notifications.Send("Spawn Dummy", "Still spawning the last batch, pick again once it's done.");
				return;
			}

			List<Vector2> spots = new List<Vector2>();
			foreach(PlayerControl dummy in toReplace) spots.Add(dummy.transform.position);

			IsSpawning = true;
			AmongUsClient.Instance.StartCoroutine(RespawnRoutine(toReplace, spots, routineEpoch).WrapToIl2Cpp());
		}

		private static IEnumerator RespawnRoutine(List<PlayerControl> toReplace, List<Vector2> spots, int epoch)
		{
			IEnumerator despawn = DespawnListRoutine(toReplace, epoch, false);
			while(despawn.MoveNext()) yield return despawn.Current;
			if(epoch != routineEpoch) yield break;

			// Random Looks: automatic spawning fills the gaps by itself, each with its own look
			if(DummyOutfits.Active && DummyMover.ManagesDummyCount) yield break;

			// The despawn just cleared IsSpawning; take it back before anything else can start spawning
			IsSpawning = true;
			string label = spawnMix ? "of different players" : $"of {SpawnSource()?.Data?.PlayerName}";
			int next = 0;
			IEnumerator spawn = SpawnManyRoutine(SpawnSource, spots.Count, _ => next < spots.Count ? spots[next++] : (Vector2?)null, true, epoch, label, false);
			while(spawn.MoveNext()) yield return spawn.Current;
		}

		// Removes the `count` most recently spawned dummies (automatic spawning uses it to trim extras), spaced out
		// like spawning so a big trim doesn't flood the server
		public static void DespawnNewest(int count)
		{
			if(count <= 0 || IsSpawning || !CanUse("Despawn Dummies")) return;
			IsSpawning = true;
			AmongUsClient.Instance.StartCoroutine(DespawnNewestRoutine(count, routineEpoch, false).WrapToIl2Cpp());
		}

		private static IEnumerator DespawnNewestRoutine(int count, int epoch, bool notify)
		{
			// The newest `count`, newest first
			Prune();
			List<PlayerControl> toRemove = new List<PlayerControl>();
			for(int k = dummies.Count - 1; k >= 0 && toRemove.Count < count; k--) toRemove.Add(dummies[k]);
			return DespawnListRoutine(toRemove, epoch, notify);
		}

		// Removes the given dummies in order. One that fails is skipped (and kept, so it still shows up), so it can't
		// block the ones behind it.
		private static IEnumerator DespawnListRoutine(List<PlayerControl> toRemove, int epoch, bool notify)
		{
			int removed = 0;
			bool failed = false;
			int next = 0;
			while(next < toRemove.Count && !failed && epoch == routineEpoch)
			{
				if(AmongUsClient.Instance == null) break;

				try
				{
					int perMessage = PackLimit(DespawnsPerMessage);
					BatchedMessage batch = new BatchedMessage();
					List<NetTransformLeftover> leftovers = new List<NetTransformLeftover>();
					for(int packed = 0; packed < perMessage && next < toRemove.Count; next++)
					{
						PlayerControl dummy = toRemove[next];
						if(dummy == null || !dummies.Contains(dummy)) continue;
						if(!QueueDespawn(dummy, batch, leftovers)) continue;
						dummies.Remove(dummy);
						packed++;
						removed++;
					}
					batch.FinishBatch();
					FinishDespawns(leftovers);
				}
				catch(System.Exception e)
				{
					Hydra.Log.LogError($"Failed to despawn dummies: {e}");
					failed = true;
				}

				yield return Effects.Wait(MessageInterval);
			}

			if(epoch != routineEpoch) yield break;
			IsSpawning = false;
			if(notify) Hydra.notifications.Send("Despawn Dummies", $"Despawned {removed} dumm{(removed == 1 ? "y" : "ies")}.", 5);
		}

		// Spawns a copy of `source` at `spot`, or where we stand
		public static bool Spawn(PlayerControl source, bool notify = true, Vector2? spot = null)
		{
			if(!CanUse("Spawn Dummy")) return false;

			if(!SpawningAllowed)
			{
				if(notify) Hydra.notifications.Send("Spawn Dummy", "Wait for the intro to finish: dummies present while the game starts freeze it.");
				return false;
			}

			if(PlayerControl.LocalPlayer == null || source == null || source.Data == null)
			{
				Hydra.notifications.Send("Spawn Dummy", "You need to be in a lobby or a game to spawn a dummy.");
				return false;
			}

			bool hide = discreet && !spot.HasValue;
			BatchedMessage batch = new BatchedMessage();
			PlayerControl dummy = Create(source, spot, batch, hide);
			batch.FinishBatch();
			if(dummy == null) return false;

			if(notify) Hydra.notifications.Send("Spawn Dummy", $"Spawned a dummy of {source.Data.PlayerName}{(hide ? " off the map (pick a mode to bring it in)" : "")}.", 5);
			return true;
		}

		// Makes the body and queues its spawn into `batch` (the caller sends it). null if it couldn't be made.
		// `hide` with no spot: spawn it off the map (discreet spawning)
		private static PlayerControl Create(PlayerControl source, Vector2? spot, BatchedMessage batch, bool hide = false)
		{
			PlayerControl local = PlayerControl.LocalPlayer;
			if(local == null || source == null || source.Data == null) return null;

			hide &= !spot.HasValue;
			if(hide) spot = HiddenSpot;

			// Create it where we stand. The spawn message sends the Rigidbody2D's position, which only matches the
			// transform from the start if the object is instantiated there (setting transform.position afterwards
			// isn't synced to the body until the next physics step, after the spawn has gone out)
			Vector3 position = spot.HasValue ? new Vector3(spot.Value.x, spot.Value.y, local.transform.position.z) : local.transform.position;
			PlayerControl dummy = Object.Instantiate(AmongUsClient.Instance.PlayerPrefab, position, Quaternion.identity);
			// The serialized PlayerId is what links this body to the source's player info on every client
			dummy.PlayerId = source.PlayerId;
			if(dummy.NetTransform != null && dummy.NetTransform.body != null) dummy.NetTransform.body.position = position;

			batch.QueueSpawn(dummy, (int)network.Constants.OwnerIds.Host, SpawnFlags.None);

			// The dummy stands still. DummyBehaviour stays off: it would cast meeting votes as the source player
			if(dummy.NetTransform != null) dummy.NetTransform.enabled = false;
			DummyBehaviour behaviour = dummy.GetComponent<DummyBehaviour>();
			if(behaviour != null) behaviour.enabled = false;

			dummies.Add(dummy);
			if(hide)
			{
				hidden.Add(dummy);
				neverBroughtIn.Add(dummy);
			}
			return dummy;
		}

		// Copies can't come into a match. When the game starts, the intro cutscene only plays once every body in
		// PlayerControl.AllPlayerControls has been given a role (PlayerControl.CoSetRole checks roleAssigned on all
		// of them before calling HudManager.CoShowIntro). A copy never gets one, and giving it one would overwrite the
		// copied player's role, since the role lives in the shared player info. The result was a black screen for
		// everyone. So the host removes them right before the start message goes out; the despawns reach every
		// client first.
		[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.StartGame))]
		private static class DespawnBeforeGameStart
		{
			private static void Prefix()
			{
				if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;

				// Stop anything still spawning, and keep automatic spawning from bringing dummies back until the
				// intro is over
				StopRoutines();
				gameStarting = true;
				gameStartingSince = Time.realtimeSinceStartup;

				Prune();
				if(dummies.Count == 0) return;

				int count = DespawnTracked();
				Hydra.notifications.Send("Dummies", $"Removed {count} dumm{(count == 1 ? "y" : "ies")} before the game started, since it would freeze the game.", 5);
			}
		}

		[HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
		private static class IntroFinished
		{
			private static void Postfix()
			{
				gameStarting = false;
			}
		}

		// Stops any spawning, turns off the modes that would spawn them straight back, and removes every dummy,
		// spaced out like spawning so a big lobby of them doesn't go out as one burst
		public static void DespawnAll()
		{
			if(!CanUse("Despawn Dummies")) return;

			StopRoutines();
			bool stoppedSomething = DummyMover.StopEverything();

			Prune();
			if(dummies.Count == 0)
			{
				Hydra.notifications.Send("Despawn Dummies", "There are no dummies to despawn.", 5);
				return;
			}

			if(stoppedSomething) Hydra.notifications.Send("Despawn Dummies", "Turned dummy movement and hands off, so they don't spawn back.", 5);

			IsSpawning = true;
			AmongUsClient.Instance.StartCoroutine(DespawnNewestRoutine(dummies.Count, routineEpoch, true).WrapToIl2Cpp());
		}

		private static int DespawnTracked()
		{
			// Packed a few per message, all sent now: these must reach everyone before the start message does
			int count = 0;
			PlayerControl[] all = dummies.ToArray();
			int perMessage = PackLimit(DespawnsPerMessage);
			for(int start = 0; start < all.Length; start += perMessage)
			{
				BatchedMessage batch = new BatchedMessage();
				List<NetTransformLeftover> leftovers = new List<NetTransformLeftover>();
				for(int k = start; k < all.Length && k < start + perMessage; k++)
				{
					// Keep any that failed, so they still show up and can be retried
					if(QueueDespawn(all[k], batch, leftovers))
					{
						dummies.Remove(all[k]);
						count++;
					}
				}
				batch.FinishBatch();
				FinishDespawns(leftovers);
			}

			return count;
		}

		// What's left to drop from our net object list once a despawn batch has gone out
		private struct NetTransformLeftover
		{
			public PlayerControl dummy;
			public CustomNetworkTransform netTransform;
		}

		private static void FinishDespawns(List<NetTransformLeftover> leftovers)
		{
			// QueueDespawn only drops PlayerPhysics from our own net object list; drop the other two as well so
			// the host never tries to serialize a destroyed object. The player info is the source player's own,
			// so it is left alone.
			foreach(NetTransformLeftover leftover in leftovers)
			{
				try
				{
					if(leftover.dummy != null) AmongUsClient.Instance.RemoveNetObject(leftover.dummy);
					if(leftover.netTransform != null) AmongUsClient.Instance.RemoveNetObject(leftover.netTransform);
				}
				catch(System.Exception e)
				{
					Hydra.Log.LogError($"Failed to finish despawning dummy: {e}");
				}
			}
		}

		// Queues `dummy`'s despawn into `batch`; the caller sends it, then calls FinishDespawns with `leftovers`
		private static bool QueueDespawn(PlayerControl dummy, BatchedMessage batch, List<NetTransformLeftover> leftovers)
		{
			if(dummy == null) return false;

			try
			{
				// The vanilla anticheat flags despawning PlayerControl net objects, so despawn PlayerPhysics instead.
				// They share one GameObject, so the PlayerControl and its network transform go with it. Stop those two
				// from sending their own despawns when the GameObject is destroyed.
				dummy.DespawnOnDestroy = false;
				CustomNetworkTransform netTransform = dummy.NetTransform;
				if(netTransform != null) netTransform.DespawnOnDestroy = false;
				batch.QueueDespawn(dummy.MyPhysics);
				leftovers.Add(new NetTransformLeftover { dummy = dummy, netTransform = netTransform });
				return true;
			}
			catch(System.Exception e)
			{
				Hydra.Log.LogError($"Failed to despawn dummy: {e}");
				return false;
			}
		}

		// Called when we leave the lobby: the dummies are gone with it
		public static void Reset()
		{
			StopRoutines();
			gameStarting = false;
			dummies.Clear();
			hidden.Clear();
			neverBroughtIn.Clear();
			reserved.Clear();
			DummyMover.Reset();
			DummyActions.Reset();
			DummyOutfits.Reset();
			ui.sections.DummiesSection.StopTyping();
		}

		private static void Prune()
		{
			dummies.RemoveAll(d => d == null);
			if(hidden.Count > 0) hidden.RemoveWhere(d => d == null || !dummies.Contains(d));
			if(reserved.Count > 0) reserved.RemoveWhere(d => d == null || !dummies.Contains(d));
			if(neverBroughtIn.Count > 0) neverBroughtIn.RemoveWhere(d => d == null || !dummies.Contains(d));
		}

		private static bool CanUse(string title)
		{
			if(AmongUsClient.Instance == null || GameData.Instance == null)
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
