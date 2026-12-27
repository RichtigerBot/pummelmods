using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace AvatarSkins.Tests
{
    public class MenuTextsTests
    {
        private static string Source([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here), "..", "..", "src", "AvatarSkins");

        /// <summary>Config keys in the source: B("Key", …) and ConfigMigrator.Bind(cfg, section, "Key", …).</summary>
        private static HashSet<string> BoundKeys()
        {
            var found = new HashSet<string>();
            foreach (string file in Directory.GetFiles(Source(), "*.cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\\b(?:B|Bind)\\((?:\\w+,\\s*[\\w.\"]+,\\s*)?\"(\\w+)\","))
                    found.Add(m.Groups[1].Value);
            return found;
        }

        [Fact]
        public void Every_config_entry_has_a_menu_text_or_is_hidden()
        {
            var known = new HashSet<string>(MenuTexts.Known.Select(k => k.Split('/')[1])) { "RadialFavourites", "Shared", "Skip" };
            var bound = BoundKeys();
            Assert.Empty(bound.Except(known));
            Assert.Empty(known.Except(bound));
        }

        [Fact]
        public void Tags_name_section_and_label_in_both_languages()
        {
            var tags = MenuTexts.Tags("Sync", "EmotesInMinigames").Cast<string>().ToList();
            Assert.Contains("ModMenu.Section.de=Als Host", tags);
            Assert.Contains("ModMenu.Section.en=As host", tags);
            Assert.Contains("ModMenu.Label.de=Emotes in Minigames", tags);
            Assert.Contains(tags, t => t.StartsWith("ModMenu.Detail.de="));
        }

        [Fact]
        public void Internal_values_are_hidden_and_unknown_ones_untouched()
        {
            Assert.Equal(new object[] { "ModMenu.Hide" }, MenuTexts.Tags("Sync", "Shared"));
            Assert.Empty(MenuTexts.Tags("Other", "Thing"));
        }

        [Fact]
        public void Own_section_of_the_actions_matches_the_config_section()
        {
            Assert.Contains("ModMenu.Section.de=" + Loc.German["Your avatar"], MenuTexts.Tags("Avatars", "Scale"));
            Assert.Contains("ModMenu.Section.en=Your avatar", MenuTexts.Tags("Avatars", "Scale"));
        }
    }
}
