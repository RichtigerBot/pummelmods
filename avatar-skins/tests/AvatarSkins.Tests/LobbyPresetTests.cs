using AvatarSkins;
using Xunit;

public class LobbyPresetTests
{
    [Fact]
    public void First_preset_once_per_lobby_for_the_own_slot()
    {
        var p = new LobbyPreset();
        Assert.False(p.ShouldApply(7, -1, true, false));  // no own slot yet
        Assert.False(p.ShouldApply(7, 0, false, false));  // slot filled before the lobby window is shown (host)
        Assert.False(p.ShouldApply(7, 0, true, true));    // loading a save game
        Assert.True(p.ShouldApply(7, 0, true, false));    // filled earlier, still applied
        Assert.False(p.ShouldApply(7, 0, true, false));   // later frames: manual changes stay
        Assert.False(p.ShouldApply(7, 3, true, false));   // other slot in the same lobby
        Assert.True(p.ShouldApply(-8, 0, true, false));   // next lobby (instance IDs may be negative)
    }

    [Fact]
    public void Taken_colour_keeps_the_colour_from_joining()
    {
        Assert.Equal(3, LobbyPreset.Color(3, 5, preferredTaken: false));
        Assert.Equal(5, LobbyPreset.Color(3, 5, preferredTaken: true));
        Assert.Equal(3, LobbyPreset.Color(3, 3, preferredTaken: true)); // taken by yourself
    }
}
