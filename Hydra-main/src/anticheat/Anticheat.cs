using AmongUs.InnerNet.GameDataMessages;
using HarmonyLib;
using Hazel;
using HydraMenu.anticheat.gamedata;
using HydraMenu.anticheat.rpc;
using System;
using System.Collections.Generic;

namespace HydraMenu.anticheat
{
	internal class Anticheat
	{
		public static bool Enabled { get; set; } = true;

		public static readonly Dictionary<GameDataTypes, GameDataCheck> GameDataHandlers = new Dictionary<GameDataTypes, GameDataCheck>()
		{
			{ GameDataTypes.DespawnFlag, new Despawn() },
			{ GameDataTypes.SceneChangeFlag, new SceneChange() },
			{ GameDataTypes.ReadyFlag, new ClientReady() }
		};

		public static readonly Dictionary<RpcCalls, RpcCheck> RpcHandlers = new Dictionary<RpcCalls, RpcCheck>()
		{
			// RPC handlers in this dictionary should be sorted by their RPC ID
			{ RpcCalls.PlayAnimation, new PlayAnimation() },
			{ RpcCalls.CompleteTask, new CompleteTask() },
			{ RpcCalls.Exiled, new Exiled() },
			{ RpcCalls.CheckName, new CheckName() },
			{ RpcCalls.SetName, new SetName() },
			{ RpcCalls.SetColor, new SetColor() },
			{ RpcCalls.ReportDeadBody, new ReportDeadBody() },
			{ RpcCalls.MurderPlayer, new HostBroadcastRpc(RpcCalls.MurderPlayer, true) },
			{ RpcCalls.SendChat, new SendChat() },
			{ RpcCalls.SetScanner, new SetScanner() },
			{ RpcCalls.SetStartCounter, new SetStartCounter() },
			{ RpcCalls.EnterVent, new EnterVent() },
			{ RpcCalls.ExitVent, new ExitVent() },
			{ RpcCalls.SnapTo, new SnapTo() },
			{ RpcCalls.AddVote, new AddVote() },
			{ RpcCalls.CloseDoorsOfType, new CloseDoorsOfType() },
			{ RpcCalls.ClimbLadder, new ClimbLadder() },
			{ RpcCalls.UsePlatform, new UsePlatform() },
			{ RpcCalls.SendQuickChat, new SendQuickChat() },
			{ RpcCalls.UpdateSystem, new UpdateSystem() },
			{ RpcCalls.SetLevel, new SetLevel() },
			{ RpcCalls.SetHatStr, new SetHatStr() },
			{ RpcCalls.SetSkinStr, new SetSkinStr() },
			{ RpcCalls.SetVisorStr, new SetVisorStr() },
			{ RpcCalls.SetPetStr, new SetPetStr() },
			{ RpcCalls.SetRole, new HostBroadcastRpc(RpcCalls.SetRole) },
			{ RpcCalls.ProtectPlayer, new HostBroadcastRpc(RpcCalls.ProtectPlayer) },
			{ RpcCalls.Shapeshift, new HostBroadcastRpc(RpcCalls.Shapeshift) },
			{ RpcCalls.CheckMurder, new CheckMurder() },
			{ RpcCalls.CheckProtect, new CheckProtect() },
			{ RpcCalls.Pet, new Pet() },
			{ RpcCalls.UseZipline, new HostBroadcastRpc(RpcCalls.UseZipline, true) },
			{ RpcCalls.CheckShapeshift, new RoleAbilityRequest(RpcCalls.CheckShapeshift, AmongUs.GameOptions.RoleTypes.Shapeshifter) },
			{ RpcCalls.RejectShapeshift, new HostBroadcastRpc(RpcCalls.RejectShapeshift) },
			{ RpcCalls.CheckVanish, new RoleAbilityRequest(RpcCalls.CheckVanish, AmongUs.GameOptions.RoleTypes.Phantom) },
			{ RpcCalls.StartVanish, new HostBroadcastRpc(RpcCalls.StartVanish) },
			{ RpcCalls.CheckAppear, new RoleAbilityRequest(RpcCalls.CheckAppear, AmongUs.GameOptions.RoleTypes.Phantom) },
			{ RpcCalls.StartAppear, new HostBroadcastRpc(RpcCalls.StartAppear) }
		};

		public static bool CheckSpoofedPlatforms { get; set; } = true;

