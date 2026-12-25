using HarmonyLib;
using Hazel;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using InnerNet;

namespace HydraMenu.modules.protections
{
	internal class AntiKick : Module
	{
		public AntiKick() : base("AntiKick")
		{
			base.Enabled = true;
		}

		private static AntiKick Instance
		{
			get { return ModuleManager.antiKick; }
		}

		public bool BlockVotekicks { get; set; } = true;
		public bool BlockHostOnlyRpcExploit { get; set; } = true;

		[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.HandleRpc))]
		class OnShipStatusRPC
		{
			static bool Prefix(byte callId, MessageReader reader)
			{
				if(!Instance.Enabled || !Instance.BlockHostOnlyRpcExploit || callId != (byte)RpcCalls.UpdateSystem) return true;
				int oldReadPosition = reader.Position;

				SystemTypes system = (SystemTypes)reader.ReadByte();
				PlayerControl player = reader.ReadNetObject<PlayerControl>();

				bool shouldBlock = false;
				if(system == SystemTypes.Ventilation && !AmongUsClient.Instance.AmHost)
				{
					// Only these two make our client boot players from a vent, which is what gets us kicked. The others
					// (like the Enter that Immortality sends for other players) are harmless, so they're blocked quietly.
					bool isKick = false;
					if(reader.BytesRemaining >= 3)
					{
						reader.ReadUInt16(); // Sequence ID
						VentilationSystem.Operation operation = (VentilationSystem.Operation)reader.ReadByte();
						isKick = operation == VentilationSystem.Operation.StartCleaning || operation == VentilationSystem.Operation.BootImpostors;
					}

					// Only a popup: the sender can put anyone's name on this, so the player it names may be innocent
					if(isKick)
					{
						Hydra.notifications.Send("Protections Alert", $"{(player != null && player.Data != null ? player.Data.PlayerName : "Unknown Player")} attempted to use the VentilationSystem kick exploit on you!");
					}

					shouldBlock = true;
				}

				reader.Position = oldReadPosition;

				return !shouldBlock;
			}
		}

		private void OnPlayerVotekick(ClientData source, ClientData target)
		{
			if(!BlockVotekicks || !AmongUsClient.Instance.AmHost || target.Id != AmongUsClient.Instance.ClientId) return;

			// Remove our votes, as if nothing ever happened
			VoteBanSystem.Instance.Votes[AmongUsClient.Instance.ClientId] = new Il2CppStructArray<int>(0);
		}

		protected override void OnEnable()
		{
			EventCoordinator.OnPlayerVotekick += OnPlayerVotekick;
		}

		protected override void OnDisable()
		{
			EventCoordinator.OnPlayerVotekick -= OnPlayerVotekick;
		}
	}
}