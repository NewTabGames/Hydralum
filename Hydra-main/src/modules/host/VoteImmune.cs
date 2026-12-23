using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using System.Linq;

namespace HydraMenu.modules.host
{
	internal class VoteImmune : Module
	{
		public VoteImmune() : base("VoteImmune") { }

		private static VoteImmune Instance
		{
			get { return ModuleManager.voteImmune; }
		}

		private static bool IsUs(NetworkedPlayerInfo player)
		{
			return player != null && PlayerControl.LocalPlayer != null && player == PlayerControl.LocalPlayer.Data;
		}

		// Only the host runs this, and everyone is told the result decided here, so nobody's screen disagrees.
		// Runs last so MalumMenu's Judge Immune, which replaces the same method, gets to pick the result first.
		[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.CheckForEndVoting))]
		class OnCheckForEndVoting
		{
			[HarmonyPriority(Priority.Last)]
			static bool Prefix(MeetingHud __instance, bool __runOriginal)
			{
				// Someone else already sent the result: sending another would end the vote twice
				if(!__runOriginal) return false;
				if(!Instance.Enabled || !AmongUsClient.Instance.AmHost) return true;

				try
				{
					if(__instance.playerStates == null || !__instance.playerStates.All(ps => ps != null && (ps.AmDead || ps.DidVote))) return true;

					var max = __instance.CalculateVotes().MaxPair(out bool tie);
					NetworkedPlayerInfo exiled = tie ? null : GameData.Instance.AllPlayers.ToArray().FirstOrDefault(p => p != null && p.PlayerId == max.Key);

					bool wasOverruled = false;
					ushort overruleNonce = 0;

					// Same rule as the game: an overruled Impostor is ejected, otherwise the Judge who overruled is
					if(__instance.TryGetWinningOverrule(out var overrule, out var judge, out var overruled) && overrule != null)
					{
						bool hitImpostor = overruled != null && overruled.Role != null && overruled.Role.TeamType == RoleTeamTypes.Impostor;
						exiled = hitImpostor ? overruled : judge;
						overruleNonce = overrule.OverruleNonce;
						wasOverruled = true;
					}

					// Not us: let the game handle it
					if(!IsUs(exiled)) return true;

					var states = new Il2CppStructArray<MeetingHud.VoterState>(__instance.playerStates.Length);
					for(int i = 0; i < __instance.playerStates.Length; i++)
					{
						states[i] = new MeetingHud.VoterState
						{
							VoterId = __instance.playerStates[i].PlayerId,
							VotedForId = __instance.playerStates[i].VotedForId
						};
					}

					__instance.RpcVotingComplete(states, null, tie, wasOverruled, overruleNonce);
					return false;
				}
				catch(Exception ex)
				{
					Hydra.Log.LogError($"Vote Immune failed, using the normal vote result: {ex}");
					return true;
				}
			}
		}

		// The game's own vote check doesn't go through here, but Judge Immune does when it sends the result
		[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.RpcVotingComplete))]
		class OnRpcVotingComplete
		{
			static void Prefix(ref NetworkedPlayerInfo exiled)
			{
				if(Instance.Enabled && AmongUsClient.Instance.AmHost && IsUs(exiled)) exiled = null;
			}
		}
	}
}
