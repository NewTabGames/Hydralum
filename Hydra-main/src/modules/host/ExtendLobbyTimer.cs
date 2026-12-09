using HarmonyLib;
using Hazel;
using HydraMenu.network;

namespace HydraMenu.modules.host
{
	internal class ExtendLobbyTimer : Module
	{
		// Changes the expiration timer of lobbies from ten minutes to thirteen minutes
		public ExtendLobbyTimer() : base("ExtendLobbyTimer")
		{
			base.Enabled = true;
		}

		private static ExtendLobbyTimer Instance
		{
			get { return ModuleManager.extendLobbyTimer; }
		}

		[HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.HandleRpc))]
		class HandleRpc
		{
			static bool Prefix(byte callId, MessageReader reader)
			{
				if(!Instance.Enabled || !AmongUsClient.Instance.AmHost || callId != (byte)RpcCalls.LobbyTimeExpiring) return true;

				// The server offers each lobby one three-minute extension. The PC client never accepts it on its own,
				// so as host we accept it ourselves when the server says one is available.
				int timeRemaining = reader.ReadPackedInt32();
				bool extensionAvailable = reader.ReadBoolean();
				int extensionId = 0;

				if(extensionAvailable)
				{
					reader.ReadPackedInt32(); // host id
					extensionId = reader.ReadPackedInt32();
					reader.ReadPackedInt32(); // extension time
				}

				if(!extensionAvailable) return true;

				BatchedMessage batch = new BatchedMessage();
				batch.QueueExtendLobbyTimer(extensionId);
				batch.FinishBatch();

				return false;
			}
		}
	}
}
