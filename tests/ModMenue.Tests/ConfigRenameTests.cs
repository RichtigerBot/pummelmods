using ModMenue.Logic;
using Xunit;

namespace ModMenue.Tests
{
    public class ConfigRenameTests
    {
        private static readonly ConfigRename.Section[] Map =
        {
            new ConfigRename.Section("Menü", "Menu", "Taste", "Key", "Sprache", "Language", "Groesse", "Scale"),
        };

        [Fact]
        public void RenamesOldMenuSectionOnce()
        {
            string old = "[Menü]\r\n\r\n## Öffnet und schließt das Mod-Menü.\r\nTaste = F4\r\nSprache = Deutsch\r\nGroesse = 0.8\r\n";
            string renamed = ConfigRename.Apply(old, Map);
            Assert.Equal("[Menu]\r\n\r\n## Öffnet und schließt das Mod-Menü.\r\nKey = F4\r\nLanguage = Deutsch\r\nScale = 0.8\r\n", renamed);
            Assert.Null(ConfigRename.Apply(renamed, Map));
        }
    }
}
