using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>
    /// Optional file server of the group (server/avatar_server.py): avatars come from there instead of slowly over
    /// Steam P2P. Files are addressed by SHA-256, so the host's approval still applies to exactly that file.
    /// Unity-free so it can be tested; the requests themselves are in AvatarSync.
    /// </summary>
    public sealed class ServerSource
    {
        public enum Outcome { Done, Missing, RetryLater, WrongToken, GiveUp }

        public const int MaxParallel = 3;
        public const double MissingRetry = 60, ErrorRetry = 120, UploadRetry = 300;

        public string BaseUrl { get; }
        public string Token { get; }
        public bool Enabled => BaseUrl != null && Token.Length > 0 && !TokenRejected;
        /// <summary>Server answered 401: token wrong, server off until the config changes.</summary>
        public bool TokenRejected { get; private set; }
        public string LastError { get; private set; } = "";

        private readonly Dictionary<string, double> _notBefore = new Dictionary<string, double>();
        private readonly Dictionary<string, double> _uploadNotBefore = new Dictionary<string, double>();
        private readonly HashSet<string> _uploaded = new HashSet<string>();

        public ServerSource(string url, string token)
        {
            BaseUrl = NormalizeUrl(url);
            Token = (token ?? "").Trim();
        }

        /// <summary>"https://host/path/" → "https://host/path"; anything not http(s) → null (off).</summary>
        public static string NormalizeUrl(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0 || !Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
                return null;
            return url.TrimEnd('/');
        }

        public string AvatarUrl(string sha) => BaseUrl + "/v1/avatars/" + sha;
        public string AuthHeader => "Bearer " + Token;

        /// <summary>Ask the server for this avatar now? Not while it is known to be missing or failing.</summary>
        public bool ShouldTry(string sha, double now)
            => Enabled && SyncProtocol.IsSha(sha) && (!_notBefore.TryGetValue(sha, out var t) || now >= t);

        /// <summary>Result of a download (HTTP status, 0 = no connection). Missing/errors → P2P meanwhile.</summary>
        public Outcome DownloadResult(string sha, long status, double now, string error = null)
        {
            var o = Classify(status);
            switch (o)
            {
                case Outcome.Done:
                    _notBefore.Remove(sha);
                    LastError = "";
                    break;
                case Outcome.Missing:
                    _notBefore[sha] = now + MissingRetry;
                    break;
                case Outcome.WrongToken:
                    TokenRejected = true;
                    LastError = "token rejected (401)";
                    break;
                default:
                    _notBefore[sha] = now + ErrorRetry;
                    LastError = Describe(status, error);
                    break;
            }
            return o;
        }

        /// <summary>Upload your own avatar? Only once per file and session, with a pause after errors.</summary>
        public bool ShouldUpload(string sha, double now)
            => Enabled && SyncProtocol.IsSha(sha) && !_uploaded.Contains(sha)
               && (!_uploadNotBefore.TryGetValue(sha, out var t) || now >= t);

        /// <summary>Result of HEAD (200 = already there) or PUT (200/201 = stored).</summary>
        public Outcome UploadResult(string sha, long status, double now, string error = null, string body = null)
        {
            Outcome o;
            if (status == 200 || status == 201) o = Outcome.Done;
            else if (status == 401) o = Outcome.WrongToken;
            else if (status == 413 || status == 422) o = Outcome.GiveUp;   // too large, not a glb, too many triangles
            else o = Outcome.RetryLater;                                     // 429, 507, 5xx, no connection
            switch (o)
            {
                case Outcome.Done:
                case Outcome.GiveUp:
                    _uploaded.Add(sha);
                    if (o == Outcome.GiveUp) LastError = Describe(status, error, body);
                    break;
                case Outcome.WrongToken:
                    TokenRejected = true;
                    LastError = "token rejected (401)";
                    break;
                default:
                    _uploadNotBefore[sha] = now + UploadRetry;
                    LastError = Describe(status, error, body);
                    break;
            }
            return o;
        }

        public bool IsUploaded(string sha) => _uploaded.Contains(sha);

        public static Outcome Classify(long status)
        {
            if (status == 200 || status == 206) return Outcome.Done;
            if (status == 404) return Outcome.Missing;
            if (status == 401) return Outcome.WrongToken;
            return Outcome.RetryLater;
        }

        /// <summary>"HTTP 413: larger than 40 MB" with the server's reason ({"error": "…"}). A 413 as HTML page comes
        /// from a proxy in front of the server (e.g. nginx client_max_body_size).</summary>
        public static string Describe(long status, string error, string body = null)
        {
            if (status == 0)
                return "no connection" + (string.IsNullOrEmpty(error) ? "" : $" ({error})");
            var m = System.Text.RegularExpressions.Regex.Match(body ?? "", "\"error\"\\s*:\\s*\"([^\"]{1,120})\"");
            if (m.Success)
                return $"HTTP {status}: {m.Groups[1].Value}";
            if (status == 413 && (body ?? "").TrimStart().StartsWith("<"))
                return "HTTP 413: too large for the proxy in front of the server";
            return $"HTTP {status}";
        }

        /// <summary>Short state for the status window.</summary>
        public string State()
        {
            if (BaseUrl == null) return Loc.T("off (no [Sync] SourceUrl)");
            if (Token.Length == 0) return Loc.T("off (no [Sync] SourceToken)");
            if (TokenRejected) return Loc.T("token rejected, check [Sync] SourceToken");
            return LastError.Length > 0 ? Loc.F("on, last error: {0}", LastError) : Loc.T("on");
        }
    }
}
