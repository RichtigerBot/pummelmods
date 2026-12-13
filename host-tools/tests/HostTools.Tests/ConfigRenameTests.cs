using System.Collections.Generic;
using HostTools;
using Xunit;

public class ConfigRenameTests
{
    private static readonly List<ConfigRename.Section> Map = new List<ConfigRename.Section>
    {
        new ConfigRename.Section("Speichern", "Saving", "Taste", "Key", "Kopie", "Backup"),
        new ConfigRename.Section("Umschauen", "LookAround", "Aktiv", "Enabled", "Taste", "Key"),
    };

    [Fact]
    public void Renames_sections_and_keys_keeps_values_and_comments()
    {
        string old = "## Settings file\r\n\r\n[Speichern]\r\n\r\n## Speichern-Taste\r\n# Default value: \r\nTaste = F5\r\n\r\nKopie = false\r\nUnbekannt = 1\r\n\r\n[Umschauen]\r\nAktiv = true\r\n";
        string result = ConfigRename.Apply(old, Map);
        Assert.Equal("## Settings file\r\n\r\n[Saving]\r\n\r\n## Speichern-Taste\r\n# Default value: \r\nKey = F5\r\n\r\nBackup = false\r\nUnbekannt = 1\r\n\r\n[LookAround]\r\nEnabled = true\r\n", result);
    }

    [Fact]
    public void Same_key_name_in_other_section_only_renamed_by_its_section()
    {
        string result = ConfigRename.Apply("[Andere]\nTaste = F1\n[Speichern]\nTaste = F5\n", Map);
        Assert.Equal("[Andere]\nTaste = F1\n[Saving]\nKey = F5\n", result);
    }

    [Fact]
    public void Runs_only_once_and_not_on_new_files()
    {
        Assert.Null(ConfigRename.Apply("[Saving]\nKey = F5\n", Map));
        Assert.Null(ConfigRename.Apply(null, Map));
        // new section already there (e.g. old file copied back): leave the old one alone
        Assert.Null(ConfigRename.Apply("[Saving]\nKey = F6\n[Speichern]\nTaste = F5\n", Map));
    }
}
