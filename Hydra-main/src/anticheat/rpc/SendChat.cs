using Hazel;
using System;

namespace HydraMenu.anticheat.rpc
{
	// Vanilla clients can only open the chat box in the lobby or during a meeting. A SendChat RPC that
	// arrives while a round is actually in progress (ship loaded, no meeting on screen) can only come from a
	// modified client chatting mid-game, so we flag the sender.
	internal class SendChat : RpcCheck
	{
		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			if(player == null || player.Data == null)
			{
				return true;
			}

			// Dead players (ghosts) can legitimately use chat during the round to talk to other ghosts, so a
			// chat from a ghost mid-game is normal - only LIVING players chatting outside a meeting is the
			// modified-client signal. (Skipping this check for ghosts avoids flagging them.)
			if(player.Data.IsDead)
			{
				return true;
			}

			// In the lobby ShipStatus is null, so lobby chat passes. During a meeting MeetingHud is present,
			// so meeting chat passes. Everything else is active gameplay, where a living player cannot chat.
			// Exception: the Malum menu's "Close Meeting" can HIDE a live meeting locally (MeetingHud.Instance
			// is nulled while the netobject stays alive), which would make legit meeting chat look like it
			// arrived outside a meeting. It publishes HydralumMeetingHidden while that's the case, so honour it
			// here and don't flag - otherwise using Close Meeting would false-flag everyone who chats.
			if(ShipStatus.Instance != null && MeetingHud.Instance == null && !MeetingHiddenByMenu())
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} sent a chat message outside of a meeting.");
				return false;
			}

			return true;
		}

		// True when the Malum menu has a live meeting hidden via Close Meeting (shared cross-plugin flag).
		private static bool MeetingHiddenByMenu()
		{
			try { return AppDomain.CurrentDomain.GetData("HydralumMeetingHidden") is bool b && b; }
			catch { return false; }
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.SendChat;
		}
	}
}
