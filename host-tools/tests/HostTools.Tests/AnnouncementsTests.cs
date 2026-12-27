using HostTools;
using Xunit;

public class AnnouncementsTests
{
    [Fact]
    public void Consolation_announcement()
    {
        Assert.Equal("Trost-Item für Anna: HealthKit (3× hinten in den letzten 5 Minigames).",
            Announcements.Consolation("Anna", "HealthKit", 3, 5, false));
    }

    [Fact]
    public void Format_with_sender_and_escape()
    {
        string s = Announcements.Format("Hello <b>World</b>", "FFFFFFFF");
        Assert.StartsWith("<b><color=#FFFFFFFF>Host Tools:</color></b> ", s);
        Assert.DoesNotContain("<b>World", s);
    }

    [Fact]
    public void Announcements_in_english()
    {
        Assert.Equal("Consolation item for Anna: HealthKit (3× near the bottom in the last 5 minigames).",
            Announcements.Consolation("Anna", "HealthKit", 3, 5, true));
        Assert.Equal("Active house rules: consolation items (for whoever was near the bottom 3× in the last 5 minigames).",
            Announcements.RulesActive(Announcements.ConsolationRule(5, 3, true), true));
        Assert.Equal("Aktive Hausregeln: Trost-Items (wer in den letzten 5 Minigames 3× hinten lag, bekommt eins).",
            Announcements.RulesActive(Announcements.ConsolationRule(5, 3, false), false));
    }

    [Theory]
    [InlineData("en", "de", true)]
    [InlineData("de", "en", false)]
    [InlineData(null, "de", false)]
    [InlineData(null, "de-DE", false)]
    [InlineData(null, "en-US", true)]
    [InlineData(null, "fr", true)]
    [InlineData(null, null, true)]
    public void Language_follows_the_menu_then_the_game(string menu, string game, bool english) =>
        Assert.Equal(english, Language.IsEnglish(menu, game));
}
