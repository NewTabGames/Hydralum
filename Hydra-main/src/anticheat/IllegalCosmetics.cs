using HarmonyLib;
using InnerNet;
using System.Collections.Generic;

namespace HydraMenu.anticheat
{
	// Flags players wearing cosmetics they can't legitimately have:
	//  - PlatformExclusive: items locked to one or more platforms (e.g. the PlayStation-only "Geoff" mask /
	//    "Clank" pet, or the Xbox + Microsoft-Store "Guilty Spark" pet). They're legit on an allowed platform,
	//    but a player wearing one on ANY OTHER platform modded it in.
	//  - AlwaysIllegal: items impossible on every platform - the free Twitch "Glitch" pet (pet_test), plus any
	//    dev / removed cosmetics. Add ids here.
	// A match trips the anticheat (flag + blacklist, plus a kick when we're host). Ids are the game's internal
	// product ids - exactly the string shown in a saved outfit, e.g. "hat_geoff", "pet_clank".
	internal class IllegalCosmetics
	{
		// Value = the set of platforms the cosmetic can legitimately appear on. Worn on anything else = modded in.
		public static readonly Dictionary<string, Platforms[]> PlatformExclusive = new Dictionary<string, Platforms[]>
		{
			{ "hat_geoff", new[] { Platforms.Playstation } }, // "Geoff" mask (visor slot) - PlayStation exclusive
			{ "pet_clank", new[] { Platforms.Playstation } }, // Ratchet & Clank "Clank" pet - PlayStation exclusive
			// 343 "Guilty Spark" pet - free Among Us x Halo collab reward, Xbox + Microsoft Store only. Legit on
			// an Xbox console OR the Microsoft Store (Win10) PC build; on Steam/Epic/itch/mobile/PlayStation it
			// was modded in. ProductId from the addressables catalog (preview key "pet_GuiltySparkPreviewData").
			{ "pet_GuiltySpark", new[] { Platforms.Xbox, Platforms.StandaloneWin10 } },
		};

		public static readonly HashSet<string> AlwaysIllegal = new HashSet<string>
		{
			// The Twitch "Glitch" pet (Glitch is Twitch's mascot). Its internal ProductId is literally
			// "pet_test": the old test-pet slot was repurposed for the free Twitch Rivals 2020 drop. Confirmed
			// from the game's addressables catalog - the only pet whose preview key is "pet_testPreviewData" is
			// Assets/Cosmetics/Pets/GlitchPet/Glitch (ReferenceData Glitch.asset), and there is no separate
			// test-pet asset. It was PC-only, time-limited and claimed by very few, so a wearer is treated as
			// having modded it in - flagged regardless of platform (per user policy).
			"pet_test",
		};

		// Flags one cosmetic slot if its id is illegal. Platform-exclusive ids only flag off their platform.
		public static void CheckId(PlayerControl player, string cosmeticId, string slot)
		{
			if(!Anticheat.Enabled || !Anticheat.CheckIllegalCosmetics) return;
			if(player == null || player.Data == null || string.IsNullOrEmpty(cosmeticId)) return;

			if(AlwaysIllegal.Contains(cosmeticId))
			{
				if(FirstReport(player, cosmeticId))
					Anticheat.Flag(player, $"{player.Data.PlayerName} is wearing an illegal {slot} ({cosmeticId}) that cannot be obtained legitimately.");
				return;
			}

			if(PlatformExclusive.TryGetValue(cosmeticId, out Platforms[] allowedPlatforms))
			{
				ClientData client = AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClientFromCharacter(player) : null;

				// If we can't resolve the player's platform, don't guess - a wrong guess would false-flag a
				// legitimate console/store player.
				if(client == null || client.PlatformData == null) return;

				Platforms platform = client.PlatformData.Platform;
				if(System.Array.IndexOf(allowedPlatforms, platform) >= 0) return; // legit on one of its platforms

				if(!FirstReport(player, cosmeticId)) return;
				string allowed = string.Join("/", allowedPlatforms);
				Anticheat.Flag(player, $"{player.Data.PlayerName} is wearing a {allowed}-exclusive {slot} ({cosmeticId}) on {platform}, which cannot be obtained there.");
			}
		}

