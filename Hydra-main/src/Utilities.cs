using AmongUs.GameOptions;
using Hazel;
using HydraMenu.modules;
using HydraMenu.network;
using InnerNet;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static HydraMenu.network.Constants;

namespace HydraMenu
{
	internal class Utilities
	{
		private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SkinData> allSkins = HatManager.Instance.allSkins;
		private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<HatData> allHats = HatManager.Instance.allHats;
		private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<VisorData> allVisors = HatManager.Instance.allVisors;
		private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<PetData> allPets = HatManager.Instance.allPets;
		private static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<NamePlateData> allNameplates = HatManager.Instance.allNamePlates;

		public static int GetRandomUnusedColor()
		{
			List<int> colors = Enumerable.Range(0, 18).ToList();

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				colors.Remove(player.Data.DefaultOutfit.ColorId);
			}

			System.Random rnd = new System.Random();

			// Some modded lobbies may have more than 18 players, which means there will not be enough unique colors for everyone
			// so we should take that edge case into account
			return colors.Count != 0 ? colors[rnd.Next(0, colors.Count)] : rnd.Next(0, 18);
		}

		public static void RandomizePlayer(bool ingame = false)
		{
			System.Random rnd = new System.Random();

			if(ingame)
			{
				PlayerControl.LocalPlayer.CmdCheckColor((byte)GetRandomUnusedColor());

				PlayerControl.LocalPlayer.RpcSetHat(allHats[rnd.Next(0, allHats.Length)].ProductId);
				PlayerControl.LocalPlayer.RpcSetVisor(allVisors[rnd.Next(0, allVisors.Length)].ProductId);
				PlayerControl.LocalPlayer.RpcSetSkin(allSkins[rnd.Next(0, allSkins.Length)].ProductId);
				PlayerControl.LocalPlayer.RpcSetPet(allPets[rnd.Next(0, allPets.Length)].ProductId);
			}
			else
			{
				AccountManager.Instance.RandomizeName();

				PlayerCustomization.EquipHat(allHats[rnd.Next(0, allHats.Length)]);
				PlayerCustomization.EquipVisor(allVisors[rnd.Next(0, allVisors.Length)]);
				PlayerCustomization.EquipSkin(allSkins[rnd.Next(0, allSkins.Length)]);
				PlayerCustomization.EquipPet(allPets[rnd.Next(0, allPets.Length)]);
				PlayerCustomization.EquipNameplate(allNameplates[rnd.Next(0, allNameplates.Length)]);
			}
		}

		public static PlayerControl GetRandomPlayer(bool excludeHost = false, bool excludeDead = false, bool excludeImposters = false, bool excludeSelf = true)
		{
			Il2CppSystem.Collections.Generic.List<PlayerControl> allPlayers = PlayerControl.AllPlayerControls;
			List<PlayerControl> validPlayers = new List<PlayerControl>();

			foreach(PlayerControl player in allPlayers)
			{
				if(
					(excludeSelf && AmongUsClient.Instance.ClientId == player.OwnerId) ||
					(excludeHost && AmongUsClient.Instance.HostId == player.OwnerId) ||
					(excludeDead && player.Data.IsDead) ||
					(excludeImposters && player.Data.Role.CanUseKillButton)
				) continue;

				validPlayers.Add(player);
			}

			if(validPlayers.Count == 0) return null;

			System.Random rnd = new System.Random();
			return validPlayers[rnd.Next(validPlayers.Count)];
		}

