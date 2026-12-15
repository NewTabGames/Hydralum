using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using HarmonyLib;
using Hazel;
using InnerNet;

namespace HydraMenu.modules.spoofer
{
	// Spoof BetterAmongUs: answers BetterAmongUs' (BAU) "are you a BAU user?" handshake the way a real BAU client
	// does, so BAU players see you as a verified BAU user (the green "✓ BetterAmongUs User" tag by your name and
	// in chat). That tag is all it gives: verified BAU users are NOT exempt from any of BAU's anticheat checks.
	//
	// BAU's protocol (BetterAmongUs src: Network/RPC.cs, Modules/HandshakeHandler.cs, Data/SharedSecretExchange.cs):
	//   - Messages ride on a vanilla CancelPet RPC (PlayerPhysics), sent to one client at a time. A real CancelPet
	//     is empty; BAU's payload starts with the string "bau:rpc" and a message number.
	//   - 151 SendSecret: bool cryptoAvailable, int32 length + bytes (ECDH P-256 public key, SubjectPublicKeyInfo),
	//     int32 tempKey.
	//   - 152 SecretHash: int32 tempKey (the receiver's own), int32 hash (first 4 bytes of SHA-256 of the shared
	//     secret, big-endian, absolute value).
	//   - Each side sends 151 to the other; each answers the other's 151 with 152. A side is verified once the
	//     152 it receives carries its own tempKey and the same hash.
	//   - Shared secret: ECDiffieHellman.DeriveKeyMaterial (SHA-256 of the raw ECDH secret) - or, when either
	//     side has no crypto, SHA-256 of the two tempKeys (smaller first, little-endian int32s).
	internal class SpoofBetterAmongUs : Module
	{
		public SpoofBetterAmongUs() : base("SpoofBetterAmongUs") { }

		public const string RpcFlag = "bau:rpc";
		public const byte MsgSendSecret = 151;
		public const byte MsgSecretHash = 152;

		private static SpoofBetterAmongUs Instance => ModuleManager.spoofBetterAmongUs;

		// One key pair per remote client, like BAU (it keeps a separate exchange per player)
		private sealed class Exchange
		{
			public ECDiffieHellman Dh;
			public byte[] PublicKey = Array.Empty<byte>();
			public int TempKey;
			public bool SentSecret;
			public int RepliesSent;
		}

		private static readonly Dictionary<int, Exchange> _exchanges = new Dictionary<int, Exchange>();

		// Turning it on mid-lobby: start the handshake with everyone already here (non-BAU clients ignore it)
		protected override void OnEnable()
		{
			try
			{
				if(AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) return;
				foreach(var client in AmongUsClient.Instance.allClients)
				{
					if(client == null || client.Id == AmongUsClient.Instance.ClientId) continue;
					SendSecret(client.Id);
				}
			}
			catch(Exception ex) { Hydra.Log.LogWarning($"[SpoofBetterAmongUs] Couldn't start the handshake: {ex.Message}"); }
		}

		protected override void OnDisable() => Reset();

		public static void Reset()
		{
			foreach(var ex in _exchanges.Values)
			{
				try { ex.Dh?.Dispose(); } catch { }
			}
			_exchanges.Clear();
		}

		private static Exchange For(int clientId)
		{
			if(_exchanges.TryGetValue(clientId, out var ex)) return ex;
			ex = new Exchange { TempKey = RandomTempKey() };
			try
			{
				ex.Dh = ECDiffieHellman.Create();
				ex.Dh.GenerateKey(ECCurve.NamedCurves.nistP256);
				ex.PublicKey = ex.Dh.ExportSubjectPublicKeyInfo();
			}
			catch
			{
				// No ECDH on this runtime: BAU then uses its tempKey fallback, which we support too
				ex.Dh = null;
				ex.PublicKey = Array.Empty<byte>();
			}
			_exchanges[clientId] = ex;
			return ex;
		}

		private static int RandomTempKey()
		{
			byte[] buffer = new byte[4];
			RandomNumberGenerator.Fill(buffer);
			int v = BitConverter.ToInt32(buffer, 0);
			return v == int.MinValue ? int.MaxValue : Math.Abs(v);
		}

