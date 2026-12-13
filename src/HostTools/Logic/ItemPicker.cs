using System;
using System.Collections.Generic;
using System.Linq;

namespace HostTools
{
    /// <summary>Picks a random consolation item from the configured list.</summary>
    public static class ItemPicker
    {
        public const int NoItem = 255;

        /// <summary>
        /// Reads a comma-separated list of names and maps them to IDs via <paramref name="resolve"/>
        /// (null = unknown). Duplicates are removed. Unknown names end up in <paramref name="unknown"/>.
        /// </summary>
        public static List<int> ParseList(string list, Func<string, int?> resolve, List<string> unknown = null)
        {
            var ids = new List<int>();
            if (string.IsNullOrWhiteSpace(list))
                return ids;
            foreach (string raw in list.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = raw.Trim();
                if (name.Length == 0)
                    continue;
                int? id = resolve(name);
                if (id.HasValue)
                {
                    if (!ids.Contains(id.Value))
                        ids.Add(id.Value);
                }
                else
                {
                    unknown?.Add(name);
                }
            }
            return ids;
        }

        /// <summary>Random active item from the list, otherwise <see cref="NoItem"/>.</summary>
        public static int Pick(IReadOnlyList<int> candidates, Func<int, bool> isActive, Random rand)
        {
            if (candidates == null)
                return NoItem;
            List<int> active = candidates.Where(isActive).ToList();
            return active.Count == 0 ? NoItem : active[rand.Next(active.Count)];
        }
    }
}