		// Flag players wearing cosmetics that can't be obtained legitimately (see IllegalCosmetics).
		public static bool CheckIllegalCosmetics { get; set; } = true;

		// Block and notify when someone calls a sabotage while a meeting is active. Toggleable - part of the
		// UpdateSystem check.
		public static bool FlagSabotageInMeeting { get; set; } = true;

		// Block a door close while a meeting is active. The CloseDoorsOfType RPC has no sender, so this can
		// only block + notify - it can't flag/blacklist anyone. Toggleable - part of the CloseDoorsOfType check.
		public static bool BlockDoorCloseInMeeting { get; set; } = true;

		public enum Punishments
		{
			None,
			Kick,
			ErrorKick,
			Ban
		}

		public static float NotificationDuration = 10.0f;

		public static Punishments punishment = Punishments.None;
		public static bool sendNotification = true;
		public static bool discardRpc = true;

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc))]
		class OnPlayerControlRPC
		{
			static bool Prefix(PlayerControl __instance, byte callId, MessageReader reader)
			{
				return HandleRpc(typeof(PlayerControl), __instance, (RpcCalls)callId, reader);
			}
		}

		[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleRpc))]
		class OnPlayerPhysicsRPC
		{
			static bool Prefix(PlayerPhysics __instance, byte callId, MessageReader reader)
			{
				return HandleRpc(typeof(PlayerPhysics), __instance.myPlayer, (RpcCalls)callId, reader);
			}
		}

		[HarmonyPatch(typeof(CustomNetworkTransform), nameof(CustomNetworkTransform.HandleRpc))]
		class OnNetTransformRPC
		{
			static bool Prefix(CustomNetworkTransform __instance, byte callId, MessageReader reader)
			{
				return HandleRpc(typeof(CustomNetworkTransform), __instance.myPlayer, (RpcCalls)callId, reader);
			}
		}

		[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.HandleRpc))]
		class OnShipStatusRPC
		{
			static bool Prefix(byte callId, MessageReader reader)
			{
				return HandleRpc(typeof(ShipStatus), null, (RpcCalls)callId, reader);
			}
		}

		private static bool HandleRpc(Type sourceNetObj, PlayerControl player, RpcCalls rpc, MessageReader reader)
		{
			// Fingerprint the sending client on every RPC across all patched player-owned net objects
			// (PlayerControl / PlayerPhysics / CustomNetworkTransform), before the anticheat may discard it.
			// ShipStatus passes a null player, which Observe ignores. reader lets Observe read a handshake payload.
			ModDetection.Observe(player, (byte)rpc, reader);

			RpcHandlers.TryGetValue(rpc, out RpcCheck rpcCheck);
			if(!Enabled || rpcCheck == null || !rpcCheck.Enabled) return true;

			if(sourceNetObj != rpcCheck.GetExpectedNetObject())
			{
				// Received an RPC that should've been sent for a different net object, some sort of exploit attempt?
				return false;
			}

			if(Whitelist.IsWhitelisted(player)) return true;

			// Only we, the host, should be sending host-only RPCs
			if(player != null && AmongUsClient.Instance.AmHost && rpcCheck.IsHostOnly())
			{
				Flag(player, $"{player.Data.PlayerName} sent the {rpc} RPC while non-host.");
				RejectedVanishEsp.OnRejected(player, rpc); // everyone else still gets a rejected StartVanish - show "VANISHED"
				return false;
			}

			int oldReadPosition = reader.Position;

			bool isValid = rpcCheck.Validate(player, reader);

			// Put the read position back to its previous spot to not mess up the HandleRpc function or other patches
			reader.Position = oldReadPosition;

			// A non-host client is not authoritative. Discarding an RPC the host has already accepted
			// (e.g. an Oxygen/Reactor sabotage) does not stop it - it only desyncs us and hides the
			// sabotage so we can't see or fix it. Let non-host apply it and stay in sync; only the
			// host, who can actually punish, blocks invalid RPCs.
			if(isValid || !discardRpc) return true;
			return AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost;
		}

		public static bool HandleGameData(GameDataTypes type, MessageReader reader)
		{
			GameDataHandlers.TryGetValue(type, out GameDataCheck gameDataCheck);
			if(!Enabled || gameDataCheck == null || !gameDataCheck.Enabled) return true;

			int oldReadPosition = reader.Position;

			bool isValid = gameDataCheck.Validate(reader);

			// Put the read position back to its previous spot
			reader.Position = oldReadPosition;

			// Same as HandleRpc: only the authoritative host discards; non-host stays in sync.
			if(isValid || !discardRpc) return true;
			return AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost;
		}

		public static void Flag(PlayerControl player, string reason, bool shouldPunish = true)
		{
			// Sanity check, make sure that we are not flagging ourselves
			// On servers without net object impersonation checks, it may be possible to send an invalid RPC on the behalf of the host
			// which would result in Hydra Anticheat flagging ourselves and banning us from our own lobby
			if(player == PlayerControl.LocalPlayer) return;
			if(Whitelist.IsWhitelisted(player)) return;

			// Remember this player on the persistent blacklist (if auto-detect is on) so they stay flagged
			// across games. This only records them locally; punishment below is unchanged.
			Blacklist.AutoFlag(player, reason);

			if(sendNotification)
			{
				Hydra.notifications.Send("Anticheat", reason, NotificationDuration);
			}

			if(AmongUsClient.Instance.AmHost && shouldPunish)
			{
				Punish(player);
			}
		}

		// For messages that can be sent in another player's name, like UpdateSystem: the player it names may be
		// innocent, so this only notifies. No punishment and no blacklist.
		public static void FlagUnverified(PlayerControl player, string reason)
		{
			if(player == PlayerControl.LocalPlayer) return;

			Flag(reason);
		}

		// If we do not know which player caused the violation
		public static void Flag(string reason)
		{
			if(sendNotification)
			{
				Hydra.notifications.Send("Anticheat", reason, NotificationDuration);
			}
		}

		private static void Punish(PlayerControl player)
		{
			switch(punishment)
			{
				case Punishments.None:
					break;

				case Punishments.Kick:
				case Punishments.ErrorKick:
					Hydra.Log.LogMessage($"{player.Data.PlayerName} was kicked by Hydra Anticheat for hacking");

					// The vanilla anticheat prevents using the ErrorKick method if the game has not started yet
					if(punishment == Punishments.Kick || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started)
					{
						AmongUsClient.Instance.KickPlayer(player.OwnerId, false);
					}
					else
					{
						// When a game starts, the host waits around ten seconds to wait for all clients to send the ClientReady game message
						// If the ten-second timer is reached without a ClientReady game message being received by the host, the host will kick the player due to timeout
						// The kick message shown to the player will explain that the player has a poor internet connection or that their device is too old
						// and in-game, players will be shown that the player left due to an error instead of being kicked
						// Any other disconnection messages other than ClientTimeout will result in the vanilla anticheat kicking us from the lobby
						AmongUsClient.Instance.SendLateRejection(player.OwnerId, DisconnectReasons.ClientTimeout);
					}
					break;

				case Punishments.Ban:
					Hydra.Log.LogMessage($"{player.Data.PlayerName} was automatically banned by Hydra Anticheat for hacking");
					AmongUsClient.Instance.KickPlayer(player.OwnerId, true);
					break;
			}
		}

		public class AnticheatConfigData
		{
			public bool AcEnabled { get; set; }
			public bool SendNotification { get; set; }
			public bool DiscardRpc { get; set; }
			public Punishments Punishment { get; set; }
			// Default true so configs saved before these existed keep the checks on after an update.
			public bool FlagSabotageInMeeting { get; set; } = true;
			public bool BlockDoorCloseInMeeting { get; set; } = true;
		}

		public static AnticheatConfigData GetConfigData()
		{
			return new AnticheatConfigData
			{
				AcEnabled = Enabled,
				SendNotification = sendNotification,
				DiscardRpc =  discardRpc,
				Punishment = punishment,
				FlagSabotageInMeeting = FlagSabotageInMeeting,
				BlockDoorCloseInMeeting = BlockDoorCloseInMeeting,
			};
		}

		public static void LoadConfigData(AnticheatConfigData configData)
		{
			if(configData == null) return;

			Enabled = configData.AcEnabled;
			sendNotification = configData.SendNotification;
			discardRpc = configData.DiscardRpc;
			punishment = configData.Punishment;
			FlagSabotageInMeeting = configData.FlagSabotageInMeeting;
			BlockDoorCloseInMeeting = configData.BlockDoorCloseInMeeting;
		}
	}
}