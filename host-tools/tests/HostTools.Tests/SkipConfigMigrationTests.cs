using HostTools;
using Xunit;

public class SkipConfigMigrationTests
{
    private const string Old = "## Settings file was created by plugin Minigame Skip (Pummel Party) v0.1.1\r\n\r\n[Bedienung]\r\n\r\n## Öffnet ...\r\n# Setting type: KeyboardShortcut\r\n# Default value: F3\r\nTaste = F7 + LeftControl\r\n\r\n## Knopf\r\nPausemenueKnopfFuerAlle = false\r\n";

    [Fact]
    public void Reads_key_and_button_from_section_Bedienung()
    {
        var v = SkipConfigMigration.Read(Old);
        Assert.Equal("F7 + LeftControl", v.Key);
        Assert.False(v.PauseMenuForAll);
    }

    [Fact]
    public void Old_default_F9_becomes_F3()
    {
        Assert.Equal("F3", SkipConfigMigration.Read("[Bedienung]\nTaste = F9\n").Key);
        Assert.Equal("F3", SkipConfigMigration.MapKey("f9"));
        Assert.Equal("F10", SkipConfigMigration.MapKey("F10"));
    }

    [Fact]
    public void Ignores_other_sections_and_empty_file()
    {
        var v = SkipConfigMigration.Read("[Anderes]\nTaste = F1\n");
        Assert.Null(v.Key);
        Assert.Null(v.PauseMenuForAll);
        Assert.Null(SkipConfigMigration.Read(null).Key);
    }

    [Fact]
    public void Takes_over_only_once()
    {
        Assert.True(SkipConfigMigration.Needed(null, oldFileExists: true));
        Assert.True(SkipConfigMigration.Needed("[Speichern]\nTaste = \n", true));
        Assert.False(SkipConfigMigration.Needed("[EndMinigame]\nKey = F3\n", true));
        Assert.False(SkipConfigMigration.Needed(null, oldFileExists: false));
    }
}