		public static void CopyPlayer(PlayerControl player)
		{
			NetworkedPlayerInfo.PlayerOutfit outfit = player.CurrentOutfit;

			bool hasAnticheat = IsAnticheatPresent();

			BatchedMessage batch = new BatchedMessage();

			// We cannot change the name of our player in server-authoritative lobbies, even as the host
			if(!hasAnticheat)
			{
				batch.QueueSetName(PlayerControl.LocalPlayer, outfit.PlayerName);
			}

			if(!hasAnticheat || AmongUsClient.Instance.AmHost)
			{
				batch.QueueSetColor(PlayerControl.LocalPlayer, (byte)outfit.ColorId);
			}

			batch.QueueSetNameplateStr(PlayerControl.LocalPlayer, outfit.NamePlateId, ++outfit.NamePlateSequenceId);
			batch.QueueSetHatStr(PlayerControl.LocalPlayer, outfit.HatId, ++outfit.HatSequenceId);
			batch.QueueSetVisorStr(PlayerControl.LocalPlayer, outfit.VisorId, ++outfit.VisorSequenceId);
			batch.QueueSetSkinStr(PlayerControl.LocalPlayer, outfit.SkinId, ++outfit.SkinSequenceId);
			batch.QueueSetPetStr(PlayerControl.LocalPlayer, outfit.PetId, ++outfit.PetSequenceId);

			batch.FinishBatch();
		}

		public static void AttemptStartMeeting(PlayerControl reporter, NetworkedPlayerInfo target)
		{
			Hydra.Log.LogInfo($"Attempting to start a meeting for {reporter.Data.PlayerName}");

			bool hasAnticheat = IsAnticheatPresent();

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Start Meeting", "The game must have started in order for this feature to work.");
				return;
			}

			if(AmongUsClient.Instance.AmHost)
			{
				Hydra.Log.LogInfo($"We are the host so we can directly use the StartMeeting RPC");

				if(ShipStatus.Instance == null)
				{
					Hydra.notifications.Send("Start Meeting", "There must be a valid instance of ShipStatus for this feature to work.");
				}
				else
				{
					OpenMeeting(reporter, target);
				}

				return;
			}

			Hydra.Log.LogInfo("We are not the host so we have to use the ReportDeadBody RPC");

			if(hasAnticheat && reporter != PlayerControl.LocalPlayer)
			{
				Hydra.notifications.Send("Start Meeting", "You must be the host of the lobby to make another player start a meeting.");
				return;
			}

			if(reporter.Data.IsDead)
			{
				Hydra.notifications.Send("Start Meeting", "You can only call meetings or report bodies if you are alive.");
				return;
			}

			if(hasAnticheat && target != null)
			{
				if(!target.IsDead)
				{
					Hydra.notifications.Send("Start Meeting", "You can only report bodies of players who have died in this round.");
					return;
				}

				if(!DoesDeadBodyExist(target.PlayerId))
				{
					Hydra.notifications.Send("Start Meeting", "Unable to find a dead body for this player, you can only report a player's body if they have died this round and their body has not dissolved.");
					return;
				}
			}

