using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Steamworks;
using Steamworks.Data;

namespace BoplExtraAbilities
{
    /// <summary>
    /// Lets friends in your online lobby hear your soundboard.
    ///
    /// It uses Steam's peer-to-peer messages (a separate channel from the game's own match data,
    /// which uses Steam's newer networking), so it can't disturb the match:
    /// - Every few seconds you tell the other players in the lobby which sounds you have ("offer").
    /// - Anyone who doesn't have one yet asks you for it, and you send them the MP3. They check it
    ///   (it must be a real MP3, not too big, and exactly the file you offered) and keep a copy in
    ///   BepInEx\config\BoplExtraAbilities_Sounds\received.
    /// - When you play a sound, a tiny "play" message goes to everyone, and they play their copy.
    ///   (If someone doesn't have it yet, they ask for it and play it once it arrives.)
    /// Each player's own soundboard volume applies, and anyone can turn friends' sounds off.
    /// </summary>
    internal static class SoundboardNet
    {
        /// <summary>The Steam peer-to-peer channel we use (the game doesn't use this kind of message).</summary>
        private const int Channel = 74;

        /// <summary>Biggest MP3 that's shared online.</summary>
        internal const int MaxShareBytes = 2 * 1024 * 1024;

        private const int ChunkBytes = 256 * 1024;
        private const byte Version = 1;
        private const byte TypePlay = 1, TypeOffer = 2, TypeRequest = 3, TypeData = 4;

        private static bool hooked;
        private static float nextOffer;
        private static string lastOfferKey = "";

        /// <summary>Sounds received from friends, by their fingerprint.</summary>
        private static readonly Dictionary<string, UnityEngine.AudioClip> received = new Dictionary<string, UnityEngine.AudioClip>();
        /// <summary>Sounds being loaded right now (so we don't load or ask twice).</summary>
        private static readonly HashSet<string> loading = new HashSet<string>();
        /// <summary>When we last asked someone for a sound.</summary>
        private static readonly Dictionary<string, float> askedAt = new Dictionary<string, float>();
        /// <summary>Sounds someone played that we're still downloading: play them when they arrive (if it's soon).</summary>
        private static readonly Dictionary<string, float> playWhenReady = new Dictionary<string, float>();
        /// <summary>Downloads in progress.</summary>
        private static readonly Dictionary<string, Download> downloads = new Dictionary<string, Download>();
        /// <summary>When each friend last played a sound (to stop spamming).</summary>
        private static readonly Dictionary<ulong, float> lastPlayFrom = new Dictionary<ulong, float>();

        private class Download
        {
            public ulong from;
            public byte[] data;
            public int got;
            public float started;
        }

        internal static string ReceivedFolder => Path.Combine(Soundboard.SoundFolder, "received");

        // ------------------------------------------------------------ helpers

