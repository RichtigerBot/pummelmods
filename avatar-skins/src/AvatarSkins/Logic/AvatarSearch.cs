using System;
using System.Collections.Generic;
using System.Linq;

namespace AvatarSkins
{
    /// <summary>Task 026: search and favourites of the avatar list.</summary>
    public static class AvatarSearch
    {
        // not allowed in Windows file names, so no avatar name can contain it
        private const char Separator = '|';

        /// <summary>Favourite files from the config value ("a.vrm|b.glb").</summary>
        public static List<string> Favourites(string config) =>
            (config ?? "").Split(Separator).Select(f => f.Trim()).Where(f => f.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        public static bool IsFavourite(List<string> favourites, string file) =>
            !string.IsNullOrEmpty(file) && favourites.Contains(file, StringComparer.OrdinalIgnoreCase);

        /// <summary>New config value after a click on the star of this file. Favourites whose file is missing are kept.</summary>
        public static string Toggle(string config, string file)
        {
            var favs = Favourites(config);
            if (string.IsNullOrWhiteSpace(file))
                return string.Join("|", favs);
            if (favs.RemoveAll(f => string.Equals(f, file, StringComparison.OrdinalIgnoreCase)) == 0)
                favs.Add(file);
            return string.Join("|", favs);
        }

        /// <summary>Every word of the query is somewhere in the name (any case); an empty query matches all.</summary>
        public static bool Matches(string name, string query)
        {
            foreach (string word in (query ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if ((name ?? "").IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            return true;
        }

        /// <summary>Rows to show: matching files, favourites first, otherwise in the given order.</summary>
        public static List<string> Rows(List<string> files, string query, List<string> favourites, Func<string, string> nameOf)
        {
            var hits = files.Where(f => Matches(nameOf(f), query)).ToList();
            return hits.Where(f => IsFavourite(favourites, f)).Concat(hits.Where(f => !IsFavourite(favourites, f))).ToList();
        }

        /// <summary>Query after a typed character: backspace deletes, other control characters do nothing.</summary>
        public static string Type(string query, char c)
        {
            query = query ?? "";
            if (c == '\b')
                return query.Length > 0 ? query.Substring(0, query.Length - 1) : query;
            return char.IsControl(c) || query.Length >= 40 ? query : query + c;
        }
    }
}
