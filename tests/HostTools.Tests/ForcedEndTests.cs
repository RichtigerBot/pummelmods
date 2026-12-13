using HostTools;
using Xunit;

// Static state: do not run in parallel with other classes.
[Collection("ForcedEnd")]
public class ForcedEndTests
{
    public ForcedEndTests() => ForcedEnd.Reset();

    [Fact]
    public void Inactive_without_end()
    {
        Assert.False(ForcedEnd.Active);
        Assert.Null(ForcedEnd.Mode);
        Assert.False(ForcedEnd.TakeNoScore());
    }

    [Fact]
    public void Hotkey_current_standings()
    {
        ForcedEnd.Request(SkipMode.Intermediate);
        ForcedEnd.Begin(isHost: true, minigameName: "Bullet Dodge");
        Assert.True(ForcedEnd.Active);
        Assert.Equal(ForcedEnd.ModeIntermediate, ForcedEnd.Mode);
        Assert.Equal(ForcedEnd.SourceHotkey, ForcedEnd.Source);
        Assert.Equal("Bullet Dodge", ForcedEnd.MinigameName);
        Assert.False(ForcedEnd.TakeNoScore());
    }

    [Fact]
    public void Hotkey_no_scoring_once()
    {
        ForcedEnd.Request(SkipMode.NoScore);
        ForcedEnd.Begin(true, "X");
        Assert.Equal(ForcedEnd.ModeNoScore, ForcedEnd.Mode);
        Assert.True(ForcedEnd.TakeNoScore());
        Assert.False(ForcedEnd.TakeNoScore());
    }

    [Fact]
    public void Pause_menu_on_host()
    {
        ForcedEnd.Begin(true, "X");
        Assert.Equal(ForcedEnd.SourcePauseMenu, ForcedEnd.Source);
        Assert.Equal(ForcedEnd.ModeIntermediate, ForcedEnd.Mode);
    }

    [Fact]
    public void Client_with_mod_does_not_know_scoring()
    {
        ForcedEnd.Begin(false, "X");
        Assert.Equal(ForcedEnd.SourceHost, ForcedEnd.Source);
        Assert.Equal(ForcedEnd.ModeUnknown, ForcedEnd.Mode);
    }

    [Fact]
    public void Double_call_counts_once()
    {
        int before = ForcedEnd.Count;
        ForcedEnd.Request(SkipMode.NoScore);
        ForcedEnd.Begin(true, "X");
        ForcedEnd.Begin(true, "Y");
        Assert.Equal(before + 1, ForcedEnd.Count);
        Assert.Equal("X", ForcedEnd.MinigameName);
        Assert.Equal(ForcedEnd.ModeNoScore, ForcedEnd.Mode);
    }

    [Fact]
    public void Reset_on_next_minigame()
    {
        ForcedEnd.Request(SkipMode.NoScore);
        ForcedEnd.Begin(true, "X");
        ForcedEnd.Reset();
        Assert.False(ForcedEnd.Active);
        Assert.Null(ForcedEnd.Mode);
        Assert.Null(ForcedEnd.MinigameName);
        Assert.False(ForcedEnd.TakeNoScore());
    }

    [Fact]
    public void Request_without_end_expires_on_reset()
    {
        ForcedEnd.Request(SkipMode.NoScore);
        ForcedEnd.Reset();
        ForcedEnd.Begin(true, "X");
        Assert.Equal(ForcedEnd.SourcePauseMenu, ForcedEnd.Source);
    }
}
