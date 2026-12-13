using System;
using System.Collections.Generic;
using System.IO;

namespace AvatarSkins
{
    /// <summary>Installs a staged update (used by the patcher before the plugins load). No dependencies besides mscorlib.</summary>
    public static class UpdateApply
    {
        /// <summary>Staging folder under BepInEx; the patcher moves its content into place at the next game start.</summary>
        public const string StagingDir = "AvatarSkins-update";
        public const string ReadyFile = "ready.txt";

        /// <summary>
        /// Patcher side: moves a complete staged update (ready.txt present) into the BepInEx folder.
        /// Files that cannot be replaced (the running patcher itself) are skipped. Returns the installed version or null.
        /// </summary>
        public static string Apply(string bepInExRoot, string selfPath, Action<string> log)
        {
            string dir = Path.Combine(bepInExRoot, StagingDir);
            string ready = Path.Combine(dir, ReadyFile);
            if (!File.Exists(ready))
            {
                if (Directory.Exists(dir))
                {
                    log("incomplete update folder removed");
                    try { Directory.Delete(dir, true); } catch (Exception e) { log("cleanup: " + e.Message); }
                }
                return null;
            }
            string version = File.ReadAllText(ready).Trim();
            var done = new List<string>();
            foreach (string src in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(src, ready, StringComparison.OrdinalIgnoreCase))
                    continue;
                string rel = src.Substring(dir.Length + 1).Replace('\\', '/');
                string dst = Path.Combine(bepInExRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                if (selfPath != null && string.Equals(Path.GetFullPath(dst), Path.GetFullPath(selfPath), StringComparison.OrdinalIgnoreCase))
                {
                    log($"{rel}: in use, replaced at the next update via the installer");
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
                done.Add(rel);
            }
            Directory.Delete(dir, true);
            log($"update {version} installed: {string.Join(", ", done)}");
            return version;
        }
    }
}
