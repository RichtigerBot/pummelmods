using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BepInEx.Configuration;
using Steamworks;
using UnityEngine;
using UnityEngine.Networking;

namespace AvatarSkins
{
    /// <summary>
    /// Avatar sync, hybrid design:
    /// - Lobby member data ("avsk"): version, net user ID, name, SHA-256 and size of the shared avatar.
    /// - Host lobby data ("avsk.ok"): approved checksums.
    /// - Files in chunks via SteamNetworkingMessages (channel 7), cached under data/avatar-skins/cache/&lt;sha&gt;.vrm.
    /// The game only uses the old P2P interface (SteamNetworking, channels 0/1); the two do not interfere.
    /// After the match starts the game leaves the Steam lobby; mapping and approvals stay known from the lobby.
    /// Optional: a file server of the group ([Sync] SourceUrl/SourceToken, server/avatar_server.py). Your own avatar is
    /// uploaded there after you confirm sharing; others load it from there first and fall back to P2P.
    /// </summary>
    internal sealed class AvatarSync : MonoBehaviour
    {
        internal static AvatarSync Instance;

        internal static ConfigEntry<int> MaxMB, MaxTriangles;
        internal static ConfigEntry<string> SharedCfg;
        internal static ConfigEntry<KeyboardShortcut> ApproveKey, RejectKey;
        internal static ConfigEntry<string> SourceUrlCfg, SourceTokenCfg;

        private const int SendReliable = 8, SendAutoRestartBrokenSession = 32; // k_nSteamNetworkingSend_*
        private const int MaxParallelDownloads = 2;

        private Callback<SteamNetworkingMessagesSessionRequest_t> _sessionRequest;
        private ulong _self, _lobby;
        private bool _inLobby, _isHost;
        private float _nextTick;
        private string _memberDataSent, _approvedSent;

        private readonly Dictionary<ulong, SyncProtocol.Member> _members = new Dictionary<ulong, SyncProtocol.Member>();
        private readonly HashSet<string> _approved = new HashSet<string>();   // host: saved; others: read from the host
        private readonly HashSet<string> _rejected = new HashSet<string>();   // host only, saved
        private readonly Dictionary<string, Download> _downloads = new Dictionary<string, Download>();
        private readonly Dictionary<string, float> _retryAfter = new Dictionary<string, float>();
        private readonly IntPtr[] _inbox = new IntPtr[64];

        // group file server (optional)
        private sealed class HttpDownload { public long Size; public UnityWebRequest Req; }
        private readonly Dictionary<string, HttpDownload> _http = new Dictionary<string, HttpDownload>();
        private ServerSource _server;
        private string _serverKey;
        private bool _uploading;

        /// <summary>Recreated when the config changes (then a rejected token is tried again).</summary>
        private ServerSource Server
        {
            get
            {
                string key = SourceUrlCfg.Value + "\n" + SourceTokenCfg.Value;
                if (_server == null || key != _serverKey)
                {
                    _server = new ServerSource(SourceUrlCfg.Value, SourceTokenCfg.Value);
                    _serverKey = key;
                }
                return _server;
            }
        }

        // "arrived" confirmations, status window, hints
        internal static ConfigEntry<KeyboardShortcut> PanelKey;
        internal static ConfigEntry<bool> LiveCfg, PreviewCfg, AlwaysShareCfg, ApproveFriendsCfg, ServerHintCfg;
        internal static ConfigEntry<string> TrustedCfg;
        /// <summary>Checksum → file in your own avatar folder (same bytes = no transfer, auto-approved as host).</summary>
        private Dictionary<string, string> _localBySha = new Dictionary<string, string>();
        private string _localSignature = "";
        private float _nextLocalScan;
        private volatile bool _localScanning;
        /// <summary>Host: avatars shown temporarily as a preview (not approved).</summary>
        private readonly HashSet<string> _previewing = new HashSet<string>();
        private bool _liveAllowed;
        /// <summary>Host rule read from the lobby: emotes during minigames (true until the host says otherwise).</summary>
        private bool _emoteMinigameAllowed = true;
        internal static ConfigEntry<bool> EmoteMinigameCfg;
        private bool LiveNow => _isHost ? LiveCfg.Value : _liveAllowed;
        /// <summary>In the match and the host allows no changes: the state at match start applies.</summary>
        private bool Frozen => _wasInGame && !LiveNow;
        private readonly Dictionary<ulong, HashSet<string>> _peerHas = new Dictionary<ulong, HashSet<string>>();
        private readonly HashSet<string> _haveSent = new HashSet<string>();
        private readonly HashSet<ulong> _absentLogged = new HashSet<ulong>();
        private bool _steamMissing, _panel, _wasInGame;
        private string _hint;
        /// <summary>Current hint is about the group server: offer to paste an invite code.</summary>
        private bool _hintServer, _serverHintShown;
        private bool _asCards; // hints and questions are shown by the mod menu, not in OnGUI
        private string _inviteMsg;
        private Rect _panelRect = new Rect(40, 40, 560, 680);
        private Vector2 _scroll;
        private AvatarSettings _edit;
        private string _editFor;
        private bool _editDirty;
        private float _editWriteAt;
        private bool _cursorSaved, _cursorWasVisible;
        private CursorLockMode _cursorWasLock;

        // own avatar
        private string _ownPath, _ownSha;
        private long _ownSize;
        private int _ownTriangles;
        /// <summary>Above your own [Sync] MaxTriangles: the others (same default limit) do not show it.</summary>
        private bool OwnTooHeavy => _ownSha != null && _ownTriangles > MaxTriangles.Value;
        private DateTime _ownStamp;
        private byte[] _ownBytes;
        private string _ownSettings = "";
        private DateTime _ownSettingsStamp;
        private string _settingsBroadcast = "";

        /// <summary>Settings of your own avatar (from &lt;Name&gt;.json next to the VRM), compact.</summary>
        internal static string OwnSettings => Instance?._ownSettings ?? "";

        private string CacheDir => Path.Combine(Plugin.AvatarDir, "cache");
        private string ApprovedFile => ListFile(ConfigCompat.ApprovedFile, ConfigCompat.OldApprovedFile);
        private string RejectedFile => ListFile(ConfigCompat.RejectedFile, ConfigCompat.OldRejectedFile);

