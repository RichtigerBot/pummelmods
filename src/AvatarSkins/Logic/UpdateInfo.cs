using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>
    /// Mod updates from the GitHub releases of the public repo (tag avatar-skins-v&lt;version&gt;, asset
    /// AvatarSkins-PummelParty-&lt;version&gt;.zip with a sha256 digest). Unity-free; requests are in Updater.
    /// </summary>
    public static class UpdateInfo
    {
        public const string ReleasesUrl = "https://api.github.com/repos/RichtigerBot/pummelmods/releases?per_page=100";
        public const string TagPrefix = "avatar-skins-v";
        public const string AssetPrefix = "AvatarSkins-PummelParty-";
        public const string StagingDir = UpdateApply.StagingDir;
        public const string ReadyFile = UpdateApply.ReadyFile;

        public sealed class Release
        {
            public string Version, Tag, ZipUrl, Sha256, PageUrl;
            public long Size;
        }

        /// <summary>Highest published (not draft, not prerelease) release with a zip and a sha256 digest, or null.</summary>
        public static Release Latest(string releasesJson)
        {
            JArray arr;
            try { arr = JArray.Parse(releasesJson ?? ""); }
            catch (Exception) { return null; }
            Release best = null;
            foreach (var r in arr.OfType<JObject>())
            {
                if ((bool?)r["draft"] == true || (bool?)r["prerelease"] == true)
                    continue;
                string tag = (string)r["tag_name"] ?? "";
                if (!tag.StartsWith(TagPrefix, StringComparison.Ordinal))
                    continue;
                string ver = tag.Substring(TagPrefix.Length);
                if (ParseVersion(ver) == null)
                    continue;
                string want = AssetPrefix + ver + ".zip";
                var asset = (r["assets"] as JArray)?.OfType<JObject>().FirstOrDefault(a => (string)a["name"] == want);
                string digest = (string)asset?["digest"] ?? "";
                if (asset == null || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                    continue;
                string sha = digest.Substring(7).ToLowerInvariant();
                if (sha.Length != 64 || !sha.All(Uri.IsHexDigit))
                    continue;
                var rel = new Release
                {
                    Version = ver, Tag = tag, Sha256 = sha, Size = (long?)asset["size"] ?? 0,
                    ZipUrl = (string)asset["browser_download_url"], PageUrl = (string)r["html_url"] ?? "",
                };
                if (string.IsNullOrEmpty(rel.ZipUrl) || !rel.ZipUrl.StartsWith("https://", StringComparison.Ordinal))
                    continue;
                if (best == null || Compare(rel.Version, best.Version) > 0)
                    best = rel;
            }
            return best;
        }

        /// <summary>Offer this release? Newer than the running version and not skipped.</summary>
        public static bool ShouldOffer(Release r, string current, string skipped)
            => r != null && Compare(r.Version, current) > 0 && (skipped ?? "").Trim() != r.Version;

        /// <summary>"0.7.3" → [0,7,3]; null if not a plain dotted version.</summary>
        public static int[] ParseVersion(string v)
        {
            var parts = (v ?? "").Trim().Split('.');
            if (parts.Length < 2 || parts.Length > 4)
                return null;
            var n = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Length == 0 || parts[i].Length > 6 || !parts[i].All(char.IsDigit) || !int.TryParse(parts[i], out n[i]))
                    return null;
            return n;
        }

        /// <summary>Compares dotted versions (missing parts = 0); invalid ones are the lowest.</summary>
        public static int Compare(string a, string b)
        {
            var x = ParseVersion(a);
            var y = ParseVersion(b);
            if (x == null || y == null)
                return (x == null ? 0 : 1) - (y == null ? 0 : 1);
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
                if (p != q)
                    return p < q ? -1 : 1;
            }
            return 0;
        }

        /// <summary>
        /// Zip entry → path below BepInEx for the update, or null (not part of the update). Only the plugin and the
        /// patcher folder; the converter, BepInEx itself, configs and avatars stay untouched.
        /// "AvatarSkins-PummelParty-0.8.0/Into-the-game-folder/BepInEx/plugins/AvatarSkins/AvatarSkins.dll" →
        /// "plugins/AvatarSkins/AvatarSkins.dll".
        /// </summary>
        public static string TargetFor(string entry)
        {
            if (string.IsNullOrEmpty(entry))
                return null;
            var parts = entry.Replace('\\', '/').Split('/');
            int i = Array.IndexOf(parts, "BepInEx");
            if (i < 1 || parts[i - 1] != "Into-the-game-folder" || parts.Length < i + 4)
                return null;
            var rest = parts.Skip(i + 1).ToArray();
            if (rest.Any(p => p.Length == 0 || p == "." || p == ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                return null;
            bool plugin = rest[0] == "plugins" && rest[1] == "AvatarSkins";
            bool patcher = rest[0] == "patchers" && rest[1] == "AvatarSkins";
            if (!plugin && !patcher)
                return null;
            return string.Join("/", rest);
        }
    }
}
