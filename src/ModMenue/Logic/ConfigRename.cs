using System;
using System.Collections.Generic;
using System.Text;

namespace ModMenue.Logic
{
    /// <summary>
    /// Renames config sections and keys in the text of a BepInEx .cfg file (German names up to 0.1.0 → English names).
    /// Values and comments stay; BepInEx rewrites the descriptions on the next save. No Unity, testable.
    /// </summary>
    public static class ConfigRename
    {
        public sealed class Section
        {
            public readonly string Old, New;
            public readonly Dictionary<string, string> Keys;

            public Section(string oldName, string newName, params string[] keyPairs)
            {
                Old = oldName;
                New = newName;
                Keys = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i + 1 < keyPairs.Length; i += 2)
                    Keys[keyPairs[i]] = keyPairs[i + 1];
            }
        }

        /// <summary>
        /// Returns the renamed text, or null if nothing had to change.
        /// A section is only renamed while the new section does not exist yet (so it runs once).
        /// </summary>
        public static string Apply(string text, IList<Section> sections)
        {
            if (string.IsNullOrEmpty(text))
                return null;
            var existing = new HashSet<string>(StringComparer.Ordinal);
            foreach (string raw in text.Split('\n'))
            {
                string t = raw.Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                    existing.Add(t.Substring(1, t.Length - 2));
            }

            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            var sb = new StringBuilder(text.Length);
            Section current = null;
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string t = line.Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    string name = t.Substring(1, t.Length - 2);
                    current = null;
                    foreach (Section s in sections)
                    {
                        if (s.Old == name && !existing.Contains(s.New))
                        {
                            current = s;
                            line = "[" + s.New + "]";
                            changed = true;
                            break;
                        }
                    }
                }
                else if (current != null && t.Length > 0 && !t.StartsWith("#"))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                    {
                        string key = line.Substring(0, eq).Trim();
                        if (current.Keys.TryGetValue(key, out string newKey))
                        {
                            line = newKey + " " + line.Substring(eq).TrimStart();
                            changed = true;
                        }
                    }
                }
                sb.Append(line);
                if (i < lines.Length - 1)
                    sb.Append(newline);
            }
            return changed ? sb.ToString() : null;
        }
    }
}
