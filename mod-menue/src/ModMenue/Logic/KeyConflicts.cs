using System;
using System.Collections.Generic;

namespace ModMenue.Logic
{
    /// <summary>Find keys used twice across all mods.</summary>
    public static class KeyConflicts
    {
        /// <summary>
        /// keys: (Id, key as text, display name). Empty keys and "None" do not count.
        /// Result: for every Id with a conflict, the names of the other entries with the same key.
        /// </summary>
        public static Dictionary<string, List<string>> Find(IEnumerable<(string Id, string Key, string Name)> keys)
        {
            var byKey = new Dictionary<string, List<(string Id, string Name)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in keys)
            {
                string norm = Normalize(k.Key);
                if (norm == null)
                    continue;
                if (!byKey.TryGetValue(norm, out var list))
                    byKey[norm] = list = new List<(string, string)>();
                list.Add((k.Id, k.Name));
            }
            var result = new Dictionary<string, List<string>>();
            foreach (var group in byKey.Values)
            {
                if (group.Count < 2)
                    continue;
                foreach (var a in group)
                {
                    var others = new List<string>();
                    foreach (var b in group)
                        if (b.Id != a.Id)
                            others.Add(b.Name);
                    result[a.Id] = others;
                }
            }
            return result;
        }

        /// <summary>
        /// Who already uses this key? Names of all other entries (except selfId) with the same key;
        /// empty if it is free or there is no key.
        /// </summary>
        public static List<string> UsedBy(string key, IEnumerable<(string Id, string Key, string Name)> keys, string selfId)
        {
            var result = new List<string>();
            string norm = Normalize(key);
            if (norm == null)
                return result;
            foreach (var k in keys)
                if (k.Id != selfId && string.Equals(Normalize(k.Key), norm, StringComparison.OrdinalIgnoreCase))
                    result.Add(k.Name);
            return result;
        }

        /// <summary>"LeftControl + F6" and "F6 + LeftControl" count as the same.</summary>
        public static string Normalize(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;
            var parts = new List<string>();
            foreach (string p in key.Split('+'))
            {
                string t = p.Trim();
                if (t.Length > 0)
                    parts.Add(t);
            }
            if (parts.Count == 0 || (parts.Count == 1 && parts[0].Equals("None", StringComparison.OrdinalIgnoreCase)))
                return null;
            parts.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join("+", parts);
        }
    }
}