		// The lobby re-scan below checks every outfit every couple of seconds, and Anticheat.Flag notifies on every
		// call, so the same player + item used to spam the notification. Report each player + item once per lobby
		// (the key includes the lobby's GameId, so a new lobby reports again).
		private static readonly HashSet<string> _reported = new HashSet<string>();

		private static bool FirstReport(PlayerControl player, string cosmeticId)
		{
			string who = !string.IsNullOrEmpty(player.Data.Puid) ? player.Data.Puid
				: !string.IsNullOrEmpty(player.Data.FriendCode) ? player.Data.FriendCode
				: player.PlayerId.ToString();
			int gameId = AmongUsClient.Instance != null ? AmongUsClient.Instance.GameId : 0;
			return _reported.Add($"{gameId}|{who}|{cosmeticId}");
		}

		// Scans every cosmetic slot of a player's current outfit.
		public static void CheckOutfit(PlayerControl player)
		{
			if(!Anticheat.Enabled || !Anticheat.CheckIllegalCosmetics) return;
			if(player == null || player.Data == null) return;

			var outfit = player.Data.DefaultOutfit;
			if(outfit == null) return;

			CheckId(player, outfit.HatId, "hat");
			CheckId(player, outfit.VisorId, "visor");
			CheckId(player, outfit.SkinId, "skin");
			CheckId(player, outfit.PetId, "pet");
		}

		// Catches players already wearing an illegal cosmetic when they spawn / when we join the lobby (the
		// cosmetic comes in via GameData, not an RPC, so the per-RPC checks below wouldn't see it).
		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.Start))]
		class IllegalCosmeticStart
		{
			static void Postfix(PlayerControl __instance)
			{
				try { CheckOutfit(__instance); } catch { }
			}
		}

		// The on-spawn scan above can run BEFORE a remote player's outfit (PetId/HatId/...) has arrived: a
		// player who JOINS a lobby already wearing an illegal cosmetic and never re-equips it would be missed
		// by both that scan AND the per-RPC SetXStr checks (which only fire on a mid-lobby change). This
		// throttled re-scan closes the gap - it re-checks each player's outfit a couple of seconds apart until
		// the data is present and they're caught. FirstReport de-dupes, so a flagged player is recorded/notified
		// once per lobby no matter how many times we re-scan. It also means platform-exclusive checks run once
		// the client/platform data is available, not just at the (too-early) Start.
		//
		// LOBBY-ONLY: outfits can only be changed in the pre-game lobby, so once a match starts there's nothing
		// new to find (anyone illegal was already caught in the lobby and the flag persists across the game).
		// Gating on LobbyBehaviour.Instance keeps this off the per-frame path entirely during actual gameplay.
		private static readonly Dictionary<byte, float> _lastRescan = new Dictionary<byte, float>();
		private const float RescanIntervalSeconds = 2.0f;

		// Whether we're in the lobby, looked up once per physics tick instead of once per player
		private static float _lobbyCheckedAt = -1f;
		private static bool _inLobby;

		private static bool InLobby()
		{
			float tick = UnityEngine.Time.fixedTime;
			if(tick != _lobbyCheckedAt)
			{
				_lobbyCheckedAt = tick;
				_inLobby = LobbyBehaviour.Instance != null;
			}
			return _inLobby;
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
		class IllegalCosmeticRescan
		{
			static void Postfix(PlayerControl __instance)
			{
				try
				{
					if(!Anticheat.Enabled || !Anticheat.CheckIllegalCosmetics) return;
					if(!InLobby()) return; // only the lobby lets you change your outfit
					if(__instance == null) return;

					byte id = __instance.PlayerId;
					float now = UnityEngine.Time.unscaledTime;
					if(_lastRescan.TryGetValue(id, out float last) && now - last < RescanIntervalSeconds) return;
					if(__instance.Data == null || __instance.AmOwner) return;
					_lastRescan[id] = now;

					CheckOutfit(__instance);
				}
				catch { }
			}
		}
	}
}
