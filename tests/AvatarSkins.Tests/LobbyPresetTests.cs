using AvatarSkins;
using Xunit;

public class LobbyPresetTests
{
    [Fact]
    public void First_preset_once_per_lobby_for_the_own_slot()
    {
        var p = new LobbyPreset();
        Assert.False(p.ShouldApply(7, false, true, own: false, 0, false, false, false));  // someone else's slot
        Assert.False(p.ShouldApply(7, false, true, true, 1, false, false, false));        // second local player
        Assert.False(p.ShouldApply(7, false, true, true, 0, true, false, false));         // bot
        Assert.False(p.ShouldApply(7, false, true, true, 0, false, true, false));         // loading a save game
        Assert.False(p.ShouldApply(7, true, true, true, 0, false, false, false));         // already filled: just an update
        Assert.False(p.ShouldApply(0, false, true, true, 0, false, false, false));        // no lobby
        Assert.True(p.ShouldApply(7, false, true, true, 0, false, false, false));
        Assert.False(p.ShouldApply(7, false, true, true, 0, false, false, false));        // back from a match: not again
        Assert.True(p.ShouldApply(8, false, true, true, 0, false, false, false));         // next lobby
    }

    [Fact]
    public void Taken_colour_keeps_the_colour_from_joining()
    {
        Assert.Equal(3, LobbyPreset.Color(3, 5, preferredTaken: false));
        Assert.Equal(5, LobbyPreset.Color(3, 5, preferredTaken: true));
        Assert.Equal(3, LobbyPreset.Color(3, 3, preferredTaken: true)); // taken by yourself
    }
}
