using Hazel;

namespace HydraMenu.anticheat.rpc
{
	// RPCs that only the host ever broadcasts. Clients ask the host first (CheckMurder, CheckProtect,
	// CheckShapeshift, CheckVanish/CheckAppear, CheckZipline, ...) and the host answers with one of these,
	// or assigns roles. The host never receives its own broadcasts, so when WE are host, receiving one of
	// these at all means a client sent it directly and skipped the host's check. The shared IsHostOnly
	// handling in Anticheat.HandleRpc flags + blocks it.
	//
	// When we are NOT host these arrive from the host on the affected player's object, so the object owner
	// isn't the sender - nothing is validated then (it would blame the wrong player).
	internal sealed class HostBroadcastRpc : RpcCheck
	{
		private readonly RpcCalls id;
		// On Innersloth's servers the server, not the host, answers kill and zipline requests, so the host
		// receives these as normal broadcasts. They're only host-only when the host answers them itself
		// (local games and modded hosts).
		private readonly bool serverAnswers;

		public HostBroadcastRpc(RpcCalls id, bool serverAnswers = false)
		{
			this.id = id;
			this.serverAnswers = serverAnswers;
		}

		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			return true;
		}

		public override bool IsHostOnly()
		{
			if(!serverAnswers) return true;

			AmongUsClient client = AmongUsClient.Instance;
			return client != null && (client.AmLocalHost || client.AmModdedHost);
		}

		public override RpcCalls GetId()
		{
			return id;
		}
	}
}
