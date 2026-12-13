using HostTools;
using Xunit;

public class AnnouncementsTests
{
    [Fact]
    public void Consolation_announcement()
    {
        Assert.Equal("Trost-Item für Anna: HealthKit (3× hinten in den letzten 5 Minigames).",
            Announcements.Consolation("Anna", "HealthKit", 3, 5));
    }

    [Fact]
    public void Format_with_sender_and_escape()
    {
        string s = Announcements.Format("Hello <b>World</b>", "FFFFFFFF");
        Assert.StartsWith("<b><color=#FFFFFFFF>Host Tools:</color></b> ", s);
        Assert.DoesNotContain("<b>World", s);
    }
}
