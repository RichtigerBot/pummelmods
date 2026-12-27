using System;

namespace HostTools
{
    /// <summary>Language of all texts in the game: that of the mod menu, without the menu that of the game (German, otherwise English).</summary>
    public static class Language
    {
        /// <param name="menu">"de"/"en" from the mod menu, null without it.</param>
        /// <param name="game">Language code of the game, e.g. "de" or "en-US"; may be null.</param>
        public static bool IsEnglish(string menu, string game)
        {
            string code = string.IsNullOrEmpty(menu) ? game : menu;
            return code == null || !code.StartsWith("de", StringComparison.OrdinalIgnoreCase);
        }
    }
}
