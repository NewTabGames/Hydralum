using HarmonyLib;
using Hazel;
using HydraMenu.network;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.modules.host
{
	// Makes the host's dummies (see DummySpawner) move, gather into shapes, and act out hand patterns with their bodies.
	//
	// We are the host and the dummies are host-owned, so we send their movement ourselves, the same way a real
	// player's game does. A real player's CustomNetworkTransform records one position per physics frame and sends
	// them in small batches; every other client queues them and plays back ONE position per physics frame
	// (CustomNetworkTransform.FixedUpdate/MoveTowardNextPoint), with the walk animation. A batch is a data message:
	// a sequence id, a count and the positions, where position i gets id seq+i and only ids newer than the last one
	// seen are taken (CustomNetworkTransform.Deserialize). So each dummy is simulated one physics frame at a time at
	// normal walking speed, and its positions are sent every TickInterval.
	//
	// The server kicks a client that sends too much, so movement goes out unreliable (as the game's own does) and at
	// most MessagesPerTick messages go out per tick, shared by movement and snaps (fewer the more dummies there
	// are: 60 dummies wandering at the old flat 120 a second got the host kicked). Dummies take turns,
	// longest-waiting first; a dummy stops once it has MaxPending frames queued, so lots of dummies move choppier
	// instead of getting the host kicked. A dummy that isn't moving sends nothing.
	//
	// Formation, Pattern, Surround All and Gather all give each dummy a spot to go to; far from it (and for Bring) the
	// dummy dashes there, one far-apart movement point per frame. Formation, Pattern and Surround All spawn or remove dummies to match.
	//
	// Pattern moves the dummies' bodies along MalumMenuPlus's Hand Animation paths (DummyHands), spread out evenly
	// along the path, so the dummies themselves are the "hands". Every other client sets a remote player's body
	// straight to each position it plays back, so a dummy can follow a path faster than walking speed.
	//
	// On our own screen the dummy isn't ours (owner -2), so it behaves like any remote player: we feed it the same
	// positions and it shows the same thing everyone else sees.
	internal static class DummyMover
	{
		public enum Mode
		{
			Off,
			// Walk around randomly, turning away from walls
			Wander,
			// Walk in a line behind the target, along the path the target took
			Follow,
			// Copy each step the target takes, from wherever the dummy is standing
			CopyMovement,
			// Stand in a shape (or text) around the target, moving with them (optionally spinning / pulsing)
			Formation,
			// Move along a hand-animation path around the target (Orbit is one of them), spread out along it
			Pattern,
			// A spinning ring of dummies around every player in the lobby
			SurroundAll,
			// Buzz around the target like bees
			Swarm,
			// Run at the target and stop just short of them
			Chase,
			// In a game: walk around the ship from task console to task console, stopping at each like a player
			Tasks,
			// Your movement keys walk a dummy (or all of them) while you stand still, the camera on it
			Control,
			// One-shot, in a game: all walk to their nearest vent, jump in together, and pop out of one other vent
			VentSync,
			// One-shot: everyone walks to the target, then stops
			Gather,
			// One-shot: everyone appears around the target at once, then stops
			Bring,
			// One-shot (DummyActions): one dummy walks to a player, a body or the emergency button, then kills, reports
			// or calls the meeting; the others stand still meanwhile, and the previous mode comes back after
			Errand,
		}

		// Setting the mode (even to the same one, e.g. pressing Gather twice) restarts it on the next frame
		private static Mode _mode = Mode.Off;
		private static bool restartRequested = false;
		public static Mode mode
		{
			get { return _mode; }
			set
			{
				_mode = value;
				restartRequested = true;
			}
		}
		// Who the dummies follow, copy, form around, circle or gather to. null means us.
		public static PlayerControl target;

		// Set by the Dummies tab when a mode is picked there: dummies spawned discreetly (off the map, see
		// DummySpawner.discreet) are brought in next to the target on that mode's first frame. Other restarts (an
		// errand ending, the mode resuming) leave them hidden.
		public static bool bringInHidden = false;

		// Errand (DummyActions): which dummy and what it does when it gets there. (Kill used to walk over too; the
		// body vanished on other players' screens, so it's now DummyActions.Kill: spawn, kill, despawn.)
		public enum ErrandKind { Report, Meeting }
		private static ErrandKind errandKind;
		private static PlayerControl errandDummy;
		private static DeadBody errandBody;
		private static Vector2 errandSpot;
		// The mode that was running before, put back once the errand is over
		private static Mode errandReturn = Mode.Off;
		private static float errandRepath;
		// The dummy's spot has been re-sent to everyone since it arrived (see ErrandUpdate)
		private static bool errandSynced;
		// How close it has to get first
		private const float ErrandReach = 0.6f;
		private const float ErrandTimeout = 25f;

		public static bool ErrandRunning => _mode == Mode.Errand;
		public static string ErrandStatus
		{
			get
			{
				switch(errandKind)
				{
					case ErrandKind.Report: return "Walking to the body to report it...";
					default: return "Walking to the emergency button...";
				}
			}
		}

		// Sends `dummy` off on an errand; the other dummies stand still until it's done
		public static void StartErrand(ErrandKind kind, PlayerControl dummy, DeadBody body, Vector2 spot)
		{
			// Coming back to a one-shot would just repeat it, so those come back as Off
			if(_mode != Mode.Errand) errandReturn = _mode == Mode.Gather || _mode == Mode.Bring || _mode == Mode.VentSync ? Mode.Off : _mode;
			errandKind = kind;
			errandDummy = dummy;
			errandBody = body;
			errandSpot = spot;
			errandRepath = 0f;
			errandSynced = false;
			mode = Mode.Errand;
		}

		// Vanish/Appear (DummyActions) and an errand's last step: an instant jump that works whatever mode is on, or with
		// movement off. Done like Bring: a real SnapTo, then two messages of small steps around the spot (two in case one
		// is lost), since other clients don't move a dummy for a SnapTo alone. The mode leaves the dummy alone meanwhile.
		public enum TeleportKind { Move, Vanish, Appear }
		private class Teleport
		{
			public PlayerControl dummy;
			public Vector2 spot;
			public TeleportKind kind;
			public int step;
			// Run the whole teleport once more after this one (a discreet dummy's first trip in)
			public bool again;
		}
		private static readonly List<Teleport> teleports = new List<Teleport>();
		private const int TeleportSteps = 3;
		// How far ahead a snap's sequence id jumps. Other clients only take a SnapTo (or movement point) with an id
		// newer than the last one they saw, and their copy of a dummy runs a few ids ahead of what we track (it
		// snaps itself while being set up). With a skip of 3 the snap was dropped and only the last few points
		// got through, so the dummy walked in from off the map instead of jumping (tested 2026-12-15). Well
		// inside the 32767 window the game compares ids in.
		private const int SnapIdSkip = 100;
		// Other clients play queued movement instantly (setting the body straight onto each point) only while MORE
		// than 5 points are queued; with 5 or fewer they walk it toward the next point at normal speed
		// (CustomNetworkTransform.MoveTowardNextPoint). With 4 points the dummies walked in from off the map, so
		// each message carries 8: the first lands it on the spot, the rest are tiny steps there.
		private const int TeleportStepsPerMessage = 8;

		public static void TeleportTo(PlayerControl dummy, Vector2 spot, TeleportKind kind, bool twice = false)
		{
			if(dummy == null) return;
			teleports.RemoveAll(t => t.dummy == dummy);
			teleports.Add(new Teleport { dummy = dummy, spot = spot, kind = kind, again = twice });
			// Hidden straight away, so the mode stops moving it
			if(kind == TeleportKind.Vanish) DummySpawner.Hide(dummy);
		}

		public static bool IsTeleporting(PlayerControl dummy)
		{
			return dummy != null && teleports.Exists(t => t.dummy == dummy);
		}

		// Sends the next step of each waiting teleport, oldest first, up to `budget` messages. Returns how many went out.
		private static int SendTeleports(int budget)
		{
			if(teleports.Count == 0 || budget <= 0) return 0;

			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();
			BatchedMessage reliable = new BatchedMessage();
			BatchedMessage unreliable = new BatchedMessage((int)network.Constants.OwnerIds.Everyone, SendOption.None);
			int sent = 0;
			foreach(Teleport t in teleports.ToArray())
			{
				if(sent >= budget) break;

				PlayerControl dummy = t.dummy;
				CustomNetworkTransform netTransform = dummy != null ? dummy.NetTransform : null;
				if(netTransform == null || !DummySpawner.IsDummy(dummy))
				{
					teleports.Remove(t);
					continue;
				}

				State state = GetState(dummy, netTransform);
				if(t.step == 0)
				{
					// Drop whatever the mode had planned for it
					state.pending.Clear();
					state.dash.Clear();
					state.bringSnap = null;
					state.needsSnap = false;
					state.snapSpot = null;
					state.jiggleFrames = 0;
					state.route = null;
					state.routeIndex = 0;
					state.onPath = false;
					state.idleUntil = 0f;

					// Skip a few ids, so nothing still in flight from before can pull it back
					state.sequenceId = (ushort)(state.sequenceId + SnapIdSkip);
					reliable = Room(reliable, packingLimit, SendOption.Reliable);
					reliable.QueueSnapToRaw(netTransform, t.spot, state.sequenceId);
					netTransform.enabled = true;
					netTransform.SnapTo(t.spot, state.sequenceId);
				}
				else
				{
					List<Vector2> steps = new List<Vector2>(TeleportStepsPerMessage);
					for(int k = 0; k < TeleportStepsPerMessage; k++)
					{
						float side = k % 2 == 0 ? 1f : -1f;
						bool onSpot = k == 0 || k == TeleportStepsPerMessage - 1;
						steps.Add(onSpot ? t.spot : t.spot + new Vector2(0.02f * side, 0.01f * side));
					}
					unreliable = Room(unreliable, packingLimit, SendOption.None);
					QueueMovement(unreliable, netTransform, (ushort)(state.sequenceId + 1), steps);
					state.sequenceId = (ushort)(state.sequenceId + steps.Count);

					// The same steps on our own screen
					netTransform.enabled = true;
					netTransform.lastSequenceId = state.sequenceId;
					foreach(Vector2 step in steps) netTransform.incomingPosQueue.Enqueue(step);
				}

				state.position = t.spot;
				state.lastSent = Time.fixedTime;
				t.step++;
				sent++;
				if(t.step >= TeleportSteps)
				{
					if(t.again)
					{
						// Once more from the start (the next tick), still hidden from the mode until it's done
						t.again = false;
						t.step = 0;
					}
					else
					{
						teleports.Remove(t);
						if(t.kind == TeleportKind.Appear) DummySpawner.Unhide(dummy);
					}
				}
			}

			if(unreliable.msgCount > 0) unreliable.FinishBatch(); else unreliable.writer.Recycle();
			if(reliable.msgCount > 0) reliable.FinishBatch(); else reliable.writer.Recycle();
			return sent;
		}

		private static void EndErrand(string problem)
		{
			if(problem != null) Hydra.notifications.Send("Dummies", $"Errand stopped: {problem}", 5);
			errandDummy = null;
			errandBody = null;
			mode = errandReturn;
		}

		// Control: which dummy (its place in the spawn order) or all of them, and the keys' direction this frame
		// (set by the keyboard patch in DummiesSection, which keeps our own player still meanwhile)
		public static int controlIndex = 0;
		public static bool controlAll = false;
		public static Vector2 controlInput = Vector2.zero;
		public static bool Controlling => _mode == Mode.Control && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && DummySpawner.Count > 0;
		// Whether the camera was moved off us (onto a dummy or the anchor). A plain bool, not a check on the dummy
		// itself: once that dummy is despawned Unity calls the destroyed object null, and the camera was never put back
		private static bool cameraMoved;
		private static DummyCameraAnchor cameraAnchor;

		// An empty object the camera can follow, kept in the middle of the dummies while controlling all of them
		internal class DummyCameraAnchor : MonoBehaviour
		{
			public DummyCameraAnchor(System.IntPtr ptr) : base(ptr) { }
		}

		private static DummyCameraAnchor MiddleOfDummies()
		{
			List<PlayerControl> dummies = DummySpawner.Live();
			if(dummies.Count == 0) return null;

			Vector2 sum = Vector2.zero;
			int counted = 0;
			foreach(PlayerControl dummy in dummies)
			{
				if(dummy == null) continue;
				sum += (Vector2)dummy.transform.position;
				counted++;
			}
			if(counted == 0) return null;

			if(cameraAnchor == null)
			{
				if(!Il2CppInterop.Runtime.Injection.ClassInjector.IsTypeRegisteredInIl2Cpp<DummyCameraAnchor>())
				{
					Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<DummyCameraAnchor>();
				}
				GameObject anchor = new GameObject("HydraDummyCameraAnchor");
				cameraAnchor = anchor.AddComponent<DummyCameraAnchor>();
			}

			Vector2 middle = sum / counted;
			float z = PlayerControl.LocalPlayer != null ? PlayerControl.LocalPlayer.transform.position.z : 0f;
			cameraAnchor.transform.position = new Vector3(middle.x, middle.y, z);
			return cameraAnchor;
		}

		public static PlayerControl ControlledDummy()
		{
			List<PlayerControl> dummies = DummySpawner.Live();
			if(dummies.Count == 0) return null;
			controlIndex = ((controlIndex % dummies.Count) + dummies.Count) % dummies.Count;
			return dummies[controlIndex];
		}

		// Camera (and, in a game, the vision shadow) on the controlled dummy while controlling one, back on us after
		private static void UpdateControlCamera()
		{
			MonoBehaviour want = null;
			try { want = !Controlling ? null : controlAll ? MiddleOfDummies() : ControlledDummy(); }
			catch(System.Exception e) { Hydra.Log.LogError($"[Dummy Control] anchor: {e}"); }
			// Nothing to do when not controlling and nothing to put back
			if(want == null && !cameraMoved) return;

			try
			{
				FollowerCamera camera = Camera.main != null ? Camera.main.GetComponent<FollowerCamera>() : null;
				PlayerControl local = PlayerControl.LocalPlayer;

				if(want != null)
				{
					// Re-applied whenever something else (Spectate, the game) moved the camera away meanwhile
					if(camera != null && (camera.Target == null || camera.Target != want)) camera.SetTarget(want);
					// Our own vision would hide the dummy's surroundings
					if(HudManager.Instance != null && HudManager.Instance.ShadowQuad != null) HudManager.Instance.ShadowQuad.gameObject.SetActive(false);
					cameraMoved = true;
					return;
				}

				// Control ended (or the dummy was despawned): back to whoever Spectate Player is watching, or to us
				cameraMoved = false;
				visuals.SpectatePlayer spectate = ModuleManager.spectatePlayer;
				bool spectating = spectate != null && spectate.Enabled && spectate.target != null;
				if(camera != null)
				{
					if(spectating) camera.SetTarget(spectate.target);
					else if(local != null) camera.SetTarget(local);
				}

				if(HudManager.Instance != null && HudManager.Instance.ShadowQuad != null && local != null && local.Data != null)
				{
					bool shadow = !spectating && !RoleManager.IsGhostRole(local.Data.RoleType);
					HudManager.Instance.ShadowQuad.gameObject.SetActive(shadow);
				}
			}
			catch(System.Exception e)
			{
				Hydra.Log.LogError($"[Dummy Control] camera: {e}");
			}
		}

		// Formation
		public static DummyShapes.Shape shape = DummyShapes.Shape.Circle;
		public static int formationCount = 12;
		public static float formationSpacing = 0.5f;
		public static string formationText = "HI";
		// Turns a second (0 = still), and whether the shape grows and shrinks
		public static float formationSpin = 0f;
		// Grid size; the dummy count is columns x rows
		public static int gridColumns = 4;
		public static int gridRows = 3;
		public static bool formationClockwise = false;
		// Fixed turn in degrees (Grid and Line)
		public static float formationRotation = 0f;
		public static bool formationPulse = false;
		// Text: slide a long message through a window instead of spelling it all at once
		public static bool textScroll = false;
		public static int scrollWidth = 18;
		public static float scrollSpeed = 4f;
		public static int MaxTextLength => textScroll ? 40 : 12;

		// Delay Follow: a normal follow line, but each dummy reacts `leaderDelay` seconds after the one in
		// front of it, so a move ripples down the line
		public static bool followLeader = false;

		public static float leaderDelay = 0.3f;
		// Per frame, how long the trail was then (counting points trimmed off the front), so a dummy can
		// follow the trail as it was a few delays ago
		private static readonly List<int> trailEndHistory = new List<int>();
		private static int trailTrimmed = 0;
		private const int MaxTrailEndHistory = 6000;
		// Swarm: how far from the target they buzz
		public static float swarmSpread = 1.5f;
		// Chase: how close they get
		public static float chaseDistance = 0.8f;

		// Surround Everyone
		public static int surroundPerPlayer = 4;

		// Always on (no toggle): spawn or remove dummies to match what Formation/Pattern/Surround All need
		public static bool autoSpawn = true;

		// Pattern (DummyHands.PatternNames)
		public static int pattern = 0;
		public static int patternCount = 6;
		public static float patternSpeed = 1f;
		// A dummy is far bigger than a hand, so the hand paths are scaled up by this
		public static float patternSize = 1.5f;
		// Switch to the next pattern every few seconds
		public static bool patternCycle = false;
		public static float patternCycleSeconds = 6f;

		private const float TickInterval = 0.1f;
		// Messages (movement, snaps) per tick, 10 ticks a second: 12 (120 a second) for up to SmallCrowd dummies,
		// sliding down to 5 (50 a second) at BigCrowd and above. Past that, dummies just move choppier.
		private const int MaxMessagesPerTick = 12;
		private const int MinMessagesPerTick = 5;
		private const int SmallCrowd = 10;
		private const int BigCrowd = 40;

		private static int MessagesPerTick(int dummyCount)
		{
			if(dummyCount <= SmallCrowd) return MaxMessagesPerTick;
			if(dummyCount >= BigCrowd) return MinMessagesPerTick;
			float t = (dummyCount - SmallCrowd) / (float)(BigCrowd - SmallCrowd);
			return Mathf.RoundToInt(Mathf.Lerp(MaxMessagesPerTick, MinMessagesPerTick, t));
		}
		// Frames a dummy may have waiting to send. CustomNetworkTransform skips ahead past 12 queued frames
		private const int MaxPending = 10;
		private const float FollowSpacing = 0.75f;
		// Past this a dummy runs to catch up; past SnapDistance it snaps to its spot
		private const float CatchUpDistance = 2.5f;
		private const float SnapDistance = 10f;
		// A bigger single-frame step than this means the target vented, teleported or got moved by a meeting
		private const float CopyMaxFrameStep = 1f;
		private const int MaxTrailPoints = 4000;
		private const float WanderIdleChance = 0.35f;
		private const float GatherSpacing = 0.4f;
		private const float OneShotTimeout = 8f;
		private const float AutoSpawnInterval = 0.5f;

		private class State
		{
			public Vector2 position;
			public Vector2 direction;
			public float nextTurn;
			public float idleUntil;
			public float facing = 1f;
			// The id of the newest position we've assigned (sent or waiting)
			public ushort sequenceId;
			// Positions waiting to be sent, and the id of the first one
			public readonly List<Vector2> pending = new List<Vector2>();
			public ushort pendingFirstId;
			public float lastSent;
			// Snap to snapSpot (or, for Follow, the dummy's place in the line) before walking again
			public bool needsSnap;
			public Vector2? snapSpot;
			// A long jump, played as a very fast dash: one far-apart point per frame (other clients don't move a
			// dummy for a SnapTo or a single far-away point, but they do play ordinary movement points at any speed)
			public readonly Queue<Vector2> dash = new Queue<Vector2>();
			// Bring: a real SnapTo waiting to go out, then a few small jiggle steps around that spot afterwards, so
			// clients that kept the dummy where it was get ordinary movement right at the new spot
			public Vector2? bringSnap;
			public Vector2 bringSpot;
			public int jiggleFrames;
			// Do Tasks / Vent: the walking route around the walls, and how far along it the dummy is
			public List<Vector2> route;
			public int routeIndex;
			public Vent vent;
			// Vent: the vent this one comes out of
			public Vent exitVent;
			public bool inVent;
			public float exitAt;
			public float wanderUntil;
			// Reached its moving spot (Pattern, Formation, Surround), so it follows it exactly from now on, however fast
			public bool onPath;
		}

		private static readonly Dictionary<PlayerControl, State> states = new Dictionary<PlayerControl, State>();
		private static readonly List<Vector2> trail = new List<Vector2>();
		private static Vector2? lastTargetPosition;
		private static PlayerControl lastTarget;
		private static Mode lastMode = Mode.Off;
		private static float nextTick;
		private static float nextAutoSpawn;
		// Automatic spawning waits for the needed count to hold still for a moment (dragging a slider, typing)
		private static int lastRequired = -1;
		private static float requiredSince;
		private const float AutoSpawnSettle = 1f;
		// Spawned or removed per automatic step; the next step re-checks what's still needed
		private const int AutoSpawnChunk = 10;
		private static float formationAngle;
		private static float lastFormationTurn;
		// Units a dash covers per frame
		private const float DashStep = 1f;
		private static float surroundAngle;
		private static int lastPattern = -1;
		private static float nextPatternCycle;
		// Pattern time, advanced a frame at a time so changing the speed doesn't jump everyone along the path
		private static float patternTime;
		private static float oneShotStarted;
		// Routes are worked out a few per frame at most (each one is a search across the map)
		private static int pathsThisFrame;
		// Vent: 0 walking to the vents, 1 inside, 2 moving to the exit vent, 3 coming out
		private static int ventPhase;
		private static float ventPhaseSince;
		private static Vent ventExit;

		private static List<Vector2> formationSpots = new List<Vector2>();
		private static DummyShapes.ScrollStrip scrollStrip;
		private static float scrollOffset;
		private static bool Scrolling => shape == DummyShapes.Shape.Text && textScroll;
		private static string formationKey = "";
		// The layout changed: walk to the new spots instead of jumping
		private static bool formationChanged = false;

		public static PlayerControl ResolveTarget()
		{
			PlayerControl t = target;
			if(t == null || t.Data == null || t.Data.Disconnected || DummySpawner.IsDummy(t)) return PlayerControl.LocalPlayer;
			return t;
		}

		public static void Reset()
		{
			lastRequired = -1;
			states.Clear();
			trail.Clear();
			trailTrimmed = 0;
			trailEndHistory.Clear();
			lastTargetPosition = null;
			lastTarget = null;
			lastMode = Mode.Off;
			bringInHidden = false;
			errandDummy = null;
			teleports.Clear();
			controlInput = Vector2.zero;
		}

		// Movement off (Despawn All uses it, so nothing spawns the dummies straight back). Returns whether it was on.
		public static bool StopEverything()
		{
			bool wasOn = _mode != Mode.Off;
			ExitVentsNow();
			mode = Mode.Off;
			return wasOn;
		}

		// How many spots the current Formation settings need (Text: one per lit pixel)
		public static int FormationSpotCount()
		{
			RebuildFormationSpots();
			return formationSpots.Count;
		}

		// Whether the current mode spawns and removes dummies itself to keep the number it needs (Formation, Pattern,
		// Surround All with automatic spawning on). Those dummies belong to the mode, so "Copy of" re-skins them.
		public static bool ManagesDummyCount => autoSpawn && RequiredDummies() >= 0;

		// How many dummies the current mode needs, or -1 when it works with any number
		public static int RequiredDummies()
		{
			switch(mode)
			{
				case Mode.Pattern: return Mathf.Max(1, patternCount);
				case Mode.SurroundAll: { int players = SurroundPlayers().Count; return players > 0 ? players * Mathf.Max(1, surroundPerPlayer) : -1; }
				// An empty text has no spots: that means "nothing to build", not "remove every dummy"
				// An empty text has no spots: that means "nothing to build", not "remove every dummy"
				case Mode.Formation: { int spots = FormationSpotCount(); return spots > 0 ? spots : -1; }
				default: return -1;
			}
		}

		[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
		private static class Tick
		{
			private static void Postfix(PlayerControl __instance)
			{
				// Run once per physics frame, driven by our own player
				if(__instance == null || !__instance.AmOwner || __instance != PlayerControl.LocalPlayer) return;
				// Before the host check, so losing host mid-control still puts the camera back
				if(AmongUsClient.Instance != null) UpdateControlCamera();
				if(AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;

				if(mode == Mode.Off)
				{
					// Vanish/Appear still go out with movement off (not during meetings: everyone is held in place)
					if(teleports.Count > 0 && MeetingHud.Instance == null && ExileController.Instance == null && Time.fixedTime >= nextTick)
					{
						nextTick = Time.fixedTime + TickInterval;
						try { SendTeleports(MessagesPerTick(DummySpawner.Count)); }
						catch(System.Exception e)
						{
							Hydra.Log.LogError($"[Dummy Teleport] {e}");
							teleports.Clear();
						}
					}
					return;
				}

				try
				{
					Frame(__instance);
				}
				catch(System.Exception e)
				{
					Hydra.Log.LogError($"[Dummy Movement] {e}");
					try { ExitVentsNow(); } catch { }
					mode = Mode.Off;
					Hydra.notifications.Send("Dummies", "Dummy movement hit an error and was turned off. Check the log.", 5);
				}
			}
		}

		private static void Frame(PlayerControl local)
		{
			// Players are held in place during meetings and the ejection, so the dummies wait too
			if(MeetingHud.Instance != null || ExileController.Instance != null)
			{
				// Vent's timers wait too
				ventPhaseSince += Time.fixedDeltaTime;
				return;
			}

			PlayerControl who = ResolveTarget();
			if(who == null) return;

			if(Time.fixedTime >= nextAutoSpawn)
			{
				nextAutoSpawn = Time.fixedTime + AutoSpawnInterval;
				AutoSpawn(who);
			}

			List<PlayerControl> dummies = DummySpawner.Live();
			if(dummies.Count == 0)
			{
				// Nothing left to move
				states.Clear();
				return;
			}

			pathsThisFrame = 0;
			bool restarted = restartRequested || mode != lastMode || who != lastTarget;
			// Only a mode picked in the tab brings hidden dummies in
			bool bringIn = restarted && bringInHidden;
			if(restarted) bringInHidden = false;
			if(restarted && mode == Mode.VentSync && (ShipStatus.Instance == null || ShipStatus.Instance.AllVents == null || ShipStatus.Instance.AllVents.Count < 2))
			{
				Hydra.notifications.Send("Dummies", "Vent only works during a game (the lobby has no vents).", 4);
				restartRequested = false;
				mode = Mode.Off;
				return;
			}
			// Leaving or restarting Vent part-way: bring anyone still inside back out first
			if(restarted) ExitVentsNow();
			if(restarted)
			{
				ventPhase = 0;
				ventPhaseSince = Time.fixedTime;
				ventExit = null;
				restartRequested = false;
				patternTime = 0f;
				formationAngle = 0f;
				scrollOffset = 0f;
				nextPatternCycle = Time.fixedTime + patternCycleSeconds;
				trail.Clear();
				trailEndHistory.Clear();
				lastTargetPosition = null;
				lastMode = mode;
				lastTarget = who;
				oneShotStarted = Time.fixedTime;
			}

			Vector2 targetPosition = who.transform.position;
			Vector2 targetDelta = lastTargetPosition.HasValue ? targetPosition - lastTargetPosition.Value : Vector2.zero;
			lastTargetPosition = targetPosition;

			if(mode == Mode.Follow)
			{
				// Starting to follow: lay out a line behind the target and snap everyone into it
				if(restarted || trail.Count == 0) SeedTrailBehind(who, dummies.Count);
				else if(Vector2.Distance(trail[trail.Count - 1], targetPosition) > 0.02f)
				{
					trail.Add(targetPosition);
					if(trail.Count > MaxTrailPoints)
					{
						trailTrimmed += trail.Count - MaxTrailPoints;
						trail.RemoveRange(0, trail.Count - MaxTrailPoints);
					}
				}

				if(followLeader)
				{
					trailEndHistory.Add(trailTrimmed + trail.Count);
					if(trailEndHistory.Count > MaxTrailEndHistory) trailEndHistory.RemoveRange(0, trailEndHistory.Count - MaxTrailEndHistory);
				}
			}

			if(mode == Mode.Formation)
			{
				RebuildFormationSpots();
				if(Scrolling && scrollStrip != null && scrollStrip.pixels > 0)
				{
					scrollOffset += Time.fixedDeltaTime * Mathf.Max(0.5f, scrollSpeed);
					formationSpots = DummyShapes.ScrollSpots(scrollStrip, scrollOffset, Mathf.Max(0.2f, formationSpacing));
				}
			}
			bool formationMoved = formationChanged;
			formationChanged = false;

			// Normal walking speed (base speed x the lobby's speed setting), read without Hydra's own speed hack so
			// dummies never look sped up. One frame's worth of walking:
			float frameStep = local.MyPhysics.Speed * local.MyPhysics.SpeedMod * Time.fixedDeltaTime;

			if(mode == Mode.Pattern)
			{
				patternTime += Time.fixedDeltaTime * Mathf.Max(0.1f, patternSpeed) * 2.5f;
				if(patternCycle && Time.fixedTime >= nextPatternCycle)
				{
					nextPatternCycle = Time.fixedTime + Mathf.Max(1f, patternCycleSeconds);
					pattern = (pattern + 1) % DummyHands.PatternNames.Length;
				}
			}

			// A new pattern: walk over to it instead of jumping there
			bool patternChanged = pattern != lastPattern;
			lastPattern = pattern;

			if(mode == Mode.Formation)
			{
				// Spin off: back to the shape's own way up
				if(formationSpin == 0f) formationAngle = 0f;
				else formationAngle += Time.fixedDeltaTime * formationSpin * (formationClockwise ? -1f : 1f);
				if(formationAngle < 0f) formationAngle += Mathf.PI * 2f;
				if(formationAngle > Mathf.PI * 2f) formationAngle -= Mathf.PI * 2f;

				// A sudden turn (rotation slider, spin switched off): walk to the new spots instead of jumping
				float turn = FormationTurn();
				if(Mathf.Abs(Mathf.DeltaAngle(turn * Mathf.Rad2Deg, lastFormationTurn * Mathf.Rad2Deg)) > 10f) formationMoved = true;
				lastFormationTurn = turn;
			}

			List<PlayerControl> surround = null;
			if(mode == Mode.SurroundAll)
			{
				surround = SurroundPlayers();
				surroundAngle += Time.fixedDeltaTime * 0.8f;
				if(surroundAngle > Mathf.PI * 2f) surroundAngle -= Mathf.PI * 2f;
			}

			bool allArrived = true;
			for(int i = 0; i < dummies.Count; i++)
			{
				PlayerControl dummy = dummies[i];
				CustomNetworkTransform netTransform = dummy.NetTransform;
				if(netTransform == null) continue;

				// Vanishing, appearing or being re-sent before an errand's last step: SendTeleports moves it
				if(IsTeleporting(dummy)) continue;

				// Spawned discreetly and still off the map: left alone until a mode is picked
				bool hiddenDummy = DummySpawner.IsHidden(dummy);
				if(hiddenDummy && !bringIn) continue;

				State state = GetState(dummy, netTransform);

				if(restarted)
				{
					// A snap queued by the previous mode would drag the dummy to that mode's old spot
					state.onPath = false;
					state.needsSnap = false;
					state.snapSpot = null;
					state.dash.Clear();
					state.bringSnap = null;
					state.jiggleFrames = 0;
					state.route = null;
					state.routeIndex = 0;
					state.vent = null;
					state.inVent = false;
					state.exitVent = null;
					state.idleUntil = 0f;
					if(mode == Mode.Follow) { state.needsSnap = true; state.snapSpot = null; }
					if(mode == Mode.Bring)
					{
						state.bringSnap = targetPosition + Sunflower(i) * GatherSpacing;
						state.bringSpot = state.bringSnap.Value;
						state.pending.Clear();
					}
				}
				// Brought in from off the map next to the target with Appear's teleport (twice on a discreet dummy's first
				// trip in); it stays hidden from the mode until that's done, then the mode carries on from there
				if(hiddenDummy)
				{
					TeleportTo(dummy, targetPosition + Sunflower(i) * GatherSpacing, TeleportKind.Appear, DummySpawner.TakeFirstBringIn(dummy));
					allArrived = false;
					continue;
				}
				if(patternChanged && mode == Mode.Pattern) state.onPath = false;
				if(formationMoved && mode == Mode.Formation) state.onPath = false;

				if(state.needsSnap)
				{
					Vector2? spot = state.snapSpot;
					if(!spot.HasValue && mode == Mode.Follow && trail.Count > 0) spot = TrailPointBehind((i + 1) * FollowSpacing);
					state.needsSnap = false;
					state.snapSpot = null;
					if(spot.HasValue) StartDash(state, spot.Value);
				}
				// Bring: nothing moves until the snap has gone out (Send does it)
				if(state.bringSnap.HasValue)
				{
					allArrived = false;
					continue;
				}

				bool dashing = state.dash.Count > 0;
				if(dashing) allArrived = false;

				// Waiting for its turn to send: stand still rather than pile up frames. Moving shapes keep time instead,
				// dropping the oldest unsent frame (other clients skip that bit of the path)
				if(state.pending.Count >= MaxPending)
				{
					if(!state.onPath)
					{
						allArrived = false;
						continue;
					}
					state.pending.RemoveAt(0);
					state.pendingFirstId++;
				}

				Vector2? next = null;
				if(state.jiggleFrames > 0)
				{
					// Small steps either side of the spot, ending on it
					state.jiggleFrames--;
					float side = state.jiggleFrames % 2 == 0 ? 1f : -1f;
					next = state.jiggleFrames == 0 ? state.bringSpot : state.bringSpot + new Vector2(0.06f * side, 0.03f * side);
				}
				else if(dashing) next = state.dash.Dequeue();
				else switch(mode)
				{
					case Mode.Wander: next = WanderFrame(dummy, state, frameStep); break;
					case Mode.Follow:
						next = FollowFrame(state, frameStep, (i + 1) * FollowSpacing, followLeader ? DelayedTrailEnd(i) : trail.Count);
						break;
					case Mode.Swarm: next = SwarmFrame(state, targetPosition, i, frameStep); break;
					case Mode.Chase: next = ChaseFrame(state, targetPosition, i, frameStep); break;
					case Mode.Tasks: next = TaskFrame(dummy, state, frameStep); break;
					case Mode.VentSync: next = ventPhase == 0 ? VentWalkFrame(dummy, state, frameStep) : null; break;
					case Mode.CopyMovement: next = CopyFrame(dummy, state, targetDelta); break;
					case Mode.Control: next = ControlFrame(dummy, state, i, dummies.Count, frameStep); break;
					case Mode.Errand: next = dummy == errandDummy ? ErrandFrame(dummy, state, frameStep) : null; break;

					case Mode.Formation:
						// Extras (only when automatic spawning is off) just stay where they are
						// A still shape is walked into all the way; a spinning/pulsing one is caught from a unit away
						if(i < formationSpots.Count)
						{
							bool moving = formationSpin != 0f || formationPulse || Scrolling;
							Vector2 spot = FormationSpot(targetPosition, i);
							// Scrolling: a dummy whose pixel slid off the left goes round to the right edge as a dash,
							// so other players see it travel rather than staying put
							if(Scrolling && state.onPath && Vector2.Distance(state.position, spot) > 1.5f)
							{
								StartDash(state, spot);
								next = state.dash.Dequeue();
								break;
							}
							// Walking pace into a still shape; twice that to catch a moving one
							next = PatternFrame(state, spot, moving ? frameStep : frameStep * 0.5f, moving ? 1f : frameStep * 1.5f);
						}
						break;

					case Mode.SurroundAll:
						if(surround.Count > 0) next = PatternFrame(state, SurroundSpot(surround, i, dummies.Count), frameStep);
						break;

					case Mode.Gather:
						next = GoalFrame(state, targetPosition + Sunflower(i) * GatherSpacing, frameStep);
						break;

					case Mode.Pattern:
						next = PatternFrame(state, PatternSpot(who, i, dummies.Count), frameStep);
						break;

				}

				// Just decided to snap: not there yet
				if(state.needsSnap) allArrived = false;
				if(!next.HasValue) continue;
				allArrived = false;

				if(next.Value.x != state.position.x) state.facing = next.Value.x > state.position.x ? 1f : -1f;

				state.sequenceId++;
				if(state.pending.Count == 0) state.pendingFirstId = state.sequenceId;
				state.pending.Add(next.Value);
				state.position = next.Value;

				// Walk it on our own screen too, one position per frame like everyone else's copy
				netTransform.enabled = true;
				netTransform.lastSequenceId = state.sequenceId;
				netTransform.incomingPosQueue.Enqueue(next.Value);
			}

			if(mode == Mode.VentSync && !restarted) VentSyncUpdate(dummies);
			if(mode == Mode.Errand && !restarted) ErrandUpdate(dummies);

			// Bring is done once every snap has gone out
			if(mode == Mode.Bring && !restarted)
			{
				bool waiting = false;
				// Until every dash has played and been sent
				foreach(State state in states.Values) waiting |= state.bringSnap.HasValue || state.jiggleFrames > 0 || state.needsSnap || state.dash.Count > 0 || state.pending.Count > 0;
				if(!waiting || Time.fixedTime - oneShotStarted > OneShotTimeout) mode = Mode.Off;
			}

			// Gather ends on its own once everyone is there (or after a while, if someone is stuck).
			// Snaps still waiting are dropped, so they can't pull the dummies anywhere later.
			// It also waits until the last steps have actually been sent, or other players see them stop short.
			bool flushed = true;
			foreach(State state in states.Values) flushed &= state.pending.Count == 0;
			float gatherTime = Time.fixedTime - oneShotStarted;
			if(mode == Mode.Gather && !restarted && (((allArrived || gatherTime > OneShotTimeout) && flushed) || gatherTime > OneShotTimeout + 3f))
			{
				foreach(State state in states.Values)
				{
					state.needsSnap = false;
					state.snapSpot = null;
				}
				mode = Mode.Off;
			}

			if(Time.fixedTime >= nextTick)
			{
				nextTick = Time.fixedTime + TickInterval;
				// Teleports share the tick's message budget with movement
				int teleportMessages = SendTeleports(MessagesPerTick(dummies.Count));
				Send(dummies, who, teleportMessages);
				ForgetStale(dummies);
			}
		}

		// Formation/Pattern/Surround Everyone want an exact number of dummies. Spawn or remove the
		// difference, a few at a time (DummySpawner spaces them out), with new ones appearing right on their spot.
		private static void AutoSpawn(PlayerControl who)
		{
			// Wait while the formation text is being typed, or every letter would spawn and remove dummies
			// Nothing may spawn between the game starting and the intro finishing (it would freeze the intro)
			if(!autoSpawn || !DummySpawner.SpawningAllowed || ui.sections.DummiesSection.IsTypingText) return;

			int have = DummySpawner.Live().Count;
			int required = RequiredDummies();

			// Wait for the number to settle, so dragging a slider doesn't spawn and remove dummies all the way
			if(required != lastRequired)
			{
				lastRequired = required;
				requiredSince = Time.fixedTime;
				return;
			}
			if(Time.fixedTime - requiredSince < AutoSpawnSettle) return;

			if(DummySpawner.IsSpawning || DummyOutfits.Running || required < 0 || required == have) return;

			// A chunk at a time; the next step re-checks, so a change of mind mid-way doesn't run to the end
			if(required > have)
			{
				if(DummyOutfits.Active)
				{
					DummyOutfits.SpawnAuto(required - have, index => SpotFor(who, index),
						() => DummyOutfits.Active && autoSpawn && !ui.sections.DummiesSection.IsTypingText && who != null && RequiredDummies() > DummySpawner.Count);
					return;
				}

				// Only picked when spawning: with Mix, every pick moves on to the next player
				PlayerControl source = DummySpawner.SpawnSource();
				if(source == null) return;
				DummySpawner.SpawnMany(source, Mathf.Min(AutoSpawnChunk, required - have), index => SpotFor(who, index), false);
			}
			else
			{
				DummySpawner.DespawnNewest(Mathf.Min(AutoSpawnChunk, have - required));
			}
		}

		// Where a newly spawned dummy with this index should appear
		private static Vector2? SpotFor(PlayerControl who, int index)
		{
			if(who == null) return null;
			Vector2 center = who.transform.position;

			switch(mode)
			{
				case Mode.Formation:
					RebuildFormationSpots();
					return index < formationSpots.Count ? FormationSpot(center, index) : (Vector2?)null;

				case Mode.SurroundAll:
				{
					List<PlayerControl> players = SurroundPlayers();
					if(players.Count == 0) return null;
					return SurroundSpot(players, index, players.Count * Mathf.Max(1, surroundPerPlayer));
				}

				case Mode.Pattern:
					return PatternSpot(who, index, Mathf.Max(1, patternCount));

				default:
					return null;
			}
		}

		private static void RebuildFormationSpots()
		{
			int count = Mathf.Max(1, formationCount);
			string key = $"{shape}|{count}|{(shape == DummyShapes.Shape.Text && textScroll ? $"scroll{scrollWidth}" : "")}|{gridColumns}x{gridRows}|{formationSpacing:0.00}|{formationText}|{(shape == DummyShapes.Shape.Custom ? DummyCustomShapes.Version : 0)}";
			if(key == formationKey) return;

			formationKey = key;
			formationChanged = true;
			if(shape == DummyShapes.Shape.Text && textScroll)
			{
				scrollStrip = DummyShapes.BuildScrollStrip(formationText, scrollWidth);
				formationSpots = string.IsNullOrWhiteSpace(formationText)
					? new List<Vector2>()
					: DummyShapes.ScrollSpots(scrollStrip, scrollOffset, Mathf.Max(0.2f, formationSpacing));
				return;
			}
			scrollStrip = null;
			formationSpots = shape == DummyShapes.Shape.Grid
				? DummyShapes.Grid(Mathf.Max(1, gridColumns), Mathf.Max(1, gridRows), Mathf.Max(0.2f, formationSpacing))
				: DummyShapes.Build(shape, count, Mathf.Max(0.2f, formationSpacing), formationText);
		}

		private static State GetState(PlayerControl dummy, CustomNetworkTransform netTransform)
		{
			if(states.TryGetValue(dummy, out State state)) return state;

			state = new State
			{
				position = dummy.transform.position,
				direction = RandomDirection(),
				nextTurn = Time.time + Random.Range(1.5f, 4f),
				sequenceId = netTransform.lastSequenceId,
			};
			states[dummy] = state;
			return state;
		}

		// Sends waiting movement and snaps, up to MessagesPerTick, longest-waiting dummy first
		private static void Send(List<PlayerControl> dummies, PlayerControl who, int alreadySent = 0)
		{
			List<PlayerControl> order = new List<PlayerControl>(dummies.Count);
			foreach(PlayerControl dummy in dummies)
			{
				if(!states.TryGetValue(dummy, out State s)) continue;
				if(s.pending.Count > 0 || s.bringSnap.HasValue) order.Add(dummy);
			}
			if(order.Count == 0) return;
			order.Sort((a, b) => states[a].lastSent.CompareTo(states[b].lastSent));

			int packingLimit = AmongUsClient.Instance.GetMaxMessagePackingLimit();
			int budget = MessagesPerTick(dummies.Count) - alreadySent;
			if(budget <= 0) return;
			BatchedMessage unreliable = new BatchedMessage((int)network.Constants.OwnerIds.Everyone, SendOption.None);
			BatchedMessage reliable = new BatchedMessage();

			int sent = 0;
			foreach(PlayerControl dummy in order)
			{
				State state = states[dummy];
				CustomNetworkTransform netTransform = dummy.NetTransform;
				if(netTransform == null) continue;
				if(sent + 1 > budget) break;

				if(state.bringSnap.HasValue)
				{
					Vector2 spot = state.bringSnap.Value;
					reliable = Room(reliable, packingLimit, SendOption.Reliable);
					// Skip ahead (see SnapIdSkip), so every client takes the snap and nothing still in flight can pull it back
					state.sequenceId = (ushort)(state.sequenceId + SnapIdSkip);
					reliable.QueueSnapToRaw(netTransform, spot, state.sequenceId);
					netTransform.enabled = true;
					netTransform.SnapTo(spot, state.sequenceId);

					state.position = spot;
					state.pending.Clear();
					state.bringSnap = null;
					state.jiggleFrames = 8;
				}
				else if(state.pending.Count > 0)
				{
					unreliable = Room(unreliable, packingLimit, SendOption.None);
					QueueMovement(unreliable, netTransform, state.pendingFirstId, state.pending);
					state.pending.Clear();
				}

				state.lastSent = Time.fixedTime;
				sent++;
			}

			if(unreliable.msgCount > 0) unreliable.FinishBatch(); else unreliable.writer.Recycle();
			if(reliable.msgCount > 0) reliable.FinishBatch(); else reliable.writer.Recycle();
		}

		// Starts a new batch when the current one is full
		private static BatchedMessage Room(BatchedMessage batch, int packingLimit, SendOption option)
		{
			if(batch.msgCount + 1 <= packingLimit) return batch;

			batch.FinishBatch();
			return new BatchedMessage((int)network.Constants.OwnerIds.Everyone, option);
		}

		private static void QueueMovement(BatchedMessage batch, CustomNetworkTransform netTransform, ushort firstId, List<Vector2> positions)
		{
			MessageWriter message = MessageWriter.Get(SendOption.None);
			message.Write(firstId);
			message.WritePacked(positions.Count);
			foreach(Vector2 position in positions) NetHelpers.WriteVector2(position, message);
			batch.QueueDataFlag(netTransform.NetId, message);
			message.Recycle();
		}

		private static void ForgetStale(List<PlayerControl> dummies)
		{
			if(states.Count <= dummies.Count) return;

			List<PlayerControl> stale = new List<PlayerControl>();
			foreach(PlayerControl key in states.Keys)
			{
				if(!dummies.Contains(key)) stale.Add(key);
			}
			foreach(PlayerControl key in stale) states.Remove(key);
		}

		// How long one loop of each pattern takes, in pattern time (DummyHands), so the dummies can be spread evenly
		// along it
		private static readonly float[] PatternPeriods =
		{
			Mathf.PI * 2f,         // Figure 8
			Mathf.PI * 2f / 1.8f,  // Boomerang
			1f,                    // Barrage (spreads its own fists, see DummyHands.BarrageOffset)
			Mathf.PI * 2f / 0.8f,  // Tornado
		};

		// Where dummy `index` of `count` is on the pattern right now: the hand path around the target's feet, scaled
		// up to body size, with the dummies an even fraction of a loop apart
		private static Vector2 PatternSpot(PlayerControl who, int index, int count)
		{
			int which = Mathf.Clamp(pattern, 0, DummyHands.PatternNames.Length - 1);
			float facing = who.MyPhysics != null && who.MyPhysics.FlipX ? -1f : 1f;
			float t = patternTime;
			float phase = index * PatternPeriods[which] / Mathf.Max(1, count);

			Vector2 offset = which == DummyHands.Barrage
				? DummyHands.BarrageOffset(index, count, facing, t)
				: DummyHands.Position(which, Vector2.zero, facing, t + phase, 1f);
			return who.GetTruePosition() + offset * Mathf.Max(0.2f, patternSize);
		}

		// Right on the path once there; until then (just switched on, or the target moved off) walk or snap over
		private static Vector2? PatternFrame(State state, Vector2 spot, float frameStep, float lockDistance = 1f)
		{
			float distance = Vector2.Distance(state.position, spot);
			if(distance < 0.0005f) return null;

			// Once on the path, stay locked to it even when it moves more than a unit a frame
			if(state.onPath && distance < SnapDistance) return spot;
			if(distance <= lockDistance)
			{
				state.onPath = true;
				return spot;
			}

			state.onPath = false;
			return GoalFrame(state, spot, frameStep * 2f);
		}

		// Walks toward `spot`, at most `maxStep` a frame (faster when far behind), or snaps when very far
		private static Vector2? GoalFrame(State state, Vector2 spot, float maxStep)
		{
			Vector2 toSpot = spot - state.position;
			float distance = toSpot.magnitude;
			if(distance < 0.01f) return null;

			if(distance > SnapDistance)
			{
				state.needsSnap = true;
				state.snapSpot = spot;
				return null;
			}

			float step = distance > CatchUpDistance ? maxStep * 1.6f : maxStep;
			return state.position + toSpot / distance * Mathf.Min(distance, step);
		}

		private static Vector2? WanderFrame(PlayerControl dummy, State state, float frameStep)
		{
			if(Time.time < state.idleUntil) return null;

			if(Time.time >= state.nextTurn)
			{
				state.direction = RandomDirection();
				state.nextTurn = Time.time + Random.Range(1.5f, 4f);

				// Now and then stop for a moment, like a player looking around
				if(Random.value < WanderIdleChance)
				{
					state.idleUntil = Time.time + Random.Range(1f, 3f);
					return null;
				}
			}

			Vector2 next = state.position + state.direction * frameStep;
			if(!Blocked(dummy, state.position, next)) return next;

			// Something in the way: bend a little at a time (alternating sides, the closer angles first) so the
			// dummy curves around a table or console like a player would, instead of turning somewhere random
			float side = Random.value < 0.5f ? 1f : -1f;
			foreach(float bend in WanderBends)
			{
				for(int flip = 0; flip < 2; flip++)
				{
					Vector2 direction = Rotate(state.direction, bend * (flip == 0 ? side : -side));
					next = state.position + direction * frameStep;
					if(Blocked(dummy, state.position, next)) continue;

					state.direction = direction;
					return next;
				}
			}

			// Boxed in, usually because it's already overlapping something (spawned or pushed there): step out with
			// only the old thin check, so it can't stay frozen in place
			state.direction = RandomDirection();
			next = state.position + state.direction * frameStep;
			return DummyNav.Clear(state.position, next, FeetOffset(dummy), 0f) ? next : (Vector2?)null;
		}

		// Anyone left inside a vent (Vent stopped or switched part-way) comes out where they are
		private static void ExitVentsNow()
		{
			foreach(KeyValuePair<PlayerControl, State> entry in states)
			{
				State s = entry.Value;
				if(!s.inVent) continue;
				s.inVent = false;
				Vent vent = s.exitVent ?? ventExit ?? s.vent;
				s.exitVent = null;
				if(entry.Key == null || entry.Key.MyPhysics == null || vent == null) continue;
				entry.Key.MyPhysics.RpcExitVent(vent.Id);
			}
		}

		// Walks the dummy's route; null once it's at the end
		private static Vector2? RouteStep(State state, float frameStep)
		{
			if(state.route == null || state.routeIndex >= state.route.Count) return null;

			Vector2 waypoint = state.route[state.routeIndex];
			Vector2 toWaypoint = waypoint - state.position;
			float distance = toWaypoint.magnitude;
			if(distance <= frameStep)
			{
				state.routeIndex++;
				return waypoint;
			}
			return state.position + toWaypoint / distance * frameStep;
		}

		// Do Tasks: walk to a random console, "do the task" for a few seconds, pick another. In the lobby (no
		// consoles) it just wanders.
		private static Vector2? TaskFrame(PlayerControl dummy, State state, float frameStep)
		{
			ShipStatus ship = ShipStatus.Instance;
			if(ship == null || ship.AllConsoles == null || ship.AllConsoles.Length == 0) return WanderFrame(dummy, state, frameStep);
			if(Time.time < state.idleUntil) return null;
			if(Time.time < state.wanderUntil) return WanderFrame(dummy, state, frameStep);

			if(state.route != null && state.routeIndex >= state.route.Count)
			{
				// Arrived: stand at the console for a while, like doing the task
				state.route = null;
				state.idleUntil = Time.time + Random.Range(3f, 9f);
				return null;
			}

			if(state.route == null)
			{
				if(pathsThisFrame >= 1) return null;
				pathsThisFrame++;

				global::Console console = ship.AllConsoles[Random.Range(0, ship.AllConsoles.Length)];
				if(console == null) return null;
				state.route = DummyNav.FindPath(state.position, console.transform.position, FeetOffset(dummy), 0.7f);
				state.routeIndex = 0;
				if(state.route == null || state.route.Count == 0)
				{
					// Couldn't get anywhere from here (wedged against something): wander off a little first
					state.route = null;
					state.wanderUntil = Time.time + 1.5f;
				}
				return null;
			}

			return RouteStep(state, frameStep);
		}

		private static Vent NearestVent(Vector2 position)
		{
			Vent nearest = null;
			float best = float.MaxValue;
			foreach(Vent vent in ShipStatus.Instance.AllVents)
			{
				if(vent == null) continue;
				float distance = Vector2.Distance(position, vent.transform.position);
				if(distance < best) { best = distance; nearest = vent; }
			}
			return nearest;
		}

		// Vent, phase 0: walk to the nearest vent
		private static Vector2? VentWalkFrame(PlayerControl dummy, State state, float frameStep)
		{
			if(state.vent == null)
			{
				if(pathsThisFrame >= 1) return null;
				pathsThisFrame++;
				state.vent = NearestVent(state.position);
				if(state.vent == null) return null;
				state.route = DummyNav.FindPath(state.position, state.vent.transform.position, FeetOffset(dummy), 0.3f) ?? new List<Vector2>();
				state.routeIndex = 0;
				return null;
			}

			Vector2? next = RouteStep(state, frameStep);
			if(next.HasValue) return next;
			// The last little bit onto the vent itself
			return GoalFrame(state, state.vent.transform.position, frameStep);
		}

		// Vent: everyone in together, a moment hidden, across to one exit vent, then out one after another
		private static void VentSyncUpdate(List<PlayerControl> dummies)
		{
			float since = Time.fixedTime - ventPhaseSince;
			switch(ventPhase)
			{
				case 0:
				{
					bool allThere = true;
					foreach(PlayerControl dummy in dummies)
					{
						if(!states.TryGetValue(dummy, out State s)) continue;
						allThere &= s.vent != null && s.pending.Count == 0 && Vector2.Distance(s.position, s.vent.transform.position) < 0.3f;
					}
					if(!allThere && since < 15f) return;

					foreach(PlayerControl dummy in dummies)
					{
						if(!states.TryGetValue(dummy, out State s)) continue;
						if(s.vent == null) s.vent = NearestVent(s.position);
						if(s.vent == null) continue;
						s.route = null;
						s.dash.Clear();
						dummy.MyPhysics.RpcEnterVent(s.vent.Id);
						s.inVent = true;
					}
					ventPhase = 1;
					ventPhaseSince = Time.fixedTime;
					break;
				}

				case 1:
				{
					if(since < 1.2f) return;

					// Out of vents none of them went in by, if there are any, spread across as many as there are dummies
					List<Vent> choices = new List<Vent>();
					foreach(Vent vent in ShipStatus.Instance.AllVents)
					{
						if(vent == null) continue;
						bool used = false;
						foreach(State s in states.Values) used |= s.vent == vent;
						if(!used) choices.Add(vent);
					}
					if(choices.Count == 0) foreach(Vent vent in ShipStatus.Instance.AllVents) if(vent != null) choices.Add(vent);
					for(int k = choices.Count - 1; k > 0; k--)
					{
						int swap = Random.Range(0, k + 1);
						Vent held = choices[k];
						choices[k] = choices[swap];
						choices[swap] = held;
					}
					ventExit = choices[0];

					// Across the map while hidden, each to its own exit (sharing only once there are more dummies than vents)
					int pick = 0;
					foreach(PlayerControl dummy in dummies)
					{
						if(!states.TryGetValue(dummy, out State s) || !s.inVent) continue;
						s.exitVent = choices[pick++ % choices.Count];
						StartDash(s, s.exitVent.transform.position);
					}
					ventPhase = 2;
					ventPhaseSince = Time.fixedTime;
					break;
				}

				case 2:
				{
					bool moved = since > 0.5f;
					foreach(State s in states.Values) moved &= s.dash.Count == 0 && s.pending.Count == 0;
					if(!moved && since < 6f) return;

					// Out at about the same time across the vents; those sharing a vent come out one after another
					Dictionary<Vent, int> perVent = new Dictionary<Vent, int>();
					foreach(PlayerControl dummy in dummies)
					{
						if(!states.TryGetValue(dummy, out State s) || !s.inVent) continue;
						Vent exit = s.exitVent ?? ventExit;
						perVent.TryGetValue(exit, out int order);
						perVent[exit] = order + 1;
						s.exitAt = Time.fixedTime + 0.3f + order * 0.25f + Random.Range(0f, 0.15f);
					}
					ventPhase = 3;
					ventPhaseSince = Time.fixedTime;
					break;
				}

				case 3:
				{
					bool anyInside = false;
					foreach(PlayerControl dummy in dummies)
					{
						if(!states.TryGetValue(dummy, out State s) || !s.inVent) continue;
						if(Time.fixedTime < s.exitAt) { anyInside = true; continue; }
						dummy.MyPhysics.RpcExitVent((s.exitVent ?? ventExit).Id);
						s.inVent = false;
						s.exitVent = null;
					}
					if(!anyInside && since > 1f) mode = Mode.Off;
					break;
				}
			}
		}

		// Where the errand dummy is headed
		private static Vector2 ErrandGoal()
		{
			switch(errandKind)
			{
				case ErrandKind.Report: return errandBody != null ? errandBody.TruePosition : errandSpot;
				default: return errandSpot;
			}
		}

		// Errand: walk the route to the goal, or dash if there's no route
		private static Vector2? ErrandFrame(PlayerControl dummy, State state, float frameStep)
		{
			Vector2 goal = ErrandGoal();
			float reach = ErrandReach;
			if(Vector2.Distance(state.position, goal) <= reach) return null;

			bool replan = state.route == null;
			if(replan && pathsThisFrame < 1)
			{
				pathsThisFrame++;
				errandRepath = Time.fixedTime + 1f;
				state.route = DummyNav.FindPath(state.position, goal, FeetOffset(dummy), reach * 0.8f);
				state.routeIndex = 0;
				if(state.route == null || state.route.Count == 0)
				{
					// Nowhere to walk from here: dash straight over instead
					state.route = null;
					StartDash(state, goal);
					return state.dash.Count > 0 ? state.dash.Dequeue() : (Vector2?)null;
				}
			}

			Vector2? next = RouteStep(state, frameStep);
			if(next.HasValue) return next;
			// End of the route but not close enough yet: the last bit straight at it
			return GoalFrame(state, goal, frameStep);
		}

		// Errand: once the dummy is there and its last steps have gone out, do the thing
		private static void ErrandUpdate(List<PlayerControl> dummies)
		{
			if(errandDummy == null || !dummies.Contains(errandDummy)) { EndErrand("the dummy is gone."); return; }
			if(ShipStatus.Instance == null) { EndErrand("there's no game running."); return; }
			if(errandKind == ErrandKind.Report && errandBody == null) { EndErrand("the body is gone."); return; }

			if(!states.TryGetValue(errandDummy, out State s)) return;
			float reach = ErrandReach;
			bool there = Vector2.Distance(s.position, ErrandGoal()) <= reach + 0.05f && s.pending.Count == 0 && s.dash.Count == 0 && !s.bringSnap.HasValue && !s.needsSnap;
			if(!there)
			{
				errandSynced = false;
				if(Time.fixedTime - oneShotStarted > ErrandTimeout) EndErrand("the dummy couldn't get there in time.");
				return;
			}

			// Re-send the dummy's spot to everyone first: a lost movement message can leave it short of the spot on
			// someone's screen (one stood at a room's doorway on a phone while killing someone across the room)
			if(!errandSynced)
			{
				errandSynced = true;
				TeleportTo(errandDummy, s.position, TeleportKind.Move);
				return;
			}
			if(IsTeleporting(errandDummy)) return;

			PlayerControl dummy = errandDummy;
			switch(errandKind)
			{
				case ErrandKind.Report:
				{
					NetworkedPlayerInfo info = GameData.Instance != null ? GameData.Instance.GetPlayerById(errandBody.ParentId) : null;
					if(info == null) { EndErrand("couldn't tell whose body it is."); return; }
					Utilities.OpenMeeting(dummy, info);
					break;
				}

				default:
					Utilities.OpenMeeting(dummy, null);
					break;
			}

			EndErrand(null);
		}

		// Swarm: each dummy drifts around its own slowly wandering spot near the target, with a little buzz
		private static Vector2? SwarmFrame(State state, Vector2 center, int index, float frameStep)
		{
			float t = Time.fixedTime * 0.35f;
			Vector2 drift = new Vector2(Mathf.PerlinNoise(index * 12.7f + 3.1f, t) - 0.5f, Mathf.PerlinNoise(t, index * 9.3f + 7.7f) - 0.5f);
			Vector2 buzz = new Vector2(Mathf.Sin(Time.fixedTime * 9f + index), Mathf.Cos(Time.fixedTime * 7f + index * 1.7f)) * 0.08f;
			Vector2 spot = center + drift * 3.2f * Mathf.Max(0.3f, swarmSpread) + buzz;
			return GoalFrame(state, spot, frameStep * 1.3f);
		}

		// Chase: run straight at the target from wherever the dummy is, stopping a little short (staggered, so
		// they don't all pile onto one spot)
		private static Vector2? ChaseFrame(State state, Vector2 center, int index, float frameStep)
		{
			Vector2 away = state.position - center;
			if(away.sqrMagnitude < 0.0001f) away = Sunflower(index + 1);
			float stop = Mathf.Max(0.3f, chaseDistance) + (index % 4) * 0.3f;
			if(away.magnitude <= stop + 0.05f) return null;
			return GoalFrame(state, center + away.normalized * stop, frameStep);
		}

		// Delay Follow: how long the trail was (index + 1) delays ago, as a count of points in `trail` now
		private static int DelayedTrailEnd(int index)
		{
			if(trailEndHistory.Count == 0) return trail.Count;
			int delayFrames = Mathf.Max(1, Mathf.RoundToInt(leaderDelay / Time.fixedDeltaTime));
			int at = Mathf.Max(0, trailEndHistory.Count - 1 - (index + 1) * delayFrames);
			return Mathf.Clamp(trailEndHistory[at] - trailTrimmed, 1, trail.Count);
		}

		private static Vector2? FollowFrame(State state, float frameStep, float distanceBehind, int trailEnd)
		{
			if(trail.Count == 0) return null;

			Vector2 goal = TrailPointBehind(distanceBehind, trailEnd);
			Vector2 toGoal = goal - state.position;
			float distance = toGoal.magnitude;
			if(distance < 0.01f) return null;

			// Far behind (the target vented or teleported): snap back into the line
			if(distance > SnapDistance)
			{
				state.needsSnap = true;
				state.snapSpot = null;
				return null;
			}

			float maxStep = distance > CatchUpDistance ? frameStep * 1.6f : frameStep;
			return state.position + toGoal / distance * Mathf.Min(distance, maxStep);
		}

		private static Vector2? CopyFrame(PlayerControl dummy, State state, Vector2 targetDelta)
		{
			float length = targetDelta.magnitude;
			if(length < 0.0001f || length > CopyMaxFrameStep) return null;

			Vector2 next = state.position + targetDelta;
			return Blocked(dummy, state.position, next) ? null : next;
		}

		// Control: a normal walking step in the keys' direction, sliding along walls instead of stopping dead
		private static Vector2? ControlFrame(PlayerControl dummy, State state, int index, int count, float frameStep)
		{
			if(!controlAll && index != ((controlIndex % count) + count) % count) return null;

			Vector2 input = controlInput;
			if(input.sqrMagnitude < 0.01f) return null;
			Vector2 step = input.normalized * Mathf.Min(1f, input.magnitude) * frameStep;

			Vector2 next = state.position + step;
			if(!Blocked(dummy, state.position, next)) return next;
			Vector2 alongX = state.position + new Vector2(step.x, 0f);
			if(Mathf.Abs(step.x) > 0.0001f && !Blocked(dummy, state.position, alongX)) return alongX;
			Vector2 alongY = state.position + new Vector2(0f, step.y);
			if(Mathf.Abs(step.y) > 0.0001f && !Blocked(dummy, state.position, alongY)) return alongY;
			return null;
		}

		// Spin plus the fixed rotation (Grid and Line only)
		private static float FormationTurn()
		{
			float fixedTurn = shape == DummyShapes.Shape.Grid || shape == DummyShapes.Shape.Line ? formationRotation * Mathf.Deg2Rad : 0f;
			return formationAngle + fixedTurn;
		}

		// Lays out a dash from where the dummy is to `spot`, DashStep per frame
		private static void StartDash(State state, Vector2 spot)
		{
			state.dash.Clear();
			Vector2 from = state.position;
			float distance = Vector2.Distance(from, spot);
			int steps = Mathf.Max(1, Mathf.CeilToInt(distance / DashStep));
			for(int s = 1; s <= steps; s++) state.dash.Enqueue(Vector2.Lerp(from, spot, s / (float)steps));
		}

		// Formation spot `index` around `center`, turned by the spin and scaled by the pulse
		private static Vector2 FormationSpot(Vector2 center, int index)
		{
			Vector2 offset = formationSpots[index];
			float turn = FormationTurn();
			if(turn != 0f)
			{
				float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
				offset = new Vector2(offset.x * cos - offset.y * sin, offset.x * sin + offset.y * cos);
			}
			if(formationPulse) offset *= 1f + 0.3f * Mathf.Sin(Time.fixedTime * 2.5f);
			return center + offset;
		}

		// The players Surround Everyone circles: everyone alive in the lobby (ghosts can't be seen), us only if
		// asked or if we're alone
		public static List<PlayerControl> SurroundPlayers()
		{
			List<PlayerControl> players = new List<PlayerControl>();
			foreach(PlayerControl player in DummySpawner.RealPlayers())
			{
				if(player.Data.IsDead) continue;
				players.Add(player);
			}
			if(players.Count == 0 && PlayerControl.LocalPlayer != null) players.Add(PlayerControl.LocalPlayer);
			return players;
		}

		// Dummy `index` of `count` goes to player index % players, evenly around that player's ring
		// Each player gets a block of dummies in a row (not every Nth one): Copy of Everyone hands out copies
		// round-robin, so round-robin rings would put every copy of one person around the same player.
		private static Vector2 SurroundSpot(List<PlayerControl> players, int index, int count)
		{
			int perPlayer = Mathf.Max(1, (Mathf.Max(count, 1) + players.Count - 1) / players.Count);
			int playerIndex = Mathf.Min(index / perPlayer, players.Count - 1);
			int slot = index - playerIndex * perPlayer;
			int ringSize = Mathf.Max(1, Mathf.Min(perPlayer, count - playerIndex * perPlayer));
			float radius = 0.9f + 0.08f * ringSize;
			float angle = surroundAngle + slot * Mathf.PI * 2f / ringSize;
			return (Vector2)players[playerIndex].transform.position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
		}

		// Packs points into a disc (sunflower spiral), for Gather
		private static Vector2 Sunflower(int index)
		{
			if(index == 0) return Vector2.zero;
			float radius = Mathf.Sqrt(index);
			float angle = index * 2.39996323f;
			return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
		}

		// A line behind the target, in the opposite direction to where they face, cut short at the first wall
		private static void SeedTrailBehind(PlayerControl who, int dummyCount)
		{
			trail.Clear();
			trailTrimmed = 0;
			trailEndHistory.Clear();

			Vector2 origin = who.transform.position;
			// The player sprite faces right unless flipped
			Vector2 behind = who.MyPhysics != null && who.MyPhysics.FlipX ? Vector2.right : Vector2.left;
			float length = (dummyCount + 1) * FollowSpacing;

			// Oldest point first: walk out from the target until the length or a wall is reached
			List<Vector2> line = new List<Vector2> { origin };
			Vector2 offset = FeetOffset(who);
			for(float d = 0.25f; d <= length; d += 0.25f)
			{
				Vector2 point = origin + behind * d;
				// Walls still count here: this only lays out where the line starts
				if(PhysicsHelpers.AnythingBetween(origin + offset, point + offset + behind * 0.25f, global::Constants.ShipAndObjectsMask, false)) break;
				line.Add(point);
			}

			for(int i = line.Count - 1; i >= 0; i--) trail.Add(line[i]);
		}

		// The point on the target's path `distance` units behind them, or the oldest point we have
		private static Vector2 TrailPointBehind(float distance) => TrailPointBehind(distance, trail.Count);

		// Same, measured back from the point before `end` instead of the newest one
		private static Vector2 TrailPointBehind(float distance, int end)
		{
			float walked = 0f;
			for(int i = Mathf.Min(end, trail.Count) - 1; i > 0; i--)
			{
				float segment = Vector2.Distance(trail[i], trail[i - 1]);
				if(segment > 0f && walked + segment >= distance)
				{
					return Vector2.Lerp(trail[i], trail[i - 1], (distance - walked) / segment);
				}
				walked += segment;
			}

			return trail[0];
		}

		// Whether a wall is in the way, checked from the dummy's feet (where its collider sits) with a little margin
		private static bool Blocked(PlayerControl dummy, Vector2 from, Vector2 to)
		{
			return Walls(dummy, from, to, true);
		}

		// `lookAhead` also checks a little past `to`, to turn before touching a wall
		private static bool Walls(PlayerControl dummy, Vector2 from, Vector2 to, bool lookAhead)
		{
			Vector2 offset = FeetOffset(dummy);
			Vector2 direction = to - from;
			if(direction.sqrMagnitude < 0.00000001f) return false;

			// Checked along the middle and both edges of the body: a single line from the feet let the body's edge
			// clip a table, and the game then shoved the dummy back out (the glitchy sliding round the edge)
			Vector2 end = lookAhead ? to + direction.normalized * 0.25f : to;
			return !DummyNav.Clear(from, end, offset, DummyNav.BodyHalfWidth(dummy));
		}

		// Where a player's collider (their feet) sits relative to their position
		private static Vector2 FeetOffset(PlayerControl player)
		{
			if(player == null || player.Collider == null) return Vector2.zero;
			return (Vector2)player.transform.TransformPoint(player.Collider.offset) - (Vector2)player.transform.position;
		}

		// Angles (degrees) a wandering dummy tries, in order, to get around something in its way
		private static readonly float[] WanderBends = { 20f, 40f, 60f, 80f, 100f, 130f, 160f };

		private static Vector2 Rotate(Vector2 v, float degrees)
		{
			float r = degrees * Mathf.Deg2Rad;
			float c = Mathf.Cos(r), s = Mathf.Sin(r);
			return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
		}

		private static Vector2 RandomDirection()
		{
			float angle = Random.Range(0f, Mathf.PI * 2f);
			return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
		}
	}
}