        internal static string Fingerprint(byte[] data)
        {
            using (MD5 md5 = MD5.Create()) return BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static byte[] HashBytes(string hex)
        {
            var b = new byte[16];
            for (int i = 0; i < 16; i++) b[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return b;
        }

        private static string HashHex(byte[] data, int at) => BitConverter.ToString(data, at, 16).Replace("-", "").ToLowerInvariant();

        private static bool InLobby(out Lobby lobby)
        {
            lobby = default;
            try
            {
                if (!SteamClient.IsValid || SteamManager.instance == null) return false;
                lobby = SteamManager.instance.currentLobby;
                return lobby.Id.Value != 0;
            }
            catch { return false; }
        }

        private static bool IsMember(Lobby lobby, SteamId id)
        {
            foreach (Friend f in lobby.Members) if (f.Id == id) return true;
            return false;
        }

        private static byte[] Packet(byte type, int extra)
        {
            var p = new byte[4 + extra];
            p[0] = (byte)'B'; p[1] = (byte)'S'; p[2] = Version; p[3] = type;
            return p;
        }

        private static void Send(SteamId to, byte[] packet)
        {
            try { SteamNetworking.SendP2PPacket(to, packet, packet.Length, Channel, P2PSend.Reliable); }
            catch (Exception e) { AbilityRegistry.LogOnce("sbSend", "Soundboard: couldn't send to a friend: " + e.Message); }
        }

        private static void SendToAll(byte[] packet)
        {
            if (!InLobby(out Lobby lobby)) return;
            foreach (Friend f in lobby.Members)
                if (f.Id != SteamClient.SteamId) Send(f.Id, packet);
        }

        // ------------------------------------------------------------ every frame

        internal static void Tick(Soundboard board)
        {
            try
            {
                if (!SteamClient.IsValid) return;
                if (!hooked)
                {
                    hooked = true;
                    SteamNetworking.OnP2PSessionRequest += OnSessionRequest;
                }

                // Messages from friends.
                int guard = 0;
                while (guard++ < 64 && SteamNetworking.IsP2PPacketAvailable(Channel))
                {
                    P2Packet? p = SteamNetworking.ReadP2PPacket(Channel);
                    if (p.HasValue) Handle(board, p.Value.SteamId, p.Value.Data);
                }

                // Tell the lobby which sounds we have (often at first, and when anything changes).
                if (InLobby(out Lobby lobby) && UnityEngine.Time.unscaledTime >= nextOffer)
                {
                    List<string> mine = board.SharedFingerprints();
                    string key = lobby.Id.Value + "|" + lobby.MemberCount + "|" + string.Join(",", mine);
                    bool changed = key != lastOfferKey;
                    nextOffer = UnityEngine.Time.unscaledTime + (changed ? 2f : 15f);
                    lastOfferKey = key;
                    if (mine.Count > 0)
                    {
                        byte[] offer = Packet(TypeOffer, 1 + 16 * mine.Count);
                        offer[4] = (byte)mine.Count;
                        for (int i = 0; i < mine.Count; i++) Buffer.BlockCopy(HashBytes(mine[i]), 0, offer, 5 + 16 * i, 16);
                        SendToAll(offer);
                    }
                }

                // Give up on downloads that stalled.
                if (downloads.Count > 0)
                {
                    var stale = new List<string>();
                    foreach (var kv in downloads) if (UnityEngine.Time.unscaledTime - kv.Value.started > 60f) stale.Add(kv.Key);
                    foreach (string h in stale) downloads.Remove(h);
                }
            }
            catch (Exception e)
            {
                AbilityRegistry.LogOnce("sbTick", "Soundboard online sharing hit a problem: " + e);
            }
        }

        private static void OnSessionRequest(SteamId id)
        {
            // Only accept messages from people in our lobby.
            if (InLobby(out Lobby lobby) && IsMember(lobby, id)) SteamNetworking.AcceptP2PSessionWithUser(id);
        }

        // ------------------------------------------------------------ sending

        /// <summary>We played one of our sounds: everyone in the lobby plays it too.</summary>
        internal static void BroadcastPlay(string fingerprint)
        {
            if (string.IsNullOrEmpty(fingerprint) || !SteamClient.IsValid) return;
            byte[] p = Packet(TypePlay, 16);
            Buffer.BlockCopy(HashBytes(fingerprint), 0, p, 4, 16);
            SendToAll(p);
        }

        private static void SendSound(SteamId to, string fingerprint, byte[] data)
        {
            for (int offset = 0; offset < data.Length; offset += ChunkBytes)
            {
                int n = Math.Min(ChunkBytes, data.Length - offset);
                byte[] p = Packet(TypeData, 16 + 8 + n);
                Buffer.BlockCopy(HashBytes(fingerprint), 0, p, 4, 16);
                BitConverter.GetBytes(data.Length).CopyTo(p, 20);
                BitConverter.GetBytes(offset).CopyTo(p, 24);
                Buffer.BlockCopy(data, offset, p, 28, n);
                Send(to, p);
            }
        }

        private static void Ask(SteamId from, string fingerprint)
        {
            if (askedAt.TryGetValue(fingerprint, out float t) && UnityEngine.Time.unscaledTime - t < 20f) return;
            askedAt[fingerprint] = UnityEngine.Time.unscaledTime;
            byte[] p = Packet(TypeRequest, 16);
            Buffer.BlockCopy(HashBytes(fingerprint), 0, p, 4, 16);
            Send(from, p);
        }

        // ------------------------------------------------------------ receiving

        private static void Handle(Soundboard board, SteamId from, byte[] data)
        {
            if (data == null || data.Length < 4 || data[0] != 'B' || data[1] != 'S' || data[2] != Version) return;
            if (from == SteamClient.SteamId) return;
            if (!InLobby(out Lobby lobby) || !IsMember(lobby, from)) return;

            switch (data[3])
            {
                case TypePlay:
                    if (data.Length < 20) return;
                    OnPlay(board, from, HashHex(data, 4));
                    break;

                case TypeOffer:
                    if (data.Length < 5) return;
                    int count = Math.Min((int)data[4], Soundboard.Slots);
                    for (int i = 0; i < count && 5 + 16 * (i + 1) <= data.Length; i++)
                    {
                        string h = HashHex(data, 5 + 16 * i);
                        if (!Have(board, h)) Ask(from, h);
                    }
                    break;

                case TypeRequest:
                    if (data.Length < 20) return;
                    byte[] sound = board.SharedBytes(HashHex(data, 4));
                    if (sound != null) SendSound(from, HashHex(data, 4), sound);
                    break;

                case TypeData:
                    if (data.Length < 28) return;
                    OnData(board, from, HashHex(data, 4), BitConverter.ToInt32(data, 20), BitConverter.ToInt32(data, 24), data, 28);
                    break;
            }
        }

        /// <summary>Do we have this sound (ours, already received, or saved from before)?</summary>
        private static bool Have(Soundboard board, string h)
        {
            if (received.ContainsKey(h) || loading.Contains(h) || downloads.ContainsKey(h) || board.SharedBytes(h) != null) return true;
            string file = Path.Combine(ReceivedFolder, h + ".mp3");
            if (File.Exists(file))
            {
                loading.Add(h);
                board.LoadReceived(h, file);
                return true;
            }
            return false;
        }

        private static void OnPlay(Soundboard board, SteamId from, string h)
        {
            if (!board.HearFriends) return;
            float now = UnityEngine.Time.unscaledTime;
            if (lastPlayFrom.TryGetValue(from.Value, out float last) && now - last < 0.25f) return; // no spamming
            lastPlayFrom[from.Value] = now;

            if (received.TryGetValue(h, out UnityEngine.AudioClip clip) && clip != null) { board.PlayClip(clip); return; }
            byte[] own = board.SharedBytes(h);
            if (own != null) { board.PlayOwn(h); return; }
            playWhenReady[h] = now;
            if (!Have(board, h)) Ask(from, h);
        }

        private static void OnData(Soundboard board, SteamId from, string h, int total, int offset, byte[] packet, int at)
        {
            int n = packet.Length - at;
            if (total <= 0 || total > MaxShareBytes || offset < 0 || n <= 0 || offset + n > total) return;
            if (received.ContainsKey(h) || loading.Contains(h)) return;

            if (!downloads.TryGetValue(h, out Download d) || d.from != from.Value || d.data.Length != total)
            {
                d = new Download { from = from.Value, data = new byte[total], started = UnityEngine.Time.unscaledTime };
                downloads[h] = d;
            }
            Buffer.BlockCopy(packet, at, d.data, offset, n);
            d.got += n;
            if (d.got < total) return;
            downloads.Remove(h);

            // Check it: exactly the sound that was offered, and really an MP3.
            if (Fingerprint(d.data) != h || !Soundboard.LooksLikeMp3(d.data)) return;
            try
            {
                Directory.CreateDirectory(ReceivedFolder);
                string file = Path.Combine(ReceivedFolder, h + ".mp3");
                File.WriteAllBytes(file, d.data);
                loading.Add(h);
                board.LoadReceived(h, file);
            }
            catch (Exception e)
            {
                AbilityRegistry.LogOnce("sbSave", "Soundboard: couldn't save a friend's sound: " + e.Message);
            }
        }

        /// <summary>A received sound finished loading.</summary>
        internal static void Loaded(Soundboard board, string h, UnityEngine.AudioClip clip)
        {
            loading.Remove(h);
            if (clip == null)
            {
                // Couldn't be played: throw the copy away (we'll ask again if it's offered).
                try { File.Delete(Path.Combine(ReceivedFolder, h + ".mp3")); } catch { }
                return;
            }
            received[h] = clip;
            if (playWhenReady.TryGetValue(h, out float when))
            {
                playWhenReady.Remove(h);
                if (UnityEngine.Time.unscaledTime - when < 6f && board.HearFriends) board.PlayClip(clip);
            }
        }
    }
}
