using AmongUs.GameOptions;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Hazel;
using HydraMenu.modules;
using HydraMenu.network;
using InnerNet;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace HydraMenu.ui.sections
{
	internal class HostSection : Section
	{
		public HostSection() : base("Host") { }

		private byte selectedMap = 0;
		private Controls.PlayerColors selectedColor = 0;

		public static readonly Queue<InnerNetObject> lobbyList = new Queue<InnerNetObject>();
		public static readonly Queue<InnerNetObject> shipList = new Queue<InnerNetObject>();

		// Both queues are filled only by EventCoordinator's TryAddNetObject hook. The game's CreateSpawnMessage
		// calls TryAddNetObject itself, so our own spawns are already tracked there - enqueueing them again here
		// listed every spawned map/lobby twice. Entries can also go stale (Boom 480, the host, or an earlier press
		// despawning them), so skip anything Unity has already destroyed.
		private static InnerNetObject DequeueLive(Queue<InnerNetObject> queue)
		{
			while(queue.Count > 0)
			{
				InnerNetObject obj = queue.Dequeue();
				if(obj != null) return obj;
			}

			return null;
		}

		public override void Render()
		{
			if(PlayerControl.LocalPlayer == null)
			{
				GUILayout.Label("You are not currently in a game, these options will not work.");
			}
			else if(!AmongUsClient.Instance.AmHost)
			{
				GUILayout.Label("You are not the host of the current lobby. Using these options will either do nothing or get you banned by the anticheat");
			}

			ModuleManager.banMidGame.Enabled = GUILayout.Toggle(ModuleManager.banMidGame.Enabled, "Be able to ban players mid-game");
			ModuleManager.extendLobbyTimer.Enabled = GUILayout.Toggle(ModuleManager.extendLobbyTimer.Enabled, "Extend Lobby Timer");

			ModuleManager.flipSkeld.Enabled = GUILayout.Toggle(ModuleManager.flipSkeld.Enabled, "Use Flipped Skeld Map");

			ModuleManager.disableGameEnd.Enabled = GUILayout.Toggle(ModuleManager.disableGameEnd.Enabled, "Disable Game End");
			ModuleManager.disableVentClean.Enabled = GUILayout.Toggle(ModuleManager.disableVentClean.Enabled, "Disable Vent Clean");
			ModuleManager.disableCloseDoors.Enabled = GUILayout.Toggle(ModuleManager.disableCloseDoors.Enabled, "Disable Close Doors");

			ModuleManager.fakeShapeshiftBubble.Enabled = GUILayout.Toggle(ModuleManager.fakeShapeshiftBubble.Enabled, "Fake Shapeshift Bubble");

			GUILayout.BeginHorizontal();
			ModuleManager.blockLowLevels.Enabled = GUILayout.Toggle(ModuleManager.blockLowLevels.Enabled, $"Kick players with less than {ModuleManager.blockLowLevels.MinLevel} levels");
			ModuleManager.blockLowLevels.MinLevel = (uint)GUILayout.HorizontalSlider(ModuleManager.blockLowLevels.MinLevel, 0, 100);
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Force Start Game"))
			{
				// Local lobbies are the only lobbies where we can start the game without being the host
				if(AmongUsClient.Instance.NetworkMode != NetworkModes.LocalGame && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Start Game", "This feature can only be used if you are the host of the lobby.");
				}
				else if(AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started && Utilities.IsAnticheatPresent())
				{
					Hydra.notifications.Send("Start Game", "The game has already been started.");
				}
				else
				{
					AmongUsClient.Instance.StartGame();

					// PlayerControl::RpcSetRole has checks against playing the intro cutscene in Freeplay
					// To avoid a black screen in Freeplay, we force the intro cutscene to start
					if(AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay)
					{
						HudManager.Instance.StartCoroutine(HudManager.Instance.CoShowIntro());
					}
				}
			}

			if(GUILayout.Button("Revive"))
			{
				Utilities.RevivePlayer(PlayerControl.LocalPlayer);
			}

			if(GUILayout.Button("Kill Everyone"))
			{
				KillAllPlayers();
			}

			if(GUILayout.Button("Kill Everyone (In Lobby)"))
			{
				KillAllPlayersInLobby();
			}
			GUILayout.Label("<color=#9A9A9A>Kill Everyone (In Lobby): clients can not see the body/ghost</color>");

			if(GUILayout.Button("Invisible All Players"))
			{
				InvisibleAllPlayers();
			}

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Force Crewmate Victory"))
			{
				GameOverReason reason = GameManager.Instance.IsNormal() ? GameOverReason.CrewmatesByTask : GameOverReason.HideAndSeek_CrewmatesByTimer;

				if(EndGame(reason)) Hydra.notifications.Send("Game Finished", "You ended the game with a crewmate victory.", 5);
			}

			if(GUILayout.Button("Force Imposter Victory"))
			{
				GameOverReason reason = GameManager.Instance.IsNormal() ? GameOverReason.ImpostorsByKill : GameOverReason.HideAndSeek_ImpostorsByKills;

				if(EndGame(reason)) Hydra.notifications.Send("Game Finished", "You ended the game with an imposter victory.", 5);
			}
			GUILayout.EndHorizontal();

			if(GUILayout.Button("Boom 480"))
			{
				Boom480();
			}

			if(GUILayout.Button("Boom 480 Buffed"))
			{
				Boom480Buffed();
			}

			GUILayout.Space(5);
			GUILayout.Label("Map Spawner:");

			GUILayout.Label($"Selected map: {(MapNames)selectedMap}");
			selectedMap = (byte)GUILayout.HorizontalSlider(selectedMap, 0, 5);

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Despawn Map"))
			{
				InnerNetObject ship = DequeueLive(shipList);
				if(ship != null)
				{
					ship.Despawn();

					Hydra.notifications.Send("Game Map", "The current map has been despawned.", 5);
				}
				else
				{
					Hydra.notifications.Send("Game Map", "The game map has already been despawned.", 10);
				}
			}

			if(GUILayout.Button("Spawn Map"))
			{
				AmongUsClient.Instance.StartCoroutine(SpawnMap(selectedMap).WrapToIl2Cpp());
			}
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Spawn Map (x100)"))
			{
				AmongUsClient.Instance.StartCoroutine(SpawnMapMultiple(selectedMap, 100).WrapToIl2Cpp());
			}

			if(GUILayout.Button("Clear All"))
			{
				AmongUsClient.Instance.StartCoroutine(ClearAllSpawned().WrapToIl2Cpp());
			}
			GUILayout.EndHorizontal();

			GUILayout.BeginHorizontal();
			if(GUILayout.Button("Despawn Lobby"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Despawn Lobby", "This feature can only be used if you are the host of the lobby.");
				}
				else if(DequeueLive(lobbyList) is InnerNetObject lobby)
				{
					lobby.Despawn();

					Hydra.notifications.Send("Lobby Map", "The lobby map has been despawned.", 5);
				}
				else
				{
					Hydra.notifications.Send("Lobby Map", "The lobby map has already been despawned.", 10);
				}
			}

			if(GUILayout.Button("Spawn Lobby"))
			{
				SpawnLobby();
			}
			GUILayout.EndHorizontal();


			GUILayout.Space(5);
			GUILayout.Label("Assign roles for next round:");
			ModuleManager.assignRoles.Enabled = GUILayout.Toggle(ModuleManager.assignRoles.Enabled, "Enabled");
			// Resolve the display name live from the game (codename -> display name), falling back to the
			// codename if the game can't name it. No per-role hardcoding, so new roles work automatically.
			GUILayout.Label($"Role to assign: {Utilities.GetRoleDisplayName(ModuleManager.assignRoles.AssignedRole)}");
			ModuleManager.assignRoles.AssignedRole = Controls.HorizontalRoleSlider(ModuleManager.assignRoles.AssignedRole);

			GUILayout.Space(5);
			GUILayout.Label("Meeting Controls:");
			ModuleManager.disableMeetings.Enabled = GUILayout.Toggle(ModuleManager.disableMeetings.Enabled, "Disable Meetings");
			Hydra.routines.reportBodySpam.Enabled = GUILayout.Toggle(Hydra.routines.reportBodySpam.Enabled, "Spam Report Bodies");
			ModuleManager.voteImmune.Enabled = Controls.PlayerSpecificToggle("Vote Immune", PlayerControl.LocalPlayer, ModuleManager.voteImmune.targets);
			Hydra.routines.voteSpammer.Enabled = Controls.GlobalPlayerSpecificToggle("Spam Votes", Hydra.routines.voteSpammer.targets);

			if(GUILayout.Button("Close Meeting"))
			{
				if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
				{
					Hydra.notifications.Send("Close Meeting", "This feature can only be used if you are the host of the lobby.");
				}
				else if(MeetingHud.Instance == null)
				{
					Hydra.notifications.Send("Skip Meeting", "This option can only be used in a meeting.");
				}
				else
				{
					// Close the meeting for everyone via the CloseMeeting RPC only (each client runs
					// MeetingHud.Close() and returns to gameplay, nobody ejected). Forcing a VotingComplete
					// first (empty votes / null exile) spawned the exile cutscene and left the host AND
					// clients stuck on a black screen.
					BatchedMessage batch = new BatchedMessage();
					batch.QueueCloseMeeting();
					batch.FinishBatch();
				}
			}

			GUILayout.Space(5);
			GUILayout.Label("Shapeshift Controls:");
			if(GUILayout.Button("Shapeshift Everyone Into Me"))
			{
				ShapeshiftAll(PlayerControl.LocalPlayer);
			}

			if(GUILayout.Button("Shapeshift Everyone Into Random"))
			{
				PlayerControl target = Utilities.GetRandomPlayer(false, false, false, false);
				ShapeshiftAll(target);
			}

			if(GUILayout.Button("Revert All Shapeshifts"))
			{
				RevertAllShapeshift();
			}

			GUILayout.Space(5);
			GUILayout.Label("Color Controls:");

			GUILayout.Label($"Change everyone's color to: {selectedColor}");
			selectedColor = Controls.HorizontalColorSlider(selectedColor);

			if(GUILayout.Button("Change Colors"))
			{
				BatchedMessage batch = new BatchedMessage();

				foreach(PlayerControl player in PlayerControl.AllPlayerControls)
				{
					batch.QueueSetColor(player, (byte)selectedColor);
				}

				batch.FinishBatch();
			}

			Hydra.routines.schizoColors.Enabled = GUILayout.Toggle(Hydra.routines.schizoColors.Enabled, "Schizo Colors");

			Hydra.routines.discoHost.Enabled = Controls.GlobalPlayerSpecificToggle("Disco Party", Hydra.routines.discoHost.targets);

			GUILayout.Label($"Color randomization delay: {Hydra.routines.discoHost.RandomizationDelay:F2}s");
			Hydra.routines.discoHost.RandomizationDelay = GUILayout.HorizontalSlider(Hydra.routines.discoHost.RandomizationDelay, 0.1f, 2.0f);

		}

		// Invisible All Players: despawns every player's NetTransform + MyPhysics
		// netobjects so their body disappears for everyone, and hides them locally. Host-only; the despawns
		// are broadcast to all clients.
		// Force-ends the match. Guarded so a non-host (or a host before the match starts) on official servers
		// can't send an end-game that the server answers by kicking them.
		private static bool EndGame(GameOverReason reason, bool showAds = false)
		{
			bool hasAnticheat = Utilities.IsAnticheatPresent();
			if(hasAnticheat && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("End Game", "You must be the host of the lobby in order to use this feature.");
				return false;
			}

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("End Game", "The game must have started in order for this feature to work.");
				return false;
			}

			SendEndGame(reason, showAds);
			return true;
		}

		// Writes the EndGame message directly instead of calling GameManager::RpcEndGame. Disable Game End
		// patches RpcEndGame, so going around it lets a forced end work without turning that toggle off.
		private static void SendEndGame(GameOverReason reason, bool showAds = false)
		{
			MessageWriter writer = AmongUsClient.Instance.StartEndGame();
			writer.Write((byte)reason);
			writer.Write(showAds);
			AmongUsClient.Instance.FinishEndGame(writer);
		}

		private static void InvisibleAllPlayers()
		{
			AmongUsClient instance = AmongUsClient.Instance;
			if(instance == null || !instance.AmHost || PlayerControl.AllPlayerControls == null) return;

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null) continue;

				if(player != PlayerControl.LocalPlayer) player.Visible = false;
				if(player.NetTransform != null) instance.Despawn(player.NetTransform);
				if(player.MyPhysics != null) instance.Despawn(player.MyPhysics);
			}
		}

		private static void KillAllPlayers()
		{
			bool hasAnticheat = Utilities.IsAnticheatPresent();

			if(hasAnticheat && AmongUsClient.Instance.GameState != InnerNetClient.GameStates.Started)
			{
				Hydra.notifications.Send("Murder Player", "This feature can only be used once the game has started.");
				return;
			}

			if(hasAnticheat && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Murder Player", "This feature can only be used if you are the host of the lobby.");
				return;
			}

			// On +25 modded protocol lobbies, we are able to send SetColor RPCs as non-host
			// however we are still affected by message packing limits
			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();
			BatchedMessage batch = new BatchedMessage();

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(batch.msgCount >= packingLimit)
				{
					batch.FinishBatch();
					batch = new BatchedMessage();
				}

				batch.QueueMurderPlayer(PlayerControl.LocalPlayer, player, MurderResultFlags.Succeeded);
			}

			batch.FinishBatch();
		}

		// Kill-in-lobby (host): calls PlayerControl.MurderPlayer DIRECTLY instead of the CheckMurder / murder-RPC
		// path the game normally uses. CmdCheckMurder is rejected by the anticheat in the pre-game lobby, but a
		// direct MurderPlayer executes the kill locally; as host our state is authoritative, so the dead flag +
		// body propagate to all vanilla clients (they see the target turn into a ghost). No mod needed on others,
		// it only works as host, and unlike "Kill Everyone" it is not gated on the game having started.
		private static void KillAllPlayersInLobby()
		{
			if(AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) return;

			if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Kill In Lobby", "This feature can only be used if you are the host of the lobby.");
				return;
			}

			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player == PlayerControl.LocalPlayer) continue;

				try { PlayerControl.LocalPlayer.MurderPlayer(player, MurderResultFlags.Succeeded); } catch { }
			}

			Hydra.notifications.Send("Kill In Lobby", "Sent lobby kills. Clients won't see a body/ghost.", 5);
		}

		private static void SpawnLobby()
		{
			Hydra.Log.LogInfo($"Attempting to spawn in lobby");

			if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Lobby Spawner", "This feature can only be used if you are the host of the lobby.");
				return;
			}

			InnerNetObject lobbyPrefab = AmongUsClient.Instance.NonAddressableSpawnableObjects.First((obj) => obj.SpawnId == (uint)network.Constants.SpawnType.LobbyBehavior);
			if(lobbyPrefab == null)
			{
				Hydra.Log.LogError($"Failed to find LobbyBehavior prefab in NonAddressableSpawnableObjects");
				return;
			}

			LobbyBehaviour lobby = UnityEngine.Object.Instantiate(lobbyPrefab).Cast<LobbyBehaviour>();

			BatchedMessage batch = new BatchedMessage();
			batch.QueueSpawn(lobby, -2, SpawnFlags.None);
			batch.FinishBatch();

			Hydra.notifications.Send("Lobby Spawner", "A new instance of the lobby has been spawned", 5);
		}

		// "Boom 480": host lobby-crash. Despawns the lobby object, spams the Force Start (StartGame) message
		// 98 times, then forces a single crewmate victory.
		private static void Boom480()
		{
			AmongUsClient instance = AmongUsClient.Instance;
			if(instance == null || !instance.AmHost)
			{
				Hydra.notifications.Send("Boom 480", "This feature can only be used if you are the host of the lobby.");
				return;
			}

			// 1. Remove the lobby object.
			if(LobbyBehaviour.Instance != null)
				LobbyBehaviour.Instance.Despawn();

			// 2. Click "Force Start Game" (StartGame) 98 times.
			for(int i = 0; i < 98; i++)
			{
				instance.StartGame();
			}

			// 3. One Force Crewmate Victory (leaves Disable Game End as the user set it).
			SendEndGame(GameOverReason.CrewmatesByTask);

			Hydra.notifications.Send("Boom 480", "Boom.", 5);
		}

		private static void Boom480Buffed()
		{
		    AmongUsClient instance = AmongUsClient.Instance;
		    if(instance == null || !instance.AmHost)
		    {
		        Hydra.notifications.Send("Boom 480 Buffed", "This feature can only be used if you are the host of the lobby.");
		        return;
		    }

		    // 1. Remove the lobby object.
		    if(LobbyBehaviour.Instance != null)
		        LobbyBehaviour.Instance.Despawn();

		    // 2. Click "Force Start Game" (StartGame) 110 times.
		    for(int i = 0; i < 110; i++)
		    {
		        instance.StartGame();
		    }

		    // 3. One Force Crewmate Victory (leaves Disable Game End as the user set it).
		    SendEndGame(GameOverReason.CrewmatesByTask);

		    Hydra.notifications.Send("Boom 480 Buffed", "Boom.", 5);
		}
		
		internal static IEnumerator SpawnMap(byte mapId)
		{
			Hydra.Log.LogInfo($"Attempting to spawn in map id {mapId}");

			// The Utilities::IsAnticheatPresent function does not work perfectly here
			// We are able to spawn in any maps we want without host in local, or even skeld.net lobbies
			// however +25 modded protocol lobbies, while having much of their anticheat checks disabled, still has checks against non-hosts sending spawn messages
			if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Map Spawner", "This feature can only be used if you are the host of the lobby.");
				yield break;
			}

			if(AmongUsClient.Instance.ShipPrefabs == null || mapId >= AmongUsClient.Instance.ShipPrefabs.Count)
			{
				Hydra.notifications.Send("Map Spawner", "That map is not available or prefabs not loaded.");
				yield break;
			}

			AsyncOperationHandle<GameObject> asyncHandle = AmongUsClient.Instance.ShipPrefabs[mapId].InstantiateAsync(null, false);
			while (!asyncHandle.IsDone)
			{
				yield return null;
			}

			if (asyncHandle.Result == null)
			{
				Hydra.Log.LogError($"Failed to instantiate map prefab for map id {mapId}");
				yield break;
			}

			ShipStatus ship = asyncHandle.Result.GetComponent<ShipStatus>();
			if (ship == null)
			{
				Hydra.Log.LogError($"Instantiated map does not contain a ShipStatus component");
				yield break;
			}

			BatchedMessage batch = new BatchedMessage();
			batch.QueueSpawn(ship, -2, SpawnFlags.None);
			batch.FinishBatch();

			Hydra.notifications.Send("Map Spawner", $"{(MapNames)mapId} has been spawned.", 5);
		}

		// Spawns the selected map `count` times, spacing each spawn out to avoid hitting message
		// rate limits (which would disconnect us). Every spawn is tracked so "Clear All" can undo it.
		private static IEnumerator SpawnMapMultiple(byte mapId, int count)
		{
			Hydra.Log.LogInfo($"Attempting to spawn map id {mapId} x{count}");

			if(Utilities.IsAnticheatPresent() && !AmongUsClient.Instance.AmHost)
			{
				Hydra.notifications.Send("Map Spawner", "This feature can only be used if you are the host of the lobby.");
				yield break;
			}

			if(AmongUsClient.Instance.ShipPrefabs == null || mapId >= AmongUsClient.Instance.ShipPrefabs.Count)
			{
				Hydra.notifications.Send("Map Spawner", "That map is not available or prefabs not loaded.");
				yield break;
			}

			int spawned = 0;
			for(int i = 0; i < count; i++)
			{
				AsyncOperationHandle<GameObject> asyncHandle = AmongUsClient.Instance.ShipPrefabs[mapId].InstantiateAsync(null, false);
				while(!asyncHandle.IsDone)
				{
					yield return null;
				}

				if(asyncHandle.Result == null)
				{
					continue;
				}

				ShipStatus ship = asyncHandle.Result.GetComponent<ShipStatus>();
				if(ship == null)
				{
					continue;
				}

				BatchedMessage batch = new BatchedMessage();
				batch.QueueSpawn(ship, -2, SpawnFlags.None);
				batch.FinishBatch();

				spawned++;

				yield return Effects.Wait(0.05f);
			}

			Hydra.notifications.Send("Map Spawner", $"Spawned {spawned} instance(s) of {(MapNames)mapId}.", 5);
		}

		// Despawns every map and lobby we have spawned, clearing both tracking queues.
		private static IEnumerator ClearAllSpawned()
		{
			int count = 0;

			while(shipList.Count > 0)
			{
				InnerNetObject ship = shipList.Dequeue();
				if(ship == null)
				{
					continue;
				}

				try { ship.Despawn(); count++; } catch { }
				yield return Effects.Wait(0.05f);
			}

			while(lobbyList.Count > 0)
			{
				InnerNetObject lobby = lobbyList.Dequeue();
				if(lobby == null)
				{
					continue;
				}

				try { lobby.Despawn(); count++; } catch { }
				yield return Effects.Wait(0.05f);
			}

			Hydra.notifications.Send("Map Spawner", $"Despawned {count} spawned object(s).", 5);
		}

		private static void ShapeshiftAll(PlayerControl target, bool shouldAnimate = true)
		{
			bool hasAnticheat = Utilities.IsAnticheatPresent();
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

			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();

			BatchedMessage batch = new BatchedMessage();

			foreach(PlayerControl victim in PlayerControl.AllPlayerControls)
			{
				if((victim == target && victim.shapeshiftTargetPlayerId == -1) || victim.shapeshiftTargetPlayerId == target.PlayerId) continue;

				bool useBypass = hasAnticheat && victim.Data.RoleType != RoleTypes.Shapeshifter;
				if(batch.msgCount + (useBypass ? 3 : 1) > packingLimit)
				{
					batch.FinishBatch();
					batch = new BatchedMessage();
				}

				if(useBypass)
				{
					RoleTypes currentRole = victim.Data.RoleType;

					batch.QueueSetRole(victim, RoleTypes.Shapeshifter, true);
					batch.QueueShapeshift(victim, target, shouldAnimate);
					batch.QueueSetRole(victim, currentRole, true);
				}
				else
				{
					batch.QueueShapeshift(victim, target, shouldAnimate);
				}
			}

			batch.FinishBatch();
		}

		private static void RevertAllShapeshift(bool shouldAnimate = true)
		{
			bool hasAnticheat = Utilities.IsAnticheatPresent();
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

			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();

			BatchedMessage batch = new BatchedMessage();

			foreach(PlayerControl victim in PlayerControl.AllPlayerControls)
			{
				if(victim.shapeshiftTargetPlayerId == -1) continue;

				bool useBypass = hasAnticheat && victim.Data.RoleType != RoleTypes.Shapeshifter;
				if(batch.msgCount + (useBypass ? 3 : 1) > packingLimit)
				{
					batch.FinishBatch();
					batch = new BatchedMessage();
				}

				if(useBypass)
				{
					RoleTypes currentRole = victim.Data.RoleType;

					batch.QueueSetRole(victim, RoleTypes.Shapeshifter, true);
					batch.QueueShapeshift(victim, victim, shouldAnimate);
					batch.QueueSetRole(victim, currentRole, true);
				}
				else
				{
					batch.QueueShapeshift(victim, victim, shouldAnimate);
				}
			}

			batch.FinishBatch();
		}
	}
}