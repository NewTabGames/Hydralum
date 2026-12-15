using Hazel;
using System.Collections.Generic;
using UnityEngine;

namespace HydraMenu.anticheat.rpc
{
	// Quick chat has the same few-second cooldown as normal chat, so more than 5 quick chats from one player
	// within 2 seconds is a flood. An empty quick chat can't be sent by the game at all.
	internal class SendQuickChat : RpcCheck
	{
		private const int MessageLimit = 5;
		private const float WindowSeconds = 2f;
		private const float AlertCooldown = 8f;

		private static readonly Dictionary<int, Queue<float>> timesByOwner = new Dictionary<int, Queue<float>>();
		private static readonly Dictionary<int, float> lastAlertByOwner = new Dictionary<int, float>();

		public override bool Validate(PlayerControl player, MessageReader reader)
		{
			if(player == null || player.Data == null || player.AmOwner) return true;

			// The host's dummies have no client of their own (see EnterVent).
			if(!AmongUsClient.Instance.AmHost && player.OwnerId == (int)network.Constants.OwnerIds.Host && AmongUsClient.Instance.GetClientFromCharacter(player) == null)
			{
				return true;
			}

			if(reader.BytesRemaining == 0)
			{
				Anticheat.Flag(player, $"{player.Data.PlayerName} sent an empty quick chat.");
				return false;
			}

			float now = Time.unscaledTime;
			int owner = player.OwnerId;

			if(!timesByOwner.TryGetValue(owner, out Queue<float> times))
			{
				times = new Queue<float>();
				timesByOwner[owner] = times;
			}

			while(times.Count > 0 && now - times.Peek() > WindowSeconds) times.Dequeue();
			times.Enqueue(now);

			if(times.Count <= MessageLimit) return true;

			// Over the limit: block every extra message, but only notify once per cooldown. Not punished.
			if(!lastAlertByOwner.TryGetValue(owner, out float lastAlert) || now - lastAlert >= AlertCooldown)
			{
				lastAlertByOwner[owner] = now;
				Anticheat.Flag(player, $"{player.Data.PlayerName} is flooding quick chat ({times.Count} messages in {WindowSeconds:0}s).", false);
			}

			return false;
		}

		public override RpcCalls GetId()
		{
			return RpcCalls.SendQuickChat;
		}
	}
}