        /// <summary>Approval list in the avatar folder; an old German-named file is renamed once.</summary>
        private static string ListFile(string name, string oldName)
        {
            string p = Path.Combine(Plugin.AvatarDir, name), old = Path.Combine(Plugin.AvatarDir, oldName);
            try
            {
                if (!File.Exists(p) && File.Exists(old))
                {
                    File.Move(old, p);
                    Log($"{oldName} → {name}");
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning($"[Sync] rename {oldName}: {ex.Message}"); }
            return p;
        }
        private static long MaxBytes => Math.Max(1, MaxMB.Value) * 1024L * 1024L;

        private static void Log(string msg) => Plugin.Log.LogInfo("[Sync] " + msg);

        internal static void BindConfig(ConfigFile cfg)
        {
            const string s = ConfigCompat.SyncSection;
            ConfigEntry<T> B<T>(string key, T def, string desc) => ConfigMigrator.Bind(cfg, s, key, def, desc);
            MaxMB = B("MaxMB", 60, "Largest VRM file that is shared or downloaded (MB).");
            MaxTriangles = B("MaxTriangles", 300000, "Avatars of other players with more triangles are not shown.");
            SharedCfg = B("Shared", "",
                "Checksums of your own avatars you confirmed you are allowed to share (approve key).");
            ApproveKey = B("ApproveKey", new KeyboardShortcut(KeyCode.F6),
                "Confirm sharing your own avatar; as host: accept a new avatar of another player.");
            RejectKey = B("RejectKey", new KeyboardShortcut(KeyCode.F6, KeyCode.LeftControl),
                "As host: reject a new avatar of another player.");
            LiveCfg = B("AllowChangesInMatch", false,
                "Host only: avatar settings of other players may change during the match. " +
                "Off = the state at match start applies, changes only count in the lobby.");
            EmoteMinigameCfg = B("EmotesInMinigames", true,
                "Host only: players may use emotes during minigames. Off = emotes only in the lobby, on the board and on result screens. Fixed when the match starts.");
            PreviewCfg = B("PreviewBeforeApproval", false,
                "Host only: show new avatars already before approval. Off = default figure until you accept (preview button available).");
            AlwaysShareCfg = B("AlwaysShare", true,
                "Share every own avatar without asking (you confirm that you may distribute your avatars). Off = confirm each one with the approve key.");
            ApproveFriendsCfg = B("ApproveFriends", true,
                "Host only: avatars of your Steam friends are approved without asking. Limits still apply.");
            TrustedCfg = B("TrustedSteamIDs", "",
                "Host only: Steam IDs (64 bit, comma separated) whose avatars are approved without asking. Limits still apply.");
            PanelKey = B("StatusKey", new KeyboardShortcut(KeyCode.F4),
                "Status window: players, transfers, approvals and settings of your own avatar.");
            SourceUrlCfg = B("SourceUrl", "",
                "Optional file server of your group (e.g. https://avatars.example.org): avatars load from there much faster " +
                "than over Steam. Empty = Steam only.");
            SourceTokenCfg = B("SourceToken", "",
                "Group token for SourceUrl (from whoever runs the server). Keep it within the group.");
            ServerHintCfg = B("ServerHint", true,
                "Hint in the lobby when no group server is set up or the token was rejected (once per game start).");
        }

        private void Start()
        {
            try
            {
                Instance = this;
                if (!SteamManager.Initialized)
                {
                    Log("Steam not initialized, sync off.");
                    _steamMissing = true;
                    _hint = Loc.T("Steam is not available: avatars are not shared.\nOnly you can see your avatar.");
                    return;
                }
                _self = SteamUser.GetSteamID().m_SteamID;
                Directory.CreateDirectory(CacheDir);
                LoadSet(ApprovedFile, _approved);
                LoadSet(RejectedFile, _rejected);
                SteamNetworkingUtils.InitRelayNetworkAccess();
                // No SetConfigValue: it crashed the game at startup (0.4.0); the default send rate is enough.
                _sessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
                Log($"ready, Steam ID {_self}, cache {Directory.GetFiles(CacheDir, "*.vrm").Length} files, {_approved.Count} approvals");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Sync] Start: " + e);
                enabled = false;
            }
        }

        private void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t r)
        {
            ulong id = r.m_identityRemote.GetSteamID64();
            if (_members.ContainsKey(id) || LobbyHas(id))
            {
                var ident = r.m_identityRemote;
                SteamNetworkingMessages.AcceptSessionWithUser(ref ident);
            }
            else
            {
                Log($"session request from {id} rejected (not in lobby/match)");
            }
        }

