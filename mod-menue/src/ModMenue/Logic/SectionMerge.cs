using System;
using System.Collections.Generic;

namespace ModMenue.Logic
{
    /// <summary>
    /// Tidies the sections of a page: merges sections with the same name (the first position wins) and
    /// leaves out the heading when the page has only one section (the page title already says it all).
    /// </summary>
    public static class SectionMerge
    {
        /// <param name="headerTitle">Title if the row is a heading, otherwise null.</param>
        public static List<T> Apply<T>(IList<T> rows, Func<T, string> headerTitle)
        {
            var order = new List<string>();                 // null = rows before the first heading
            var blocks = new Dictionary<string, (T Header, List<T> Rows)>(StringComparer.OrdinalIgnoreCase);
            var loose = new List<T>();
            string current = null;
            foreach (T row in rows)
            {
                string title = headerTitle(row);
                if (title != null)
                {
                    current = title.Trim();
                    if (!blocks.ContainsKey(current))
                    {
                        blocks[current] = (row, new List<T>());
                        order.Add(current);
                    }
                    continue;
                }
                if (current == null)
                    loose.Add(row);
                else
                    blocks[current].Rows.Add(row);
            }

            var result = new List<T>(loose);
            bool showHeaders = order.Count > 1 || (order.Count == 1 && loose.Count > 0);
            foreach (string key in order)
            {
                var b = blocks[key];
                if (b.Rows.Count == 0)
                    continue;
                if (showHeaders)
                    result.Add(b.Header);
                result.AddRange(b.Rows);
            }
            return result;
        }
    }
}
