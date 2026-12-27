using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AvatarSkins
{
    /// <summary>Formats for the avatar sync. Testable without Unity/Steam.</summary>
    public static class SyncProtocol
    {
        public const string Prefix = "avsk2";
        /// <summary>Lobby member data per player.</summary>
        public const string MemberKey = "avsk";
        /// <summary>Host lobby data: approved checksums.</summary>
        public const string ApprovedKey = "avsk.ok";
        /// <summary>Host lobby data: "1" = settings may change during the match.</summary>
        public const string LiveKey = "avsk.live";
        /// <summary>Lobby data of the host: "1" = emotes during minigames allowed, "0" = not (task 030).</summary>
        public const string EmoteMinigameKey = "avsk.emote.mg";
        /// <summary>Channel for SteamNetworkingMessages; the game itself only uses the old P2P interface (channels 0 and 1).</summary>
        public const int Channel = 7;
        public const int ChunkSize = 64 * 1024;
        /// <summary>Steam lobby data may be at most 8 KB.</summary>
        public const int MaxLobbyValue = 8000;

        public sealed class Member
        {
            public string Version = "";
            public int NetUserId = -1;
            public string Name = "";
            /// <summary>SHA-256 (hex, lower case) of the shared avatar, empty = none.</summary>
            public string Sha = "";
            public long Size;
            /// <summary>Per-avatar settings, compact (see <see cref="AvatarSettings"/>).</summary>
            public string Settings = "";
        }

        public static string EncodeMember(Member m)
            => string.Join("|", Prefix, Clean(m.Version), m.NetUserId.ToString(CultureInfo.InvariantCulture), Clean(m.Name),
                IsSha(m.Sha) ? m.Sha : "", m.Size.ToString(CultureInfo.InvariantCulture), Clean(m.Settings));

        public static Member DecodeMember(string s)
        {
            if (string.IsNullOrEmpty(s))
                return null;
            var p = s.Split('|');
            if (p.Length < 6 || p[0] != Prefix)
                return null;
            var m = new Member { Version = p[1], Name = p[3] };
            if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out m.NetUserId))
                return null;
            string sha = p[4].ToLowerInvariant();
            if (IsSha(sha) && long.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out m.Size) && m.Size > 0)
                m.Sha = sha;
            else
                m.Size = 0;
            if (p.Length > 6)
            m.Settings = AvatarSettings.Decode(p[6]).Encode(); // normalised and clamped
            return m;
        }

        /// <summary>Approval list for the lobby data; truncated to the 8 KB limit.</summary>
        public static string EncodeApproved(IEnumerable<string> shas)
        {
            var sb = new StringBuilder();
            foreach (var s in shas)
            {
                if (!IsSha(s) || sb.Length + s.Length + 1 > MaxLobbyValue)
                    continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(s);
            }
            return sb.ToString();
        }

        public static HashSet<string> DecodeApproved(string s)
        {
            var res = new HashSet<string>();
            if (!string.IsNullOrEmpty(s))
                foreach (var part in s.Split(','))
                {
                    string sha = part.Trim().ToLowerInvariant();
                    if (IsSha(sha))
                        res.Add(sha);
                }
            return res;
        }

        public static bool IsSha(string s)
        {
            if (s == null || s.Length != 64)
                return false;
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            return true;
        }

        public static string Hex(byte[] hash)
        {
            var sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static byte[] Unhex(string sha)
        {
            var b = new byte[sha.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = byte.Parse(sha.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return b;
        }

        // ---- Binary messages: [type][32-byte SHA][int index][int total][data] ----

        /// <summary>Emote (task 030): index = emote id (0 = stop), total = running number, sha = <see cref="NoSha"/>.
        /// Mod versions without emotes drop kinds above 5.</summary>
        public enum Kind : byte { Want = 1, Chunk = 2, Missing = 3, Settings = 4, Have = 5, Emote = 6 }
        public static readonly string NoSha = new string('0', 64);
        private const int HeaderSize = 1 + 32 + 4 + 4;

        public static byte[] Encode(Kind kind, string sha, int index, int total, byte[] data = null, int offset = 0, int count = 0)
        {
            var b = new byte[HeaderSize + (data != null ? count : 0)];
            b[0] = (byte)kind;
            Buffer.BlockCopy(Unhex(sha), 0, b, 1, 32);
            WriteInt(b, 33, index);
            WriteInt(b, 37, total);
            if (data != null)
                Buffer.BlockCopy(data, offset, b, HeaderSize, count);
            return b;
        }

        public static bool TryDecode(byte[] b, out Kind kind, out string sha, out int index, out int total, out int dataOffset)
        {
            kind = 0;
            sha = null;
            index = total = dataOffset = 0;
            if (b == null || b.Length < HeaderSize || b[0] < 1 || b[0] > (byte)Kind.Emote)
                return false;
            kind = (Kind)b[0];
            var h = new byte[32];
            Buffer.BlockCopy(b, 1, h, 0, 32);
            sha = Hex(h);
            index = ReadInt(b, 33);
            total = ReadInt(b, 37);
            dataOffset = HeaderSize;
            return index >= 0 && total >= 0;
        }

        public static int ChunkCount(long size) => (int)((size + ChunkSize - 1) / ChunkSize);

        private static void WriteInt(byte[] b, int o, int v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
        }

        private static int ReadInt(byte[] b, int o) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);

        private static string Clean(string s) => (s ?? "").Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');
    }

    /// <summary>
    /// Receives a file in chunks. The receiver requests at most <see cref="Window"/> chunks at a time
    /// (flow control without querying the send buffer) and requests again after <see cref="Timeout"/> seconds.
    /// </summary>
    public sealed class Download
    {
        public const int Window = 8;
        public const double Timeout = 6;
        /// <summary>Give up only after the owner said "not offered" for this long without sending chunks.</summary>
        public const double MissingGrace = 20;
        private double _missingSince = -1;

        public readonly string Sha;
        public readonly long Size;
        public readonly int Total;
        public readonly ulong Source;
        private readonly byte[] _data;
        private readonly bool[] _have;
        private readonly Dictionary<int, double> _pending = new Dictionary<int, double>();
        private int _next;
        public int Received { get; private set; }
        public double LastProgress { get; private set; }
        public readonly double Started;

        public Download(string sha, long size, ulong source, double now)
        {
            Sha = sha;
            Size = size;
            Source = source;
            Total = SyncProtocol.ChunkCount(size);
            _data = new byte[size];
            _have = new bool[Total];
            LastProgress = now;
            Started = now;
        }

        /// <summary>"21 MB in 14 s (1,5 MB/s)".</summary>
        public static string Rate(long bytes, double seconds)
        {
            double mb = bytes / 1048576.0, sec = Math.Max(seconds, 0.001);
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB in {1:0.0} s ({2:0.00} MB/s)", mb, seconds, mb / sec);
        }

        public bool Complete => Received == Total;

        /// <summary>Chunks to request now (new and timed out).</summary>
        public List<int> Requests(double now)
        {
            var res = new List<int>();
            foreach (var kv in new List<KeyValuePair<int, double>>(_pending))
                if (now - kv.Value > Timeout)
                {
                    _pending[kv.Key] = now;
                    res.Add(kv.Key);
                }
            while (_pending.Count < Window && _next < Total)
            {
                if (!_have[_next])
                {
                    _pending[_next] = now;
                    res.Add(_next);
                }
                _next++;
            }
            return res;
        }

        /// <summary>Accepts a chunk; false on wrong size or index.</summary>
        public bool Accept(int index, byte[] buf, int offset, int count, double now)
        {
            if (index < 0 || index >= Total)
                return false;
            long start = (long)index * SyncProtocol.ChunkSize;
            int expected = (int)Math.Min(SyncProtocol.ChunkSize, Size - start);
            if (count != expected)
                return false;
            _pending.Remove(index);
            if (_have[index])
                return true;
            Buffer.BlockCopy(buf, offset, _data, (int)start, count);
            _have[index] = true;
            Received++;
            LastProgress = now;
            return true;
        }

        public byte[] Data => _data;

        /// <summary>
        /// The owner answered "not offered". That also happens briefly (lobby data changing, someone joining), so keep the
        /// chunks and let the timeouts ask again; true = gone for MissingGrace seconds without progress, give up.
        /// </summary>
        public bool OwnerMissing(double now)
        {
            if (_missingSince < 0 || LastProgress > _missingSince)
                _missingSince = now;
            return now - _missingSince >= MissingGrace;
        }
    }

    /// <summary>Who may see which avatar of another player.</summary>
    public static class SyncRules
    {
        /// <summary>Own avatar may be shared: always-share switch, or this checksum was confirmed once.</summary>
        public static bool OwnConfirmed(string ownSha, bool alwaysShare, ICollection<string> confirmed)
            => ownSha != null && (alwaysShare || (confirmed != null && confirmed.Contains(ownSha)));

        /// <summary>Host: why an avatar is approved without asking, or null (ask).</summary>
        public static string AutoApproveReason(bool identicalFile, bool trustedId, bool friend)
            => identicalFile ? "identical file in your folder" : trustedId ? "trusted Steam ID" : friend ? "Steam friend" : null;

        /// <summary>
        /// Visible once the host has approved it. With preview (host only, switch or button) also undecided ones,
        /// rejected ones never.
        /// </summary>
        public static bool Visible(string sha, bool preview, ICollection<string> approved, ICollection<string> rejected)
        {
            if (!SyncProtocol.IsSha(sha))
                return false;
            if (rejected != null && rejected.Contains(sha))
                return false;
            if (approved != null && approved.Contains(sha))
                return true;
            return preview;
        }

        /// <summary>Short status of another player's avatar for the status window.</summary>
        public static string Status(string sha, long size, long maxBytes, bool cached, int downloadPercent,
            bool iAmHost, ICollection<string> approved, ICollection<string> rejected)
        {
            if (!SyncProtocol.IsSha(sha)) return Loc.T("shares no avatar");
            if (rejected != null && rejected.Contains(sha)) return Loc.T("rejected");
            if (size > maxBytes) return Loc.T("too large");
            if (downloadPercent >= 0) return Loc.F("loading {0} %", downloadPercent);
            if (!cached) return Loc.T("not loaded");
            if (approved != null && approved.Contains(sha)) return Loc.T("shown");
            return Loc.T(iAmHost ? "waiting for your approval" : "waiting for the host's approval");
        }

        /// <summary>Trusted Steam IDs from the config ("7656…, 7656…"); names do not count, they can be faked.</summary>
        public static HashSet<ulong> ParseSteamIds(string s)
        {
            var res = new HashSet<ulong>();
            if (string.IsNullOrEmpty(s))
                return res;
            foreach (var part in s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (ulong.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 76561197960265728UL)
                    res.Add(id);
            return res;
        }

        public static string FormatSteamIds(IEnumerable<ulong> ids)
        {
            var list = new List<ulong>(ids);
            list.Sort();
            return string.Join(", ", list);
        }

        /// <summary>Readable shortcut: "F6 + LeftControl" → "Ctrl+F6" (German: "Strg+F6").</summary>
        public static string KeyLabel(string mainKey, IEnumerable<string> modifiers)
        {
            var parts = new List<string>();
            foreach (var m in modifiers)
                parts.Add(m.Replace("Left", "").Replace("Right", "").Replace("Control", Loc.T("Ctrl")).Replace("Shift", Loc.T("Shift")));
            parts.Add(mainKey);
            return string.Join("+", parts);
        }

        /// <summary>Match start hint: who is missing your avatar? Empty = everyone has it.</summary>
        public static List<string> MissingAt(IEnumerable<KeyValuePair<string, bool>> membersHave)
        {
            var res = new List<string>();
            foreach (var kv in membersHave)
                if (!kv.Value)
                    res.Add(kv.Key);
            return res;
        }

        /// <summary>Download only within the size limit and only what is not there yet or rejected.</summary>
        public static bool ShouldDownload(string sha, long size, long maxBytes, bool cached, ICollection<string> rejected)
            => SyncProtocol.IsSha(sha) && size > 0 && size <= maxBytes && !cached && (rejected == null || !rejected.Contains(sha));
    }
}
