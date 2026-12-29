using BepInEx.Unity.IL2CPP.Utils.Collections;
using HydraMenu.anticheat;
using HydraMenu.network;
using System.Collections;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Dummies with their own colour and clothes (copies of us, so they still carry our name).
	//
	// A body draws its look from the player info once, shortly after it spawns, and later changes to the info only redraw
	// the body the change was sent to. So we put an outfit on ourselves, spawn a dummy while wearing it, and change
	// back once every client has drawn it: the dummy keeps the outfit. Dressing the dummy directly doesn't work, the
	// server doesn't pass a dummy's SetColor / SetHat / ... on to the others (tested 2026-12-28).
	//
	// Someone who joins afterwards draws the dummies from our real outfit, so they see plain copies.
	internal static class DummyOutfits
	{
		private struct Look
		{
			public int color;
			public string hat, skin, visor, pet;
		}

		private static readonly System.Random random = new System.Random();

		public static bool Running { get; private set; }
		private static int epoch = 0;
		private static bool stopped = false;

		// The toggle in the Dummies tab: Spawn Dummy gives every dummy its own look
		public static bool enabled = false;

		// On, and "Copy of" is us: the looks come from changing our own outfit, so only copies of us can have them
		public static bool Active => enabled && !DummySpawner.spawnMix && PlayerControl.LocalPlayer != null && DummySpawner.SpawnSource() == PlayerControl.LocalPlayer;

		// How long we wear each outfit. Clients draw a new body a few frames after it arrives, so when this is short a dummy
		// is drawn in an outfit from a little later on. That still gives each its own look, except the last few, which
		// would all get the final outfit: so we keep changing outfits for TailTime after the last one.
		// Short waits don't look right for everyone though: a phone may receive several messages at once, and every dummy that arrives in one
		// go gets the same look (0 to 30 ms was fine on PC, but most dummies matched on a phone, 2026-12-28).
		public static float wearTime = 0.25f;
		private const float TailTime = 0.15f;
		private const int MaxTailOutfits = 10;

		public static void Reset()
		{
			epoch++;
			Running = false;
		}

		// Despawn All, or the game starting: no more dummies, and back into our own outfit
		public static void Stop()
		{
			stopped = true;
		}

		private static bool CanSpawn => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && DummySpawner.SpawningAllowed
			&& PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null;

		public static void SpawnRandom(int count)
		{
			const string title = "Random Looks";
			if(!CanSpawn)
			{
				Hydra.notifications.Send(title, "You need to be the host of a lobby to use this.");
				return;
			}
			if(Running || DummySpawner.IsSpawning)
			{
				Hydra.notifications.Send(title, "Still busy with the last one, try again in a moment.", 4);
				return;
			}

			Running = true;
			stopped = false;
			AmongUsClient.Instance.StartCoroutine(Routine(title, count, null, null, ++epoch).WrapToIl2Cpp());
		}

		// Automatic spawning (Formation, Pattern, Surround All). `spotFor` gives each dummy its spot from its index, like
		// in DummySpawner.SpawnMany. All of them go in one run, so we only change back once; `wanted` is asked before each
		// dummy and ends the run when the mode or its number changed.
		public static void SpawnAuto(int count, System.Func<int, Vector2?> spotFor, System.Func<bool> wanted)
		{
			if(count <= 0 || !CanSpawn || Running || DummySpawner.IsSpawning) return;

			Running = true;
			stopped = false;
			AmongUsClient.Instance.StartCoroutine(Routine(null, count, spotFor, wanted, ++epoch).WrapToIl2Cpp());
		}

		private static IEnumerator Routine(string title, int count, System.Func<int, Vector2?> spotFor, System.Func<bool> wanted, int myEpoch)
		{
			Look original = Current();
			int spawned = 0;
			for(int i = 0; i < count && !stopped && myEpoch == epoch && CanSpawn; i++)
			{
				if(!SpawnRandomLook(i, spotFor, wanted)) break;
				spawned++;
				// 0 = the next frame
				if(wearTime > 0f) yield return Effects.Wait(wearTime);
				else yield return null;
			}

			float tailEnd = Time.realtimeSinceStartup + TailTime;
			for(int i = 0; i < MaxTailOutfits && wearTime < TailTime && Time.realtimeSinceStartup < tailEnd && spawned > 0 && !stopped && myEpoch == epoch; i++)
			{
				if(!WearRandom()) break;
				if(wearTime > 0f) yield return Effects.Wait(wearTime);
				else yield return null;
			}

			// The last one always gets the full time, or it would end up in our real outfit
			if(wearTime < 0.25f && !stopped) yield return Effects.Wait(0.25f - wearTime);

			// Left the lobby: there's nothing to change back
			if(myEpoch != epoch) yield break;
			Running = false;
			Wear(original);
			if(title != null && spawned > 0) Hydra.notifications.Send(title, $"Spawned {spawned} dumm{(spawned == 1 ? "y" : "ies")} with random looks.", 5);
		}

		private static bool WearRandom()
		{
			try { return Wear(RandomLook()); }
			catch(System.Exception e)
			{
				Hydra.Log.LogError($"Failed to pick an outfit: {e}");
				return false;
			}
		}

		// An error must not kill the routine, or we'd be left in the dummy's outfit
		private static bool SpawnRandomLook(int index, System.Func<int, Vector2?> spotFor, System.Func<bool> wanted)
		{
			try
			{
				if(wanted != null && !wanted()) return false;
				if(!Wear(RandomLook())) return false;

				Vector2 here = PlayerControl.LocalPlayer.transform.position;
				if(spotFor != null) return DummySpawner.Spawn(PlayerControl.LocalPlayer, false, spotFor(DummySpawner.Count) ?? here);

				// Side by side in rows of ten, so they don't stack. Discreet spawning picks its own spot.
				Vector2? spot = DummySpawner.discreet ? null : here + new Vector2(0.8f * (index % 10 + 1), -0.8f * (index / 10));
				return DummySpawner.Spawn(PlayerControl.LocalPlayer, false, spot);
			}
			catch(System.Exception e)
			{
				Hydra.Log.LogError($"Failed to spawn a dressed dummy: {e}");
				return false;
			}
		}

		private static Look Current()
		{
			NetworkedPlayerInfo.PlayerOutfit outfit = PlayerControl.LocalPlayer.Data.DefaultOutfit;
			return new Look { color = outfit.ColorId, hat = outfit.HatId, skin = outfit.SkinId, visor = outfit.VisorId, pet = outfit.PetId };
		}

		private static bool Wear(Look look)
		{
			try
			{
				PlayerControl me = PlayerControl.LocalPlayer;
				if(me == null || me.Data == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return false;

				NetworkedPlayerInfo.PlayerOutfit outfit = me.Data.DefaultOutfit;
				BatchedMessage batch = new BatchedMessage();
				// Colour first: clothes are tinted with the colour in the player info at that moment
				batch.QueueSetColor(me, (byte)look.color);
				batch.QueueSetHatStr(me, look.hat, ++outfit.HatSequenceId);
				batch.QueueSetSkinStr(me, look.skin, ++outfit.SkinSequenceId);
				batch.QueueSetVisorStr(me, look.visor, ++outfit.VisorSequenceId);
				batch.QueueSetPetStr(me, look.pet, ++outfit.PetSequenceId);
				batch.FinishBatch();
				return true;
			}
			catch(System.Exception e)
			{
				Hydra.Log.LogError($"Failed to change our outfit: {e}");
				return false;
			}
		}

		private static Look RandomLook()
		{
			HatManager all = HatManager.Instance;
			return new Look
			{
				color = random.Next(Palette.PlayerColors.Length),
				hat = Pick(all.allHats.Length, i => all.allHats[i].ProductId),
				skin = Pick(all.allSkins.Length, i => all.allSkins[i].ProductId),
				visor = Pick(all.allVisors.Length, i => all.allVisors[i].ProductId),
				pet = Pick(all.allPets.Length, i => all.allPets[i].ProductId)
			};
		}

		// A random cosmetic, never one that other players' anticheat would flag us for
		private static string Pick(int count, System.Func<int, string> idAt)
		{
			for(int tries = 0; tries < 20; tries++)
			{
				string id = idAt(random.Next(count));
				if(!string.IsNullOrEmpty(id) && !IllegalCosmetics.AlwaysIllegal.Contains(id) && !IllegalCosmetics.PlatformExclusive.ContainsKey(id)) return id;
			}
			return idAt(0);
		}
	}
}
