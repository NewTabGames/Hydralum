using HydraMenu.modules;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.routines
{
	// Jail Vent: every Delay seconds, each jailed player is sent to the jail room's vent, wherever they are.
	// Short delays keep them stuck in the vent's jump-out animation.
	public class JailVentRoutine : Routine
	{
		public JailVentRoutine() : base("JailVent") { }

		// Jailed players (by hash code, like the other per-player toggles). Not saved.
		public readonly HashSet<int> targets = new HashSet<int>();

		// Saved settings (public properties are written to the config)
		public float Delay { get; set; } = 0.5f;
		public bool RandomRoom { get; set; } = true;

		public const float MinDelay = 0.1f;
		public const float MaxDelay = 5f;

		// Not saved: every map has different rooms
		public SystemTypes room = SystemTypes.Admin;

		// The random room, rolled once per game (the menu shows which one it picked)
		private SystemTypes rolledRoom;
		private ShipStatus rolledShip;
		private readonly System.Random rnd = new System.Random();

		private float timeElapsed = 0f;

		public override void Run()
		{
			if(ShipStatus.Instance == null || PlayerControl.AllPlayerControls == null) return;
			// Everyone gets moved for meetings and ejections anyway
			if(MeetingHud.Instance != null || ExileController.Instance != null) return;

			// Fires once per Delay and starts counting again from zero, so a lag spike never fires a backlog
			timeElapsed += Time.deltaTime;
			if(timeElapsed < Mathf.Clamp(Delay, MinDelay, MaxDelay)) return;
			timeElapsed = 0f;

			int ventId = Hydra.routines.roomLock.FirstVentIn(CurrentRoom());
			if(ventId < 0) return;

			var teleports = new List<(PlayerControl player, int ventId)>();
			foreach(PlayerControl player in PlayerControl.AllPlayerControls)
			{
				if(player == null || player.Data == null || player.Data.Disconnected) continue;
				if(!targets.Contains(player.GetHashCode())) continue;
				// Moving them mid-ladder or mid-platform on the Airship can leave them stuck
				if(player.onLadder || player.inMovingPlat) continue;

				teleports.Add((player, ventId));
			}

			Teleporter.TeleportToVents(teleports);
		}

		/// <summary>Rooms on the current map that have a vent, sorted by name. Empty outside a game.</summary>
		public List<SystemTypes> GetVentRooms()
		{
			List<SystemTypes> result = new List<SystemTypes>();
			foreach(SystemTypes id in Hydra.routines.roomLock.GetRooms())
			{
				if(Hydra.routines.roomLock.RoomHasVent(id)) result.Add(id);
			}
			return result;
		}

		/// <summary>The room players are jailed in right now (the rolled one in Random mode).</summary>
		public SystemTypes CurrentRoom()
		{
			if(!RandomRoom)
			{
				// A room picked on another map (or never picked) falls back to the first room with a vent
				if(!Hydra.routines.roomLock.RoomHasVent(room))
				{
					List<SystemTypes> rooms = GetVentRooms();
					if(rooms.Count > 0) room = rooms[0];
				}
				return room;
			}

			if(rolledShip == null || rolledShip != ShipStatus.Instance)
			{
				List<SystemTypes> rooms = GetVentRooms();
				if(rooms.Count == 0) return room;
				rolledRoom = rooms[rnd.Next(rooms.Count)];
				rolledShip = ShipStatus.Instance;
			}
			return rolledRoom;
		}

		private void OnDisconnect()
		{
			Hydra.notifications.Send("Jail Vent", "Jail Vent has been disabled as you left the game.", 10);
			Enabled = false;
		}

		protected override void OnEnable()
		{
			if(PlayerControl.LocalPlayer == null || ShipStatus.Instance == null)
			{
				Hydra.notifications.Send("Jail Vent", "Jail Vent can only be used once the game has started.", 10);
				Enabled = false;
				return;
			}

			// Fires right away instead of waiting out the first delay
			timeElapsed = float.MaxValue;
			EventCoordinator.OnDisconnect += OnDisconnect;
		}

		protected override void OnDisable()
		{
			targets.Clear();

			EventCoordinator.OnDisconnect -= OnDisconnect;
		}
	}
}