		// Called by ModDetection for every BAU message (reader positioned right after the message number).
		// Only answers while the spoof is on.
		public static void OnBauMessage(PlayerControl sender, byte msg, MessageReader reader)
		{
			if(!Instance.Enabled || sender == null || sender.AmOwner || PlayerControl.LocalPlayer == null) return;
			var client = AmongUsClient.Instance?.GetClientFromCharacter(sender);
			if(client == null) return;
			int clientId = client.Id;

			if(msg != MsgSendSecret) return; // a 152 is them verifying us; BAU does that on their side

			bool theyHaveCrypto = reader.ReadBoolean();
			int keyLength = reader.ReadInt32();
			if(keyLength < 0 || keyLength > 1024 || keyLength > reader.BytesRemaining) return;
			byte[] theirKey = keyLength == 0 ? Array.Empty<byte>() : (byte[])reader.ReadBytes(keyLength);
			int theirTempKey = reader.ReadInt32();

			var ex = For(clientId);
			// BAU re-sends its 151 until verified: answer a few times at most, never in a loop
			if(ex.RepliesSent >= 4) return;

			byte[] secret = Array.Empty<byte>();
			bool fallback = !theyHaveCrypto || ex.Dh == null;
			if(!fallback)
			{
				try
				{
					using var other = ECDiffieHellman.Create();
					other.ImportSubjectPublicKeyInfo(theirKey, out _);
					secret = ex.Dh.DeriveKeyMaterial(other.PublicKey);
				}
				catch { fallback = true; }
			}
			if(fallback) secret = FallbackSecret(ex.TempKey, theirTempKey);
			if(secret.Length == 0) return;

			// Answer their 151 with the hash, then send our own 151 so they can derive the same secret and check it
			SendHash(clientId, theirTempKey, SecretHash(secret));
			ex.RepliesSent++;
			// In fallback mode they need our tempKey and must also fall back, so tell them we have no crypto
			SendSecret(clientId, fallback);
		}

		private static byte[] FallbackSecret(int local, int remote)
		{
			int a = local < remote ? local : remote;
			int b = local < remote ? remote : local;
			byte[] buffer = new byte[8];
			Buffer.BlockCopy(BitConverter.GetBytes(a), 0, buffer, 0, 4);
			Buffer.BlockCopy(BitConverter.GetBytes(b), 0, buffer, 4, 4);
			using var sha = SHA256.Create();
			return sha.ComputeHash(buffer);
		}

		private static int SecretHash(byte[] secret)
		{
			using var sha = SHA256.Create();
			byte[] h = sha.ComputeHash(secret);
			int n = (h[0] << 24) | (h[1] << 16) | (h[2] << 8) | h[3];
			return n == int.MinValue ? int.MaxValue : Math.Abs(n);
		}

		private static void SendSecret(int clientId, bool forceFallback = false)
		{
			var ex = For(clientId);
			if(ex.SentSecret) return;
			ex.SentSecret = true;

			bool crypto = ex.Dh != null && !forceFallback;
			byte[] key = crypto ? ex.PublicKey : Array.Empty<byte>();
			Send(clientId, MsgSendSecret, writer =>
			{
				writer.Write(crypto);
				writer.Write(key.Length);
				if(key.Length > 0) writer.Write(key);
				writer.Write(ex.TempKey);
			});
		}

		private static void SendHash(int clientId, int theirTempKey, int hash)
		{
			Send(clientId, MsgSecretHash, writer =>
			{
				writer.Write(theirTempKey);
				writer.Write(hash);
			});
		}

		private static void Send(int clientId, byte msg, Action<MessageWriter> body)
		{
			var physics = PlayerControl.LocalPlayer?.MyPhysics;
			if(physics == null || AmongUsClient.Instance == null) return;
			MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(physics.NetId, (byte)RpcCalls.CancelPet, SendOption.Reliable, clientId);
			writer.Write(RpcFlag);
			writer.Write(msg);
			body(writer);
			AmongUsClient.Instance.FinishRpcImmediately(writer);
		}

		// A new lobby: fresh keys for everyone
		[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameJoined))]
		private static class ResetOnJoin
		{
			private static void Postfix() => Reset();
		}

		[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
		private static class ForgetOnLeave
		{
			private static void Postfix(ClientData data, DisconnectReasons reason)
			{
				if(data == null || !_exchanges.TryGetValue(data.Id, out var ex)) return;
				try { ex.Dh?.Dispose(); } catch { }
				_exchanges.Remove(data.Id);
			}
		}
	}
}