			reporter.CmdReportDeadBody(target);
		}

		public static void OpenMeeting(PlayerControl reporter, NetworkedPlayerInfo target)
		{
			MeetingRoomManager.Instance.AssignSelf(reporter, target);
			reporter.RpcStartMeeting(target);
			HudManager.Instance.OpenMeetingRoom(reporter);
		}

		public static bool DoesDeadBodyExist(byte playerId)
		{
			foreach(Collider2D collider in Physics2D.OverlapCircleAll(new Vector2(0, 0), 99999f, Constants.PlayersOnlyMask))
			{
				if(collider.tag != "DeadBody") continue;

				DeadBody bodyComponent = collider.GetComponent<DeadBody>();
				if(bodyComponent && bodyComponent.ParentId == playerId)
				{
					return true;
				}
			}

			return false;
		}

		public static void ShapeshiftPlayer(PlayerControl victim, PlayerControl target, bool shouldAnimate = true)
		{
			bool hasAnticheat = IsAnticheatPresent();

			if(hasAnticheat && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Shapeshift Player", "You must be the host of the lobby in order to use this feature.");
				return;
			}

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Shapeshift Player", "The game must have started for this option to work.");
				return;
			}

			if(hasAnticheat && ModuleManager.npiShim.Enabled)
			{
				Hydra.notifications.Send("Shapeshift Player", "This feature is unavailable.");
				return;
			}

			BatchedMessage batch = new BatchedMessage();

			// The vanilla anticheat will ban the host if they attempt to send the Shapeshift RPC for a player whose role is not Shapeshifter
			// To get around this, we temporarily change the player's role to Shapeshifter, make them shapeshift, and revert them back to their previous role
			if(hasAnticheat && victim.Data.RoleType != RoleTypes.Shapeshifter)
			{
				RoleTypes currentRole = victim.Data.RoleType;

				// The client that we're attempting to frame shouldn't notice anything as during role selection the SetRole RPC is sent with the canOverrideRole option set to false
				// meaning any future SetRole RPCs will be ignored unless the new role is a ghost role
				// Just in case this ever gets changed in the future, we could broadcast the SetRole RPC to a junk client ID instead of everyone to avoid the client knowing they became a Shapeshifter
				batch.QueueSetRole(victim, RoleTypes.Shapeshifter, true);
				batch.QueueShapeshift(victim, target, shouldAnimate);
				batch.QueueSetRole(victim, currentRole, true);
			}
			else
			{
				batch.QueueShapeshift(victim, target, shouldAnimate);
			}

			batch.FinishBatch();
		}

		public static MapNames GetCurrentMap()
		{
			// If Among Us has not fully loaded in yet then default to The Skeld
			if(AmongUsClient.Instance == null) return MapNames.Skeld;

			// Fall back to current map according to game options if ShipStatus does not exist
			if(ShipStatus.Instance == null)
			{
				if(AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay)
				{
					return (MapNames)AmongUsClient.Instance.TutorialMapId;
				}
				else
				{
					return (MapNames)GameOptionsManager.Instance.CurrentGameOptions.MapId;
				}
			}

			return (SpawnType)ShipStatus.Instance.SpawnId switch
			{
				SpawnType.SkeldShipStatus => MapNames.Skeld,
				SpawnType.DleksShipStatus => MapNames.Dleks,
				SpawnType.MiraShipStatus => MapNames.MiraHQ,
				SpawnType.PolusShipStatus => MapNames.Polus,
				SpawnType.AirshipShipStatus => MapNames.Airship,
				SpawnType.FungleShipStatus => MapNames.Fungle,
				_ => MapNames.Skeld
			};
		}

		public static bool IsAnticheatPresent()
		{
			if(Constants.IsVersionModded() || PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null) return false;

			// On Freeplay, local, and modded lobbies, NetworkedPlayerInfo net objects are owned by the host (-2)
			// On vanilla lobbies, NetworkedPlayerInfo net objects are owned by the backend among us servers (-4)
			// If our NetworkedPlayerInfo net object is owned by the host, we can assume that the lobby has a lax anticheat without server authority
			// which does not require us to use any sort of bypasses
			return PlayerControl.LocalPlayer.Data.OwnerId != (int)OwnerIds.Host;
		}

		// Resolves a RoleType to its in-game display name (e.g. SpiritGuide -> "Influencer"), read live from
		// the game each call. Falls back to the enum's codename if the game can't provide a name yet, so a
		// newly added role shows its codename instead of a bare number and needs no hardcoding here.
		public static string GetRoleDisplayName(RoleTypes roleType)
		{
			try
			{
				if(RoleManager.Instance != null)
				{
					RoleBehaviour behaviour = RoleManager.Instance.GetRole(roleType);
					string nice = behaviour != null ? behaviour.NiceName : null;
					// Skip the game's "STRMISS" placeholder, returned for newer/prototype roles whose
					// display-name string isn't loaded here (e.g. Judge, SpiritGuide/Influencer).
					if(!string.IsNullOrWhiteSpace(nice) && !nice.StartsWith("STRMISS")) return nice;
				}
			}
			catch { }

			// Fallback names so the role picker shows something readable instead of "STRMISS" or a raw enum value.
			switch((int)roleType)
			{
				case 19: return "Judge";
				case 21: return "Influencer"; // SpiritGuide
			}

			return roleType.ToString();
		}

		public static string GetPlayerColor(NetworkedPlayerInfo player)
		{
			int colorId = player.DefaultOutfit.ColorId;

			if(colorId < 0 || colorId >= Palette.ColorNames.Length)
			{
				return "Fortegreen";
			}

			return player.GetPlayerColorString();
		}

		// This kick method allows a player who is not the host of the lobby to kick someone out of the lobby by making them trigger the Among Us Anticheat
		// There are various RPCs that can only be sent by the host of the lobby, such as MurderPlayer, Shapeshift, ProtectPlayer, etc
		// These RPCs are sent by the host in response to their client-authoritative equivalent, such as CheckMurder, CheckShapeshift, CheckProtect, etc
		// If we are able to make a player send a host-only RPC without being the host of the lobby, we can make the anticheat kick them out of the lobby
		// Most RPC handlers have checks to ensure that the client is the host of the lobby to avoid exactly this exploit
		// however one exception is UpdateSystem RPC for Ventilation System
		// Sending a ventilation system update with an operation of StartCleaning or BootFromVent will result in the host sending a BootFromVent RPC, which is one of these host-only RPCs
		// however nowhere in the callstack from ShipStatus::UpdateSystem to PlayerPhysics::RpcBootFromVent is there a check to ensure that the current client is the host of the lobby
		// If you were to send this system update to someone other than the host, they will send the BootFromVent RPC and get kicked by the Among Us anticheat
		// In my experience this has been incredibly useful to kick out players who are blatantly hacking, calling useless meetings, or causing other mischief even if I am not the host if the lobby
		public static void KickPlayer(PlayerControl player, bool skipFirstStage = false)
		{
			if(AmongUsClient.Instance.AmHost)
			{
				AmongUsClient.Instance.KickPlayer(player.OwnerId, true);
				Hydra.notifications.Send("Kick Player", $"{player.Data.PlayerName} has been kicked from the game.", 5);
				return;
			}

			if(player.OwnerId == AmongUsClient.Instance.HostId)
			{
				Hydra.notifications.Send("Kick Player", "You are not able to kick out the host of the lobby.");
				return;
			}

			if(ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Kick Player", "The game must have started in order for this feature to work.");
				return;
			}

			if(!IsAnticheatPresent())
			{
				Hydra.notifications.Send("Kick Player", "This feature only works in server-authoritative lobbies.");
				return;
			}

			BatchedMessage batch = new BatchedMessage(player.OwnerId);

			if(!skipFirstStage)
			{
				Hydra.Log.LogInfo($"Sending Enter ventilation system update to {player.OwnerId}");

				MessageWriter writer = MessageWriter.Get(SendOption.Reliable);
				writer.Write((ushort)0);
				writer.Write((byte)VentilationSystem.Operation.Enter);
				writer.Write((byte)0);

				batch.QueueUpdateSystem(PlayerControl.LocalPlayer, SystemTypes.Ventilation, writer);
				writer.Recycle();
			}

			Hydra.Log.LogInfo($"Sending BootImposters ventilation system update to {player.OwnerId}");

			MessageWriter writer2 = MessageWriter.Get(SendOption.Reliable);
			writer2.Write((ushort)1);
			writer2.Write((byte)VentilationSystem.Operation.BootImpostors);
			writer2.Write((byte)0);

			batch.QueueUpdateSystem(PlayerControl.LocalPlayer, SystemTypes.Ventilation, writer2);
			writer2.Recycle();

			batch.FinishBatch();

			Hydra.notifications.Send("Kick Player", $"{player.Data.PlayerName} has been kicked from the game.", 5);
		}

		// Force Host: in a server-authoritative lobby, flood the current host with CheckShapeshift
		// requests until it trips its own shapeshift rate limit and the backend kicks it. After the
		// host leaves, Among Us migrates host to the next client (join order), which may be us.
		public static void ForceHost()
		{
			if(PlayerControl.LocalPlayer == null)
			{
				Hydra.notifications.Send("Force Host", "You are not currently in a game.");
				return;
			}

			if(AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Force Host", "You are already the host of this lobby.");
				return;
			}

			if(ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Force Host", "The game must have started in order for this feature to work.");
				return;
			}

			if(!IsAnticheatPresent())
			{
				Hydra.notifications.Send("Force Host", "This feature only works in server-authoritative lobbies.");
				return;
			}

			// Find the current host's PlayerControl
			PlayerControl host = null;
			foreach(PlayerControl pc in PlayerControl.AllPlayerControls)
			{
				if(pc.OwnerId == AmongUsClient.Instance.HostId)
				{
					host = pc;
					break;
				}
			}

			if(host == null || host.MyPhysics == null)
			{
				Hydra.notifications.Send("Force Host", "Could not find the current host's player object.");
				return;
			}

			// The vent-boot kick does NOT work on the host (the host is allowed to send BootFromVent,
			// so aiming it at the host just teleports us). We remove the host by flooding it with
			// CheckShapeshift requests until the host trips its own shapeshift rate limit and the
			// backend kicks it. We send these GameDataTo the host only, so no one else is affected.
			//
			// Optimization over v5.3's fixed 30x10: pack each network message right up to the game's
			// packing limit so every send carries the most RPCs allowed, giving a tighter burst (more
			// requests per frame) which is what actually trips the rate limit. Fewer sends, more volume.
			const int totalRequests = 600;

			// Pack as many as the game allows per message. Clamp well under the 1201-byte message cap
			// (each CheckShapeshift is only a few bytes) and keep it at/under the packing limit so
			// BatchedMessage does not warn or risk an anticheat disconnect on us.
			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();
			int perMessage = Mathf.Clamp(packingLimit, 1, 180);

			int sent = 0;
			while(sent < totalRequests)
			{
				int count = Mathf.Min(perMessage, totalRequests - sent);

				BatchedMessage batch = new BatchedMessage(host.OwnerId);
				for(int j = 0; j < count; j++)
				{
					batch.QueueCheckShapeshift(PlayerControl.LocalPlayer, PlayerControl.LocalPlayer, false);
				}
				batch.FinishBatch();

				sent += count;
			}

			Hydra.notifications.Send("Force Host", $"Attempting to force the current host ({host.Data?.PlayerName}) out of the lobby.", 5);
		}

		public static void RevivePlayer(PlayerControl player)
		{
			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Revive", "You must be the host of the lobby in order to use this feature.");
				return;
			}

			if(AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Revive", "The game must have started in order for this feature to work.");
				return;
			}

			ModuleManager.npiShim.Enabled = true;

			// Use the NPI Hijack exploit to set the player's role to an alive role
			PlayerControl hijackPlayer = Object.Instantiate<PlayerControl>(AmongUsClient.Instance.PlayerPrefab);
			// The core of the NPI Hijack exploit
			// Spawn in a new PlayerControl with the owner ID set to our client ID to be able to send RPCs on its behalf
			// but have the serialized PlayerId set to another player's Player ID, meaning the newly spawned in player will connect with our target's NetworkedPlayerInfo object
			// We can abuse RPCs that interface with the player's NetworkedPlayerInfo object to modify fields belonging to other player's NetworkedPlayerInfo object
			hijackPlayer.PlayerId = player.PlayerId;
			hijackPlayer.DespawnOnDestroy = false;

			BatchedMessage batch = new BatchedMessage();

			batch.QueueSpawn(hijackPlayer, AmongUsClient.Instance.ClientId, SpawnFlags.None);

			// Skip local handling is needed as otherwise the SetRole will affect our UI buttons (since we own the hijacked player's net object)
			batch.skipLocalHandling = true;

			// This is where things get fun
			// Normally, the intro cutscene will send SetRole RPCs for everyone with the canOverride field set to true
			// This means the player's role cannot be changed by any subsequent SetRole RPCs, unless the new role is a ghost role
			// However through the NPI hijack exploit, we spawn in a player that has not yet been assigned a role
			// and through it, we can modify another player's NetworkedPlayerInfo and change their role
			// working around the override limitation

			// Make sure canOverride is set to true, otherwise the intro cutscene will play
			batch.QueueSetRole(hijackPlayer, RoleTypes.Crewmate, true);

			batch.skipLocalHandling = false;

			// The vanilla anticheat flags despawning PlayerControl net objects, so we will have to despawn PlayerPhysics instead
			// Since PlayerControl, PlayerPhysics, and CustomNetworkTransforms are all connected, despawning one will despawn the others
			batch.QueueDespawn(hijackPlayer.MyPhysics);

			batch.FinishBatch();

			// This method isn't a true revive, while the player is no longer a ghost they still retain some ghost elements
			// such as noclip, missing UI buttons, etc
			// If the player that was revived is ourselves, then we can resolve these differences manually
			if(player == PlayerControl.LocalPlayer)
			{
				player.Revive();
			}
			else
			{
				// Manually set the required fields in NetworkedPlayerInfo since we disabled local handling for the SetRole RPC
				player.Data.RoleType = RoleTypes.Crewmate;
				player.Data.IsDead = false;
			}
		}

		public static void GiveNoclip(PlayerControl player)
		{
			if(player == PlayerControl.LocalPlayer)
			{
				player.Collider.enabled = false;
				return;
			}

			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Noclip", "You must be the host of the lobby in order to use this feature.");
				return;
			}

			if(AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Noclip", "The game must have started in order for this feature to work.");
				return;
			}

			ModuleManager.npiShim.Enabled = true;

			PlayerControl hijackPlayer = Object.Instantiate<PlayerControl>(AmongUsClient.Instance.PlayerPrefab);
			hijackPlayer.PlayerId = player.PlayerId;
			hijackPlayer.DespawnOnDestroy = false;

			BatchedMessage batch = new BatchedMessage(player.OwnerId);
			batch.skipLocalHandling = true;
			// First kill the player
			batch.QueueMurderPlayer(PlayerControl.LocalPlayer, player, MurderResultFlags.Succeeded);
			batch.QueueSpawn(hijackPlayer, AmongUsClient.Instance.ClientId, SpawnFlags.None);
			// Now that the player is dead, we can restore the player to their original role which will give them noclip
			batch.QueueSetRole(hijackPlayer, player.Data.RoleType, true);
			batch.QueueDespawn(hijackPlayer.MyPhysics);
			batch.FinishBatch();

			Object.Destroy(hijackPlayer.gameObject);
		}

		/// <summary>
		/// Keeps a level (as shown in game) between 1 and the highest one that is safe to send. The game sends level - 1,
		/// so a 0 would wrap around to about 4 billion, and official servers ban for anything over 100,000.
		/// </summary>
		public static uint ClampLevel(long shownLevel)
		{
			// Before our player exists we can't tell what kind of lobby it is, so assume the strict one
			bool strict = IsAnticheatPresent() ||
				(!Constants.IsVersionModded() && (PlayerControl.LocalPlayer == null || PlayerControl.LocalPlayer.Data == null));

			return (uint)System.Math.Clamp(shownLevel, 1L, strict ? 100001L : uint.MaxValue - 1L);
		}

		// level is the number shown in game
		public static void SetPlayerLevel(PlayerControl player, uint shownLevel)
		{
			uint level = ClampLevel(shownLevel) - 1;

			bool hasAnticheat = IsAnticheatPresent();
			if(!hasAnticheat || player == PlayerControl.LocalPlayer)
			{
				player.RpcSetLevel(level);
				return;
			}

			if(!AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Set Level", "You must be the host of the lobby in order to use this feature.");
				return;
			}

			if(AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Set Level", "The game must have started in order for this feature to work.");
				return;
			}

			ModuleManager.npiShim.Enabled = true;

			// Use the NPI Hijack exploit to set the player's level in their NetworkedPlayerInfo to our set level
			// Player level and cosmetic data are all stored in the NetworkPlayerInfo object, however we can only modify the player's level
			// For SetLevel, all it does is modify the PlayerLevel field in the NPI, which means anything that accesses the property will access the modified level
			PlayerControl hijackPlayer = Object.Instantiate<PlayerControl>(AmongUsClient.Instance.PlayerPrefab);
			hijackPlayer.PlayerId = player.PlayerId;
			hijackPlayer.DespawnOnDestroy = false;

			BatchedMessage batch = new BatchedMessage();
			batch.QueueSpawn(hijackPlayer, AmongUsClient.Instance.ClientId, SpawnFlags.None);
			batch.QueueSetLevel(hijackPlayer, level);
			batch.QueueDespawn(hijackPlayer.MyPhysics);

			batch.FinishBatch();
		}
	}
}