        private bool LobbyHas(ulong id)
        {
            if (!_inLobby)
                return false;
            var lobby = new CSteamID(_lobby);
            int n = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < n; i++)
                if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == id)
                    return true;
            return false;
        }

        /// <summary>The mod menu (modmenue.pummelparty) opens with F4; then F4 no longer opens this window too.
        /// The window stays reachable from the mod menu (Avatar Skins page) and with another StatusKey.</summary>
        internal static bool ModMenuLoaded => BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("modmenue.pummelparty");

        internal static bool PanelKeyTakenByModMenu =>
            FolderLink.StatusKeyClashes(PanelKey.Value.MainKey.ToString(), PanelKey.Value.Modifiers.Any(), ModMenuLoaded);

        private bool _statusKeyChecked;

        /// <summary>Once per start (all plugins are loaded by then): with the mod menu, StatusKey = F4 is cleared,
        /// otherwise the menu shows F4 as bound twice. The window stays reachable from the mod menu.</summary>
        private void ClearClashingStatusKey()
        {
            _statusKeyChecked = true;
            if (!PanelKeyTakenByModMenu)
                return;
            PanelKey.Value = KeyboardShortcut.Empty;
            Plugin.Log.LogInfo("StatusKey F4 cleared: the mod menu opens with F4. The sync window is in the mod menu (Avatar Skins).");
        }

        internal static void TogglePanel()
        {
            if (Instance == null)
                return;
            Instance._panel = !Instance._panel;
            if (Instance._panel) { Instance._hint = null; Instance._hintServer = false; }
        }

        // ------------------------------------------------------------------ Main loop

        private void Update()
        {
            try
            {
                if (!_statusKeyChecked)
                    ClearClashingStatusKey();
                FolderOpener.Tick();
                if (PanelKey.Value.IsDown() && !PanelKeyTakenByModMenu)
                    TogglePanel();
                UpdateCursor();
                ShowCards();
                if (_steamMissing)
                    return;
                Receive();
                PumpDownloads();
                HandleKeys();
                if (_editDirty && Time.unscaledTime >= _editWriteAt)
                    WriteEdit();
                if (Time.unscaledTime >= _nextTick)
                {
                    _nextTick = Time.unscaledTime + 1f;
                    Tick();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[Sync] " + e);
            }
        }

        private void Tick()
        {
            ulong lobby = GameManager.CurrentLobby;
            // As host you stay alone in the Steam lobby during the match, the others have left it.
            // "In the lobby" therefore means: at least one other member.
            bool inLobby = lobby != 0 && SteamMatchmaking.GetNumLobbyMembers(new CSteamID(lobby)) > 1;
            if (inLobby && lobby != _lobby)
            {
                Log($"Lobby {lobby}");
                _members.Clear();
                _absentLogged.Clear();
                _haveSent.Clear();
                _peerHas.Clear();
                _memberDataSent = _approvedSent = null;
                _lobby = lobby;
            }
            if (inLobby && !_serverHintShown)
                ServerHint();
            if (inLobby != _inLobby)
            {
                if (!inLobby)
                    Log($"left the lobby (match running or ended); known: {_members.Count} players");
                _inLobby = inLobby;
            }
            bool inGame = GameManager.IsInGame();
            if (inGame && !_wasInGame)
                BuildStartHint();
            _wasInGame = inGame;
            ScanLocal();
            UpdateOwn();
            if (UpdateOwnSettings())
            {
                Patches.RefreshAll();
                _memberDataSent = null;
            }
            // Always send changes directly to the known players too (there is no shared lobby during the match)
            {
                if (OwnShared && _ownSettings != _settingsBroadcast && _members.Count == 0 && _wasInGame)
                {
                    Log("settings not sent: no known players");
                    _settingsBroadcast = _ownSettings;
                }
                if (OwnShared && _ownSettings != _settingsBroadcast && _members.Count > 0 && !Frozen)
                {
                    byte[] payload = System.Text.Encoding.UTF8.GetBytes(_ownSettings);
                    foreach (ulong peer in _members.Keys)
                        Send(peer, SyncProtocol.Encode(SyncProtocol.Kind.Settings, _ownSha, 0, 0, payload, 0, payload.Length));
                    _settingsBroadcast = _ownSettings;
                    Log($"settings sent to {_members.Count} players: {(_ownSettings.Length > 0 ? _ownSettings : "(none)")}");
                }
            }
            if (OwnShared && !_uploading && Server.ShouldUpload(_ownSha, Time.unscaledTime))
                StartCoroutine(Upload(Server, _ownSha, _ownPath));
            if (!_inLobby)
                return;

            var lob = new CSteamID(_lobby);
            _isHost = SteamMatchmaking.GetLobbyOwner(lob).m_SteamID == _self;
            PublishMember(lob);
            bool changed = ScanMembers(lob);
            if (_isHost)
            {
                changed |= AutoApprove();
                PublishApproved(lob);
            }
            else
                changed |= ReadApproved(lob);
            StartDownloads();
            SendHaves();
            if (changed)
                Patches.RefreshAll();
        }

        /// <summary>Reads &lt;Name&gt;.json next to your own VRM when it changes; true if the values changed.</summary>
        private bool UpdateOwnSettings()
        {
            string sidecar = _ownPath != null ? AvatarSettings.SidecarPath(_ownPath) : null;
            DateTime stamp = sidecar != null && File.Exists(sidecar) ? File.GetLastWriteTimeUtc(sidecar) : DateTime.MinValue;
            if (stamp == _ownSettingsStamp && (sidecar != null || _ownSettings.Length == 0))
                return false;
            _ownSettingsStamp = stamp;
            string enc = stamp != DateTime.MinValue ? AvatarSettings.FromJson(File.ReadAllText(sidecar)).Encode() : "";
            if (enc == _ownSettings)
                return false;
            _ownSettings = enc;
            Log("own settings: " + (enc.Length > 0 ? enc : "(none, local config applies)"));
            return true;
        }

        private void UpdateOwn()
        {
            string file = Plugin.OwnFile.Value;
            string path = string.IsNullOrEmpty(file) ? null : Path.Combine(Plugin.AvatarDir, file);
            if (path == null || !File.Exists(path))
            {
                _ownPath = _ownSha = null;
                _ownBytes = null;
                return;
            }
            var stamp = File.GetLastWriteTimeUtc(path);
            if (path == _ownPath && stamp == _ownStamp)
                return;
            _ownPath = path;
            _ownStamp = stamp;
            _ownSize = new FileInfo(path).Length;
            _ownBytes = null;
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                _ownSha = SyncProtocol.Hex(sha.ComputeHash(f));
            try
            {
                using (var f = File.OpenRead(path))
                    _ownTriangles = Glb.TriangleCount(Glb.ReadJson(f));
            }
            catch (Exception) { _ownTriangles = 0; }
            Log($"own avatar {file}: {_ownSize / 1024} KB, {_ownTriangles} triangles, {_ownSha.Substring(0, 12)}…" +
                (_ownSize > MaxBytes ? $" (larger than MaxMB {MaxMB.Value}, not shared)" : "") +
                (OwnTooHeavy ? $" (more than MaxTriangles {MaxTriangles.Value}: other players do not see it; reconvert with fewer triangles)" : ""));
        }

        private bool OwnConfirmed => SyncRules.OwnConfirmed(_ownSha, AlwaysShareCfg.Value, SharedSet());
        private bool OwnShared => OwnConfirmed && _ownSize <= MaxBytes;

        private static HashSet<string> SharedSet() => SyncProtocol.DecodeApproved(SharedCfg.Value);

        private void PublishMember(CSteamID lob)
        {
            var me = ZP.Net.NetSystem.MyPlayer;
            if (me == null)
                return;
            var m = new SyncProtocol.Member
            {
                Version = MyPluginInfo.PLUGIN_VERSION, NetUserId = me.UserID, Name = me.Name,
                Sha = OwnShared ? _ownSha : "", Size = OwnShared ? _ownSize : 0, Settings = OwnShared ? _ownSettings : "",
            };
            string data = SyncProtocol.EncodeMember(m);
            if (data == _memberDataSent)
                return;
            SteamMatchmaking.SetLobbyMemberData(lob, SyncProtocol.MemberKey, data);
            _memberDataSent = data;
            Log("own data: " + (m.Sha.Length > 0 ? $"sharing {Path.GetFileName(_ownPath)}" : "sharing no avatar") + $", net user ID {m.NetUserId}");
        }

        private bool old0(ulong id, out SyncProtocol.Member old) => _members.TryGetValue(id, out old);

        private bool ScanMembers(CSteamID lob)
        {
            bool changed = false;
            int n = SteamMatchmaking.GetNumLobbyMembers(lob);
            var present = new HashSet<ulong>();
            for (int i = 0; i < n; i++)
            {
                ulong id = SteamMatchmaking.GetLobbyMemberByIndex(lob, i).m_SteamID;
                if (id == _self)
                    continue;
                present.Add(id);
                var m = SyncProtocol.DecodeMember(SteamMatchmaking.GetLobbyMemberData(lob, new CSteamID(id), SyncProtocol.MemberKey));
                if (m == null)
                    continue;
                if (old0(id, out var old) && Frozen && old.Sha == m.Sha)
                    m.Settings = old.Settings; // locked during the match: keep the state from match start
                if (old != null && old.Sha == m.Sha && old.NetUserId == m.NetUserId && old.Name == m.Name && old.Settings == m.Settings)
                    continue;
                // Net user IDs are reassigned: drop older entries with the same ID
                foreach (var other in _members.Where(kv => kv.Key != id && kv.Value.NetUserId == m.NetUserId).Select(kv => kv.Key).ToList())
                    _members.Remove(other);
                _members[id] = m;
                changed = true;
                if (m.Version != MyPluginInfo.PLUGIN_VERSION && (old == null || old.Version != m.Version))
                    Log($"note: \"{m.Name}\" uses mod {m.Version}, you {MyPluginInfo.PLUGIN_VERSION}. New features only work when both have the same version.");
                Log($"player \"{m.Name}\" (net user ID {m.NetUserId}, mod {m.Version}): " +
                    (m.Sha.Length > 0 ? $"avatar {m.Sha.Substring(0, 12)}…, {m.Size / 1024} KB" + (IsCached(m.Sha) ? ", cached" : "") : "no shared avatar"));
            }
            // Whoever leaves the Steam lobby stays known: clients leave the lobby when the match starts,
            // but the mapping to the game figure is still needed. Forgotten only when a new lobby starts.
            foreach (var id in _members.Keys.Where(k => !present.Contains(k)))
                if (_absentLogged.Add(id))
                    Log($"player \"{_members[id].Name}\" is no longer in the Steam lobby (stays known)");
            _absentLogged.RemoveWhere(present.Contains);
            return changed;
        }

        /// <summary>Host: identical file in your own folder, trusted Steam ID or Steam friend → approve without asking.</summary>
        private bool AutoApprove()
        {
            bool changed = false;
            var trusted = SyncRules.ParseSteamIds(TrustedCfg.Value);
            foreach (var kv in _members)
            {
                var m = kv.Value;
                if (m.Sha.Length == 0 || _approved.Contains(m.Sha) || _rejected.Contains(m.Sha) || m.Size > MaxBytes)
                    continue;
                string why = SyncRules.AutoApproveReason(_localBySha.ContainsKey(m.Sha), trusted.Contains(kv.Key),
                                                         ApproveFriendsCfg.Value && IsFriend(kv.Key));
                if (why == null)
                    continue;
                _approved.Add(m.Sha);
                SaveSet(ApprovedFile, _approved);
                Log($"avatar of \"{m.Name}\" approved automatically ({why})");
                changed = true;
            }
            return changed;
        }

        private void PublishApproved(CSteamID lob)
        {
            var list = new List<string>();
            if (OwnShared)
                list.Add(_ownSha);
            list.AddRange(_members.Values.Select(m => m.Sha).Where(s => _approved.Contains(s)));
            string data = SyncProtocol.EncodeApproved(list.Distinct());
            string live = LiveCfg.Value ? "1" : "0";
            string emo = EmoteMinigameCfg.Value ? "1" : "0";
            if (data + "|" + live + "|" + emo == _approvedSent)
                return;
            SteamMatchmaking.SetLobbyData(lob, SyncProtocol.ApprovedKey, data);
            SteamMatchmaking.SetLobbyData(lob, SyncProtocol.LiveKey, live);
            SteamMatchmaking.SetLobbyData(lob, SyncProtocol.EmoteMinigameKey, emo);
            _approvedSent = data + "|" + live + "|" + emo;
        }

        private bool ReadApproved(CSteamID lob)
        {
            bool live = SteamMatchmaking.GetLobbyData(lob, SyncProtocol.LiveKey) == "1";
            if (live != _liveAllowed && !_wasInGame)
            {
                _liveAllowed = live;
                Log("host allows changes during the match: " + (live ? "yes" : "no"));
            }
            bool emo = EmoteRules.ParseMinigameRule(SteamMatchmaking.GetLobbyData(lob, SyncProtocol.EmoteMinigameKey));
            if (emo != _emoteMinigameAllowed && !_wasInGame)
            {
                _emoteMinigameAllowed = emo;
                Log("host allows emotes during minigames: " + (emo ? "yes" : "no"));
            }
            var set = SyncProtocol.DecodeApproved(SteamMatchmaking.GetLobbyData(lob, SyncProtocol.ApprovedKey));
            bool changed = false;
            foreach (var s in set)
                changed |= _approved.Add(s);   // kept for the match (not saved)
            return changed;
        }

        // ------------------------------------------------------------------ Files

        private string CachePath(string sha) => Path.Combine(CacheDir, sha + ".vrm");
        private bool IsCached(string sha) => _localBySha.ContainsKey(sha) || File.Exists(CachePath(sha));
        /// <summary>File to show: your own identical file, otherwise the cache.</summary>
        private string PathFor(string sha) => _localBySha.TryGetValue(sha, out var p) && File.Exists(p) ? p : CachePath(sha);

        /// <summary>Checksums of the VRMs in the avatar folder, recomputed on changes (in the background).</summary>
        private void ScanLocal()
        {
            if (_localScanning || Time.unscaledTime < _nextLocalScan)
                return;
            _nextLocalScan = Time.unscaledTime + 10f;
            string dir = Plugin.AvatarDir;
            if (!Directory.Exists(dir))
                return;
            var files = Directory.GetFiles(dir).Where(f => f.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f).ToArray();
            string sig = string.Join("|", files.Select(f => f + ":" + new FileInfo(f).Length + ":" + File.GetLastWriteTimeUtc(f).Ticks));
            if (sig == _localSignature)
                return;
            _localSignature = sig;
            _localScanning = true;
            var old = _localBySha;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = new Dictionary<string, string>();
                try
                {
                    var known = old.ToDictionary(kv => kv.Value, kv => kv.Key);
                    using (var sha = SHA256.Create())
                        foreach (var f in files)
                        {
                            using (var fs = File.OpenRead(f))
                                res[SyncProtocol.Hex(sha.ComputeHash(fs))] = f;
                        }
                }
                catch (Exception) { }
                _localBySha = res;
                _localScanning = false;
            });
        }

        private void StartDownloads()
        {
            var server = Server;
            foreach (var kv in _members)
            {
                var m = kv.Value;
                if (_downloads.ContainsKey(m.Sha) || _http.ContainsKey(m.Sha))
                    continue;
                if (!SyncRules.ShouldDownload(m.Sha, m.Size, MaxBytes, IsCached(m.Sha), _isHost ? _rejected : null))
                    continue;
                // Server first; P2P only while the server does not have it or fails
                if (server.ShouldTry(m.Sha, Time.unscaledTime))
                {
                    if (_http.Count < ServerSource.MaxParallel)
                        StartCoroutine(HttpGet(server, m.Sha, m.Size, m.Name));
                    continue;
                }
                if (_downloads.Count >= MaxParallelDownloads || (_retryAfter.TryGetValue(m.Sha, out var t) && Time.unscaledTime < t))
                    continue;
                _downloads[m.Sha] = new Download(m.Sha, m.Size, kv.Key, Time.unscaledTime);
                Log($"downloading avatar of \"{m.Name}\" ({m.Size / 1024} KB, {SyncProtocol.ChunkCount(m.Size)} chunks)");
            }
        }

        private void PumpDownloads()
        {
            foreach (var d in _downloads.Values.ToList())
            {
                double now = Time.unscaledTime;
                if (now - d.LastProgress > 30)
                {
                    Log($"download {d.Sha.Substring(0, 12)}… aborted (30 s without data, {d.Received}/{d.Total})");
                    Abort(d.Sha);
                    continue;
                }
                foreach (int i in d.Requests(now))
                    Send(d.Source, SyncProtocol.Encode(SyncProtocol.Kind.Want, d.Sha, i, d.Total));
            }
        }

        private void Abort(string sha)
        {
            _downloads.Remove(sha);
            _retryAfter[sha] = Time.unscaledTime + 30f;
        }

        private void Finish(Download d)
        {
            _downloads.Remove(d.Sha);
            string got;
            using (var sha = SHA256.Create())
                got = SyncProtocol.Hex(sha.ComputeHash(d.Data));
            if (got != d.Sha)
            {
                Log($"wrong checksum for {d.Sha.Substring(0, 12)}…, discarded");
                _retryAfter[d.Sha] = Time.unscaledTime + 30f;
                return;
            }
            string tmp = CachePath(d.Sha) + ".part";
            File.WriteAllBytes(tmp, d.Data);
            if (File.Exists(CachePath(d.Sha)))
                File.Delete(CachePath(d.Sha));
            File.Move(tmp, CachePath(d.Sha));
            Log($"avatar {d.Sha.Substring(0, 12)}… downloaded: {Download.Rate(d.Size, Time.unscaledTime - d.Started)}");
            Patches.RefreshAll();
        }

        // ------------------------------------------------------------------ Group file server

        /// <summary>Loads an avatar from the server into the cache (checked against the checksum).</summary>
        private IEnumerator HttpGet(ServerSource server, string sha, long size, string name)
        {
            Directory.CreateDirectory(CacheDir);
            string part = CachePath(sha) + ".http";
            var req = new UnityWebRequest(server.AvatarUrl(sha), "GET") { downloadHandler = new DownloadHandlerFile(part) { removeFileOnAbort = true } };
            req.SetRequestHeader("Authorization", server.AuthHeader);
            _http[sha] = new HttpDownload { Size = size, Req = req };
            float started = Time.unscaledTime, lastProgress = started;
            ulong last = 0;
            string abort = null;
            var op = req.SendWebRequest();
            while (!op.isDone)
            {
                if (req.downloadedBytes != last) { last = req.downloadedBytes; lastProgress = Time.unscaledTime; }
                if ((long)req.downloadedBytes > MaxBytes) abort = "larger than MaxMB";
                else if (Time.unscaledTime - lastProgress > 30) abort = "30 s without data";
                if (abort != null) { req.Abort(); break; }
                yield return null;
            }
            long status = abort != null || req.result == UnityWebRequest.Result.ConnectionError ? 0 : req.responseCode;
            string error = abort ?? req.error;
            bool ok = abort == null && req.result == UnityWebRequest.Result.Success;
            req.Dispose();
            string got = null;
            if (ok)
            {
                var hashed = new bool[1];
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        using (var h = SHA256.Create())
                        using (var f = File.OpenRead(part))
                            got = SyncProtocol.Hex(h.ComputeHash(f));
                    }
                    catch (Exception) { }
                    System.Threading.Volatile.Write(ref hashed[0], true);
                });
                while (!System.Threading.Volatile.Read(ref hashed[0]))
                    yield return null;
                if (got != sha) { ok = false; status = 0; error = "wrong checksum"; }
            }
            _http.Remove(sha);
            server.DownloadResult(sha, ok ? 200 : status, Time.unscaledTime, error);
            if (!ok)
            {
                try { if (File.Exists(part)) File.Delete(part); } catch (Exception) { }
                Log(status == 404 ? $"avatar of \"{name}\" not on the server yet, using Steam meanwhile"
                                  : $"server download {sha.Substring(0, 12)}… failed ({(status != 0 ? "HTTP " + status + ", " : "")}{error}), using Steam meanwhile");
                yield break;
            }
            try
            {
                if (File.Exists(CachePath(sha)))
                    File.Delete(CachePath(sha));
                File.Move(part, CachePath(sha));
            }
            catch (Exception e) { Log($"cache write failed: {e.Message}"); yield break; }
            Log($"avatar of \"{name}\" loaded from the server: {Download.Rate(size, Time.unscaledTime - started)}");
            Patches.RefreshAll();
        }

        /// <summary>Uploads your own shared avatar once (HEAD first: maybe it is already there).</summary>
        private IEnumerator Upload(ServerSource server, string sha, string path)
        {
            _uploading = true;
            try
            {
                string url = server.AvatarUrl(sha);
                long status;
                string error;
                using (var head = UnityWebRequest.Head(url))
                {
                    head.SetRequestHeader("Authorization", server.AuthHeader);
                    yield return head.SendWebRequest();
                    status = head.result == UnityWebRequest.Result.ConnectionError ? 0 : head.responseCode;
                    error = head.error;
                }
                if (status != 404)
                {
                    var o = server.UploadResult(sha, status, Time.unscaledTime, error);
                    Log(o == ServerSource.Outcome.Done ? "own avatar is already on the server" : $"server check failed: {server.LastError}");
                    yield break;
                }
                byte[] data;
                try { data = File.ReadAllBytes(path); }
                catch (Exception e) { Log($"upload: cannot read {Path.GetFileName(path)}: {e.Message}"); yield break; }
                float started = Time.unscaledTime;
                using (var put = new UnityWebRequest(url, "PUT"))
                {
                    put.uploadHandler = new UploadHandlerRaw(data) { contentType = "model/gltf-binary" };
                    put.downloadHandler = new DownloadHandlerBuffer();
                    put.SetRequestHeader("Authorization", server.AuthHeader);
                    put.SetRequestHeader("X-Steam-Id", _self.ToString());
                    yield return put.SendWebRequest();
                    status = put.result == UnityWebRequest.Result.ConnectionError ? 0 : put.responseCode;
                    error = put.error;
                    var o = server.UploadResult(sha, status, Time.unscaledTime, error, put.downloadHandler?.text);
                    if (o == ServerSource.Outcome.Done)
                        Log($"own avatar uploaded to the server: {Download.Rate(data.Length, Time.unscaledTime - started)}");
                    else
                        Log($"upload failed: {server.LastError} {put.downloadHandler?.text}");
                }
            }
            finally { _uploading = false; }
        }

        /// <summary>Download progress in percent from Steam or the server, -1 = none.</summary>
        private int Percent(string sha)
        {
            if (_downloads.TryGetValue(sha, out var d))
                return d.Received * 100 / Math.Max(1, d.Total);
            if (_http.TryGetValue(sha, out var h))
                return (int)Math.Min(99, (long)h.Req.downloadedBytes * 100 / Math.Max(1, h.Size));
            return -1;
        }

        // ------------------------------------------------------------------ Network

        private void Send(ulong peer, byte[] bytes)
        {
            var ident = new SteamNetworkingIdentity();
            ident.SetSteamID64(peer);
            var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var r = SteamNetworkingMessages.SendMessageToUser(ref ident, h.AddrOfPinnedObject(), (uint)bytes.Length,
                    SendReliable | SendAutoRestartBrokenSession, SyncProtocol.Channel);
                if (r != EResult.k_EResultOK)
                    Log($"send to {peer}: {r}");
            }
            finally
            {
                h.Free();
            }
        }

        /// <summary>Host rule for emotes during minigames: as host (or without a lobby) your own setting, otherwise the host's.</summary>
        internal static bool EmotesInMinigames
        {
            get
            {
                var s = Instance;
                if (s == null || s._steamMissing || s._isHost || s._lobby == 0)
                    return EmoteMinigameCfg?.Value ?? true;
                return s._emoteMinigameAllowed;
            }
        }

        /// <summary>Emote (task 030) to all known players with the mod: id 0 = stop.</summary>
        internal static void SendEmote(int id, int seq)
        {
            var s = Instance;
            if (s == null || s._steamMissing)
                return;
            try
            {
                var msg = SyncProtocol.Encode(SyncProtocol.Kind.Emote, SyncProtocol.NoSha, id, seq);
                foreach (ulong peer in s._members.Keys)
                    s.Send(peer, msg);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Sync] emote: " + e.Message); }
        }

        private void Receive()
        {
            for (int round = 0; round < 8; round++)
            {
                int n = SteamNetworkingMessages.ReceiveMessagesOnChannel(SyncProtocol.Channel, _inbox, _inbox.Length);
                if (n <= 0)
                    return;
                for (int i = 0; i < n; i++)
                {
                    var m = SteamNetworkingMessage_t.FromIntPtr(_inbox[i]);
                    ulong from = m.m_identityPeer.GetSteamID64();
                    var bytes = new byte[m.m_cbSize];
                    Marshal.Copy(m.m_pData, bytes, 0, m.m_cbSize);
                    SteamNetworkingMessage_t.Release(_inbox[i]);
                    Handle(from, bytes);
                }
            }
        }

        private void Handle(ulong from, byte[] b)
        {
            if (!SyncProtocol.TryDecode(b, out var kind, out var sha, out var index, out var total, out int off))
                return;
            switch (kind)
            {
                case SyncProtocol.Kind.Want:
                    if (!OwnShared || sha != _ownSha || !_members.ContainsKey(from))
                    {
                        Send(from, SyncProtocol.Encode(SyncProtocol.Kind.Missing, sha, index, 0));
                        return;
                    }
                    if (_ownBytes == null)
                        _ownBytes = File.ReadAllBytes(_ownPath);
                    int count = (int)Math.Min(SyncProtocol.ChunkSize, _ownBytes.Length - (long)index * SyncProtocol.ChunkSize);
                    if (count <= 0)
                        return;
                    Send(from, SyncProtocol.Encode(SyncProtocol.Kind.Chunk, sha, index, SyncProtocol.ChunkCount(_ownBytes.Length),
                        _ownBytes, index * SyncProtocol.ChunkSize, count));
                    break;
                case SyncProtocol.Kind.Chunk:
                    if (_downloads.TryGetValue(sha, out var d) && d.Source == from && d.Accept(index, b, off, b.Length - off, Time.unscaledTime) && d.Complete)
                        Finish(d);
                    break;
                case SyncProtocol.Kind.Settings:
                    if (Frozen)
                        break; // locked during the match
                    if (_members.TryGetValue(from, out var sm) && sm.Sha == sha)
                    {
                        string enc = AvatarSettings.Decode(System.Text.Encoding.UTF8.GetString(b, off, b.Length - off)).Encode();
                        if (enc != sm.Settings)
                        {
                            sm.Settings = enc;
                            Log($"settings of \"{sm.Name}\": {(enc.Length > 0 ? enc : "(none)")}");
                            Patches.RefreshAll();
                        }
                    }
                    break;
                case SyncProtocol.Kind.Have:
                    if (sha == _ownSha)
                    {
                        if (!_peerHas.TryGetValue(from, out var set))
                            _peerHas[from] = set = new HashSet<string>();
                        if (set.Add(sha))
                            Log($"avatar arrived at \"{NameOf(from)}\"");
                    }
                    break;
                case SyncProtocol.Kind.Emote:
                    if (_members.TryGetValue(from, out var em) && em.NetUserId >= 0)
                        EmotePlayer.Instance?.Remote(em.NetUserId, index, em.Name);
                    break;
                case SyncProtocol.Kind.Missing:
                    if (_downloads.TryGetValue(sha, out var dm) && dm.Source == from && dm.OwnerMissing(Time.unscaledTime))
                    {
                        Log($"player no longer offers {sha.Substring(0, 12)}… ({dm.Received}/{dm.Total} chunks)");
                        Abort(sha);
                    }
                    break;
            }
        }

        // ------------------------------------------------------------------ Confirm / approve

        private bool IsPending(SyncProtocol.Member m)
            => _isHost && m.Sha.Length > 0 && IsCached(m.Sha) && !_approved.Contains(m.Sha) && !_rejected.Contains(m.Sha);

        private SyncProtocol.Member FirstPending() => _inLobby ? _members.Values.FirstOrDefault(IsPending) : null;

        private static string Label(KeyboardShortcut k)
            => SyncRules.KeyLabel(k.MainKey.ToString(), k.Modifiers.Select(x => x.ToString()));

        private static bool IsFriend(ulong id)
        {
            try { return id != 0 && SteamFriends.HasFriend(new CSteamID(id), EFriendFlags.k_EFriendFlagImmediate); }
            catch (Exception) { return false; }
        }

        private bool IsTrusted(ulong id) => id != 0 && SyncRules.ParseSteamIds(TrustedCfg.Value).Contains(id);

        /// <summary>Host: add or remove a Steam ID in the trust list (names do not count, they can be faked).</summary>
        private void SetTrusted(ulong id, string name, bool trust)
        {
            if (id == 0)
                return;
            var ids = SyncRules.ParseSteamIds(TrustedCfg.Value);
            if (trust ? !ids.Add(id) : !ids.Remove(id))
                return;
            TrustedCfg.Value = SyncRules.FormatSteamIds(ids);
            Log(trust ? $"\"{name}\" ({id}) trusted: avatars without asking from now on" : $"\"{name}\" ({id}) no longer trusted");
            _nextTick = 0;
        }

        private void TogglePreview(SyncProtocol.Member m)
        {
            if (!_previewing.Remove(m.Sha))
                _previewing.Add(m.Sha);
            Patches.RefreshAll();
        }

        /// <summary>Once per game start in the lobby: no group server or token rejected → hint with "paste invite code".</summary>
        private void ServerHint()
        {
            var srv = Server;
            if (srv.Enabled || !ServerHintCfg.Value || _hint != null)
                return;
            _serverHintShown = true;
            _hintServer = true;
            _hint = srv.TokenRejected
                ? Loc.T("Group server: the token was rejected.\nCopy the current invite code and paste it here.")
                : Loc.T("No group server set up: avatars load slowly over Steam.\nCopy the invite code (from whoever runs the server) and paste it here.");
            Log("server hint: " + srv.State());
        }

        /// <summary>Invite code from the clipboard → [Sync] SourceUrl/SourceToken.</summary>
        private bool PasteInvite()
        {
            string clip = GUIUtility.systemCopyBuffer;
            if (!InviteCode.TryDecode(clip, out var url, out var token))
            {
                _inviteMsg = Loc.T("No invite code in the clipboard (it starts with AVS1-).");
                return false;
            }
            SourceUrlCfg.Value = url;
            SourceTokenCfg.Value = token; // BepInEx saves the config right away; Server is recreated
            _inviteMsg = Loc.F("Group server set up: {0}", url);
            Log("invite code applied: " + url);
            _nextTick = 0;
            return true;
        }

        private void CopyInvite()
        {
            string code = InviteCode.Encode(SourceUrlCfg.Value, SourceTokenCfg.Value);
            if (code == null)
                return;
            GUIUtility.systemCopyBuffer = code;
            _inviteMsg = Loc.T("Invite code copied. Send it only privately: it contains the group token.");
            Log("invite code copied");
        }

        private bool NeedsOwnConfirm => _inLobby && _ownSha != null && !OwnConfirmed && _ownSize <= MaxBytes;

        private void HandleKeys()
        {
            if (RejectKey.Value.IsDown())
            {
                var p = FirstPending();
                if (p != null)
                    Decide(p, false);
                return;
            }
            if (!ApproveKey.Value.IsDown())
                return;
            if (NeedsOwnConfirm)
            {
                var set = SharedSet();
                set.Add(_ownSha);
                SharedCfg.Value = SyncProtocol.EncodeApproved(set);
                Log($"sharing {Path.GetFileName(_ownPath)} confirmed");
                _nextTick = 0;
                return;
            }
            var pending = FirstPending();
            if (pending != null)
                Decide(pending, true);
        }

        private string NameOf(ulong id) => _members.TryGetValue(id, out var m) ? m.Name : id.ToString();

        /// <summary>Tells each player which of their avatars are already cached here (for the match start hint).</summary>
        private void SendHaves()
        {
            foreach (var kv in _members)
            {
                var m = kv.Value;
                if (m.Sha.Length == 0 || !IsCached(m.Sha) || !_haveSent.Add(kv.Key + ":" + m.Sha))
                    continue;
                Send(kv.Key, SyncProtocol.Encode(SyncProtocol.Kind.Have, m.Sha, 0, 0));
            }
        }

        /// <summary>At match start: hint if your own avatar does not reach everyone.</summary>
        private void BuildStartHint()
        {
            if (_ownPath == null)
                return;
            var lines = new List<string>();
            string name = Path.GetFileNameWithoutExtension(_ownPath);
            if (!OwnConfirmed)
                lines.Add(Loc.F("Sharing \"{0}\" is not confirmed ({1} in the lobby).", name, Label(ApproveKey.Value)));
            else if (_ownSize > MaxBytes)
                lines.Add(Loc.F("\"{0}\" is larger than {1} MB and is not shared.", name, MaxMB.Value));
            else if (OwnTooHeavy)
                lines.Add(Loc.F("\"{0}\" has {1} triangles, others only show up to {2}. Reconvert it with fewer triangles.", name, _ownTriangles, MaxTriangles.Value));
            else
            {
                var missing = SyncRules.MissingAt(_members.Select(kv => new KeyValuePair<string, bool>(kv.Value.Name,
                    _peerHas.TryGetValue(kv.Key, out var set) && set.Contains(_ownSha))));
                if (missing.Count > 0)
                    lines.Add(Loc.F("Not yet arrived at: {0}", string.Join(", ", missing)));
                if (!_isHost && !_approved.Contains(_ownSha))
                    lines.Add(Loc.T("The host has not approved your avatar yet."));
            }
            int withoutMod = ZP.Net.NetSystem.UserCount - 1 - _members.Count;
            if (withoutMod > 0)
                lines.Add(Loc.F("{0} player(s) without this mod see the default figure.", withoutMod));
            if (lines.Count == 0)
                return;
            _hint = Loc.T("Your avatar is not visible to everyone:") + "\n" + string.Join("\n", lines);
            _hintServer = false;
            Log("start hint: " + string.Join(" | ", lines));
        }

        private void UpdateCursor()
        {
            bool need = _panel || _hint != null || (!_panel && FirstPending() != null);
            if (need)
            {
                if (!_cursorSaved)
                {
                    _cursorWasVisible = Cursor.visible;
                    _cursorWasLock = Cursor.lockState;
                    _cursorSaved = true;
                }
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            else if (_cursorSaved)
            {
                Cursor.visible = _cursorWasVisible;
                Cursor.lockState = _cursorWasLock;
                _cursorSaved = false;
            }
        }

        /// <summary>
        /// Questions and hints as cards of the mod menu, same order as in <see cref="OnGUI"/>: hint, approval, own avatar, loading.
        /// Without the mod menu OnGUI draws them.
        /// </summary>
        private void ShowCards()
        {
            _asCards = false;
            if (_hint != null && !_panel)
            {
                // first line = title
                int cut = _hint.IndexOf('\n');
                var buttons = new List<string>();
                var actions = new List<Action>();
                if (_hintServer)
                {
                    buttons.Add("+" + Loc.T("Paste invite code"));
                    actions.Add(PasteInviteFromHint);
                }
                buttons.Add(Loc.T("OK"));
                actions.Add(CloseHint);
                if (!_steamMissing)
                {
                    buttons.Add(Loc.T("Show status"));
                    actions.Add(() => { CloseHint(); _panel = true; });
                }
                _asCards = Notice.Card("hint", cut < 0 ? _hint : _hint.Substring(0, cut), cut < 0 ? null : _hint.Substring(cut + 1), "warn",
                    buttons.ToArray(), i => actions[i]());
                if (!_asCards)
                    return;
            }
            var pend = _panel ? null : FirstPending();
            if (pend != null && _hint == null)
            {
                bool previewOn = PreviewCfg.Value || _previewing.Contains(pend.Sha);
                var buttons = new List<string>
                {
                    "+" + Loc.F("Accept  [{0}]", Label(ApproveKey.Value)), "-" + Loc.F("Reject  [{0}]", Label(RejectKey.Value)),
                };
                if (!PreviewCfg.Value)
                    buttons.Add(Loc.T(previewOn ? "Preview off" : "Preview"));
                _asCards = Notice.Card("approve", Loc.T("New avatar – approval needed"), ApproveText(pend, previewOn), null, buttons.ToArray(), i =>
                {
                    if (i == 2)
                        TogglePreview(pend);
                    else
                        Decide(pend, i == 0);
                });
                return;
            }
            string text = StatusText();
            if (text != null)
                _asCards = Notice.Card("status", null, text);
            else if (Notice.Available)
                _asCards = true;
        }

        private void CloseHint()
        {
            _hint = null;
            _hintServer = false;
        }

        private void PasteInviteFromHint()
        {
            bool ok = PasteInvite();
            _hint = _inviteMsg;
            _hintServer = !ok;
        }

        private string ApproveText(SyncProtocol.Member p, bool previewOn)
        {
            int others = _members.Values.Count(IsPending) - 1;
            return Loc.F("\"{0}\" wants to show an avatar ({1:0.0} MB).", p.Name, p.Size / 1048576.0) + "\n"
                + (previewOn
                    ? Loc.T("Preview on: only you see it already, the others only after your approval.")
                    : Loc.T("Until you approve it, everyone (you too) sees the default figure."))
                + (others > 0 ? "\n" + Loc.F("({0} more after this)", others) : "");
        }

        /// <summary>Question about the own avatar or loading progress, otherwise null.</summary>
        private string StatusText()
        {
            if (NeedsOwnConfirm)
                return Loc.F("Share your avatar \"{0}\" with the group?\n{1}: Yes – you confirm that you may distribute it.",
                             Path.GetFileNameWithoutExtension(_ownPath), Label(ApproveKey.Value)) +
                       (OwnTooHeavy ? "\n" + Loc.F("Note: {0} triangles, others only show up to {1}.", _ownTriangles, MaxTriangles.Value) : "");
            if (_http.Count > 0)
                return Loc.F("Loading avatar from the server … {0} %", Percent(_http.Keys.First()));
            return _downloads.Count > 0 ? Loc.F("Loading avatar … {0} %", Percent(_downloads.Keys.First())) : null;
        }

        private void OnGUI()
        {
            GUISkin old = GameSkin.Begin();
            DrawGui();
            GUI.skin = old;
        }

        private void DrawGui()
        {
            if (_panel)
                _panelRect = GUILayout.Window(0x41565348, _panelRect, DrawPanel, $"Avatar Skins {MyPluginInfo.PLUGIN_VERSION} – Sync ({PanelKey.Value})");
            if (_asCards)
                return;
            if (_hint != null && !_panel)
            {
                var r = new Rect(Screen.width / 2f - 320, 60, 640, 150);
                GUILayout.BeginArea(r, GUI.skin.box);
                GUILayout.Label(_hint, new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true });
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (_hintServer && GUILayout.Button(Loc.T("Paste invite code"), GUILayout.Height(28)))
                    PasteInviteFromHint();
                if (GUILayout.Button(Loc.T("OK"), GUILayout.Height(28))) CloseHint();
                if (!_steamMissing && GUILayout.Button(Loc.T("Show status"), GUILayout.Height(28))) { CloseHint(); _panel = true; }
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }

            var pend = _panel ? null : FirstPending();
            if (pend != null && _hint == null)
            {
                DrawApprovePrompt(pend);
                return;
            }
            string text = StatusText();
            if (text == null)
                return;
            var style = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            GUI.Box(new Rect(Screen.width / 2f - 300, Screen.height - 130, 600, 64), text, style);
        }

        /// <summary>Clear approval prompt at the top centre, with buttons (mouse) and keys.</summary>
        private void DrawApprovePrompt(SyncProtocol.Member p)
        {
            bool previewOn = PreviewCfg.Value || _previewing.Contains(p.Sha);
            var r = new Rect(Screen.width / 2f - 360, 40, 720, 230);
            GUI.Box(r, GUIContent.none);
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, r.width - 40, r.height - 28));
            GUILayout.Label(Loc.T("New avatar – approval needed"),
                new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter });
            GUILayout.Label(ApproveText(p, previewOn), new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, wordWrap = true });
            GUILayout.FlexibleSpace();
            var btn = new GUIStyle(GUI.skin.button) { fontSize = 18 };
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.F("Accept  [{0}]", Label(ApproveKey.Value)), btn, GUILayout.Height(40))) Decide(p, true);
            if (GUILayout.Button(Loc.F("Reject  [{0}]", Label(RejectKey.Value)), btn, GUILayout.Height(40))) Decide(p, false);
            if (!PreviewCfg.Value && GUILayout.Button(Loc.T(previewOn ? "Preview off" : "Preview"), btn, GUILayout.Height(40), GUILayout.Width(150))) TogglePreview(p);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawPanel(int id)
        {
            var bold = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            _scroll = GUILayout.BeginScrollView(_scroll);
            if (_steamMissing)
            {
                GUILayout.Label(Loc.T("Steam not available, sync off."));
            }
            else
            {
                GUILayout.Label(Loc.T(_wasInGame ? "In the match" : _inLobby ? "In the lobby" : "No lobby") +
                                (_inLobby ? Loc.T(_isHost ? ", you are the host" : ", the host decides on approvals") : ""));
                if (_isHost)
                {
                    bool v = GUILayout.Toggle(LiveCfg.Value, Loc.T(" Allow changes during the match (host)"));
                    if (v != LiveCfg.Value) { LiveCfg.Value = v; _nextTick = 0; }
                    bool em = GUILayout.Toggle(EmoteMinigameCfg.Value, Loc.T(" Allow emotes during minigames (host)"));
                    if (em != EmoteMinigameCfg.Value) { EmoteMinigameCfg.Value = em; _nextTick = 0; }
                    bool f = GUILayout.Toggle(ApproveFriendsCfg.Value, Loc.T(" Approve avatars of Steam friends automatically (host)"));
                    if (f != ApproveFriendsCfg.Value) { ApproveFriendsCfg.Value = f; _nextTick = 0; }
                }
                else
                {
                    GUILayout.Label(Loc.F("Changes during the match: {0} (set by the host)", Loc.T(_liveAllowed ? "allowed" : "only in the lobby")));
                    GUILayout.Label(Loc.F("Emotes during minigames: {0} (set by the host)", Loc.T(_emoteMinigameAllowed ? "allowed" : "off")));
                }

                // own avatar
                GUILayout.Space(6);
                GUILayout.Label(Loc.T("Your avatar"), bold);
                bool always = GUILayout.Toggle(AlwaysShareCfg.Value, Loc.T(" Always share my avatars (I may distribute them)"));
                if (always != AlwaysShareCfg.Value) { AlwaysShareCfg.Value = always; _nextTick = 0; Log("always share: " + (always ? "on" : "off")); }
                if (_ownPath == null)
                    GUILayout.Label(Loc.T("none selected (F7 or [Avatars] OwnAvatar)"));
                else
                {
                    GUILayout.Label($"{Path.GetFileName(_ownPath)} – {_ownSize / 1048576.0:0.0} MB – {_ownTriangles:N0} " + Loc.T("triangles") + $" – {_ownSha.Substring(0, 12)}…");
                    if (OwnTooHeavy)
                        GUILayout.Label(Loc.F("Too many triangles: others only show avatars up to {0}. Reconvert it with fewer triangles (converter: \"Triangles up to\").", MaxTriangles.Value),
                                        new GUIStyle(GUI.skin.label) { wordWrap = true, normal = { textColor = new Color(1f, 0.6f, 0.3f) } });
                    if (_ownSize > MaxBytes)
                        GUILayout.Label(Loc.F("larger than {0} MB, not shared", MaxMB.Value));
                    else if (!OwnConfirmed)
                    {
                        if (GUILayout.Button(Loc.T("Confirm sharing (I may distribute it)")))
                        {
                            var set = SharedSet();
                            set.Add(_ownSha);
                            SharedCfg.Value = SyncProtocol.EncodeApproved(set);
                            _nextTick = 0;
                        }
                    }
                    else
                    {
                        var arrived = _members.Where(kv => _peerHas.TryGetValue(kv.Key, out var hs) && hs.Contains(_ownSha)).Select(kv => kv.Value.Name).ToList();
                        GUILayout.Label(Loc.F("shared; arrived at: {0}", arrived.Count > 0 ? string.Join(", ", arrived) : Loc.T("nobody yet")) +
                                        (Server.IsUploaded(_ownSha) ? ", " + Loc.T("uploaded to the server") : ""));
                    }
                }
                GUILayout.Label(Loc.F("Server: {0}", Server.State()));
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(Loc.T("Paste invite code"))) PasteInvite();
                if (Server.BaseUrl != null && Server.Token.Length > 0 && GUILayout.Button(Loc.T("Copy invite code"))) CopyInvite();
                GUILayout.EndHorizontal();
                if (_inviteMsg != null)
                    GUILayout.Label(_inviteMsg, new GUIStyle(GUI.skin.label) { wordWrap = true });

                // players
                GUILayout.Space(6);
                GUILayout.Label(Loc.F("Players with the mod ({0})", _members.Count), bold);
                if (_members.Count == 0)
                    GUILayout.Label(Loc.T("none"));
                foreach (var kv in _members.ToList())
                {
                    var m = kv.Value;
                    int pct = Percent(m.Sha);
                    string st = SyncRules.Status(m.Sha, m.Size, MaxBytes, IsCached(m.Sha), pct, _isHost, _approved, _isHost ? _rejected : null);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{m.Name}  (Mod {m.Version}{(m.Version != MyPluginInfo.PLUGIN_VERSION ? Loc.T(" ≠ yours") : "")})", GUILayout.Width(230));
                    GUILayout.Label(st + (m.Sha.Length > 0 ? $", {m.Size / 1048576.0:0.0} MB" : ""));
                    GUILayout.EndHorizontal();
                    if (m.Settings.Length > 0)
                        GUILayout.Label(Loc.F("    Settings: {0}", m.Settings));
                    if (IsPending(m))
                    {
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button(Loc.T("Accept"))) Decide(m, true);
                        if (GUILayout.Button(Loc.T("Reject"))) Decide(m, false);
                        if (!PreviewCfg.Value && GUILayout.Button(Loc.T(_previewing.Contains(m.Sha) ? "Preview off" : "Preview"))) TogglePreview(m);
                        GUILayout.EndHorizontal();
                    }
                    if (_isHost)
                    {
                        bool t = IsTrusted(kv.Key);
                        bool nt = GUILayout.Toggle(t, Loc.F(" Trust (Steam ID {0}): avatars without asking", kv.Key));
                        if (nt != t) SetTrusted(kv.Key, m.Name, nt);
                    }
                }
            }

            // settings of your own avatar
            GUILayout.Space(6);
            GUILayout.Label(Loc.T("Settings of your avatar (apply for everyone)"), bold);
            if (_ownPath == null)
                GUILayout.Label(Loc.T("no own avatar"));
            else
            {
                if (Frozen)
                    GUILayout.Label(_isHost
                        ? Loc.T("Match running: locked. \"Allow changes during the match\" above unlocks it.")
                        : Loc.T("Match running: locked, the host does not allow changes during the match."));
                bool was = GUI.enabled;
                GUI.enabled = was && !Frozen;
                DrawEditor();
                GUI.enabled = was;
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button(Loc.T("Close")))
                _panel = false;
            GUI.DragWindow();
        }

        private void Decide(SyncProtocol.Member m, bool approve)
        {
            _previewing.Remove(m.Sha);
            if (approve)
            {
                _approved.Add(m.Sha);
                SaveSet(ApprovedFile, _approved);
                Log($"avatar of \"{m.Name}\" approved");
            }
            else
            {
                _rejected.Add(m.Sha);
                SaveSet(RejectedFile, _rejected);
                Log($"avatar of \"{m.Name}\" rejected");
            }
            _nextTick = 0;
            Patches.RefreshAll();
        }

        private void DrawEditor()
        {
            if (_editFor != _ownPath || _edit == null)
            {
                string sc = AvatarSettings.SidecarPath(_ownPath);
                _edit = File.Exists(sc) ? AvatarSettings.FromJson(File.ReadAllText(sc)) : new AvatarSettings();
                _editFor = _ownPath;
                _editDirty = false;
            }
            float Slider(string label, float? v, float def, float min, float max)
            {
                float cur = v ?? def;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{label}: {cur:0.00}{(v == null ? " (Config)" : "")}", GUILayout.Width(220));
                float n = GUILayout.HorizontalSlider(cur, min, max);
                GUILayout.EndHorizontal();
                return (float)Math.Round(n, 2);
            }
            void Changed() { _editDirty = true; _editWriteAt = Time.unscaledTime + 0.4f; }

            float g = Slider(Loc.T("Scale"), _edit.Size, Plugin.Size.Value, 0.3f, 3f);
            if (_edit.Size == null ? Math.Abs(g - Plugin.Size.Value) > 0.005f : g != _edit.Size) { _edit.Size = g; Changed(); }
            float e = Slider(Loc.T("Brightness"), _edit.Exposure, Plugin.ExposureCfg.Value, 0.05f, 3f);
            if (_edit.Exposure == null ? Math.Abs(e - Plugin.ExposureCfg.Value) > 0.005f : e != _edit.Exposure) { _edit.Exposure = e; Changed(); }
            float sh = Slider(Loc.T("Shading"), _edit.Shade, Plugin.ShadeCfg.Value, 0f, 1f);
            if (_edit.Shade == null ? Math.Abs(sh - Plugin.ShadeCfg.Value) > 0.005f : sh != _edit.Shade) { _edit.Shade = sh; Changed(); }
            float k = Slider(Loc.T("Hat size"), _edit.HatSize, AvatarSettings.DefaultHatSize, 0.05f, 1.5f);
            if (_edit.HatSize == null ? Math.Abs(k - AvatarSettings.DefaultHatSize) > 0.005f : k != _edit.HatSize) { _edit.HatSize = k; Changed(); }
            float y = Slider(Loc.T("Hat height"), _edit.HatHeight, AvatarSettings.DefaultHatHeight, -2f, 4f);
            if (_edit.HatHeight == null ? Math.Abs(y - AvatarSettings.DefaultHatHeight) > 0.005f : y != _edit.HatHeight) { _edit.HatHeight = y; Changed(); }
            bool hh = GUILayout.Toggle(_edit.HideHat ?? Plugin.HideHat, Loc.T(" Hide hat"));
            if (hh != (_edit.HideHat ?? Plugin.HideHat)) { _edit.HideHat = hh; Changed(); }
            bool hc = GUILayout.Toggle(_edit.HideCape ?? Plugin.HideCape, Loc.T(" Hide cape"));
            if (hc != (_edit.HideCape ?? Plugin.HideCape)) { _edit.HideCape = hc; Changed(); }
            GUILayout.Label(Loc.F("saved in {0}", Path.GetFileName(AvatarSettings.SidecarPath(_ownPath))) + (_editDirty ? " …" : ""));
            if (GUILayout.Button(Loc.T("Reset (config values)")))
            {
                string sc = AvatarSettings.SidecarPath(_ownPath);
                if (File.Exists(sc))
                    File.Delete(sc);
                _edit = new AvatarSettings();
                _editDirty = false;
                _nextTick = 0;
            }
        }

        /// <summary>Writes the values from the status window to &lt;Name&gt;.json (other fields are kept).</summary>
        private void WriteEdit()
        {
            _editDirty = false;
            if (_ownPath == null || _edit == null)
                return;
            try
            {
                string sc = AvatarSettings.SidecarPath(_ownPath);
                Newtonsoft.Json.Linq.JObject o;
                try { o = File.Exists(sc) ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(sc)) : new Newtonsoft.Json.Linq.JObject(); }
                catch (Exception) { o = new Newtonsoft.Json.Linq.JObject(); }
                void Set(string key, object v) { o.Remove(ConfigCompat.OldSidecarKey(key)); if (v != null) o[key] = Newtonsoft.Json.Linq.JToken.FromObject(v); }
                Set("scale", _edit.Size);
                Set("brightness", _edit.Exposure);
                Set("shading", _edit.Shade);
                Set("hatScale", _edit.HatSize);
                Set("hatHeight", _edit.HatHeight);
                Set("hideHat", _edit.HideHat);
                Set("hideCape", _edit.HideCape);
                File.WriteAllText(sc, o.ToString(Newtonsoft.Json.Formatting.Indented));
                _nextTick = 0; // apply and distribute right away
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[Sync] saving settings: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ Queries for Patches

        /// <summary>Settings of another player's avatar (net user ID), compact; empty if unknown.</summary>
        internal static string RemoteSettings(int netUserId)
        {
            var s = Instance;
            if (s == null || netUserId < 0)
                return "";
            foreach (var m in s._members.Values)
                if (m.NetUserId == netUserId)
                    return m.Settings ?? "";
            return "";
        }

        /// <summary>Path to another player's avatar (net user ID) if downloaded and visible; otherwise null.</summary>
        internal static string RemotePath(int netUserId)
        {
            var s = Instance;
            if (s == null || netUserId < 0)
                return null;
            foreach (var kv in s._members)
            {
                var m = kv.Value;
                if (m.NetUserId != netUserId || m.Sha.Length == 0)
                    continue;
                bool preview = s._isHost && (PreviewCfg.Value || s._previewing.Contains(m.Sha));
                if (!s.IsCached(m.Sha) || !SyncRules.Visible(m.Sha, preview, s._approved, s._isHost ? s._rejected : null))
                    return null;
                return s.PathFor(m.Sha);
            }
            return null;
        }

        private static void LoadSet(string path, HashSet<string> set)
        {
            if (!File.Exists(path))
                return;
            foreach (var line in File.ReadAllLines(path))
            {
                string sha = line.Split(' ')[0].Trim().ToLowerInvariant();
                if (SyncProtocol.IsSha(sha))
                    set.Add(sha);
            }
        }

        private static void SaveSet(string path, HashSet<string> set) => File.WriteAllLines(path, set.OrderBy(x => x).ToArray());

        private void OnDestroy()
        {
            _sessionRequest?.Dispose();
            if (Instance == this)
                Instance = null;
        }
    }
}
