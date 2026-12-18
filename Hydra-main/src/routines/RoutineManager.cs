using HydraMenu.modules;
using System;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;

namespace HydraMenu.routines
{
	internal class RoutineManager : MonoBehaviour
	{
		public AutoTriggerSporesRoutine autoTriggerSpores = new AutoTriggerSporesRoutine();
		public DiscoHostRoutine discoHost = new DiscoHostRoutine();
		public DoorTrollerRoutine doorTroller = new DoorTrollerRoutine();
		public GlitterBomb glitterBomb = new GlitterBomb();
		public InfiniteRoleCooldown infiniteRoleCooldown = new InfiniteRoleCooldown();
		public JailVentRoutine jailVent = new JailVentRoutine();
		public PetPlayerRoutine petPlayer = new PetPlayerRoutine();
		public PlatformTroller platformTroller = new PlatformTroller();
		public PlayerFollowerRoutine playerFollower = new PlayerFollowerRoutine();
		public ReportBodySpam reportBodySpam = new ReportBodySpam();
		public RoomLockRoutine roomLock = new RoomLockRoutine();
		public SchizoColorsRoutine schizoColors = new SchizoColorsRoutine();
		public ShapeshiftSpam shapeshiftSpam = new ShapeshiftSpam();
		public SpamInfluencerCues spamInfluencerCues = new SpamInfluencerCues();
		public TeleportSpammer teleportSpammer = new TeleportSpammer();
		public VoteSpammer voteSpammer = new VoteSpammer();

		public Routine[] routineList;

		public RoutineManager()
		{
			routineList = [ autoTriggerSpores, discoHost, doorTroller, glitterBomb, infiniteRoleCooldown, jailVent, petPlayer, platformTroller, playerFollower, reportBodySpam, roomLock, schizoColors, shapeshiftSpam, spamInfluencerCues, teleportSpammer, voteSpammer ];

			EventCoordinator.OnGameEnd += OnGameEnd;
		}

		// Routines only make sense during the match they were started in
		private void OnGameEnd(EndGameResult result)
		{
			foreach(Routine routine in routineList)
			{
				if(!routine.Enabled) continue;

				Hydra.notifications.Send(routine.name, $"{routine.name} was disabled as the game has ended.", 10);
				routine.Enabled = false;
			}
		}

		public void OnDestroy()
		{
			EventCoordinator.OnGameEnd -= OnGameEnd;
		}

		public void Update()
		{
			foreach(Routine routine in routineList)
			{
				if(!routine.Enabled) continue;

				routine.Run();
			}
		}

		// Return a dictionary of each routine with its name, and another dictionary with names and values of each property
		public Dictionary<string, Dictionary<string, JsonElement>> GetConfigData()
		{
			Dictionary<string, Dictionary<string, JsonElement>> routineConfig = new Dictionary<string, Dictionary<string, JsonElement>>();

			foreach(Routine routine in routineList)
			{
				routineConfig.Add(routine.name, routine.GetConfigData());
			}

			return routineConfig;
		}

		public void LoadConfigData(Dictionary<string, Dictionary<string, JsonElement>> routineConfig)
		{
			foreach((string routineName, Dictionary<string, JsonElement> configData) in routineConfig)
			{
				int routineIndex = Array.FindIndex(routineList, r => r.name == routineName);
				if(routineIndex == -1)
				{
					Hydra.Log.LogWarning($"Config has entry for routine {routineName} when there is no such routine");
					continue;
				}

				Routine routine = routineList[routineIndex];
				routine.LoadConfigData(configData);
			}
		}
	}
}
