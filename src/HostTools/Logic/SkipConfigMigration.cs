using System;

namespace HostTools
{
    /// <summary>
    /// Takes over the settings of the former separate mod minigame-skip (up to 0.1.1,
    /// <c>minigameskip.pummelparty.cfg</c>, section [Bedienung]) into host-tools. No Unity, testable.
    /// </summary>
    public static class SkipConfigMigration
    {
        public const string OldFileName = "minigameskip.pummelparty.cfg";
        public const string Section = "EndMinigame";

        /// <summary>Values from the old config; null = not found.</summary>
        public sealed class OldValues
        {
            public string Key;
            public bool? PauseMenuForAll;
        }

        /// <summary>Needed? Only while the host-tools config does not have the section yet.</summary>
        public static bool Needed(string newConfigText, bool oldFileExists) =>
            oldFileExists && (newConfigText == null || newConfigText.IndexOf("[" + Section + "]", StringComparison.Ordinal) < 0);

        public static OldValues Read(string oldConfigText)
        {
            var result = new OldValues();
            if (string.IsNullOrEmpty(oldConfigText))
                return result;
            bool inSection = false;
            foreach (string raw in oldConfigText.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                    continue;
                if (line.StartsWith("["))
                {
                    inSection = line == "[Bedienung]";
                    continue;
                }
                int eq = line.IndexOf('=');
                if (!inSection || eq <= 0)
                    continue;
                string name = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                if (name == "Taste")
                    result.Key = MapKey(value);
                else if (name == "PausemenueKnopfFuerAlle" && bool.TryParse(value, out bool b))
                    result.PauseMenuForAll = b;
            }
            return result;
        }

        /// <summary>F9 was the default up to 0.1.0 and is now used by Avatar Skins → F3 (new default).</summary>
        public static string MapKey(string value) =>
            string.Equals(value, "F9", StringComparison.OrdinalIgnoreCase) ? "F3" : value;
    }
}
