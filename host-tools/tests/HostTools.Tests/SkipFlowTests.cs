using HostTools;
using Xunit;

public class SkipFlowTests
{
    [Fact]
    public void Hotkey_as_host_opens_choice()
    {
        var f = new SkipFlow();
        f.PressHotkey(isHost: true, canSkip: true, now: 0);
        Assert.True(f.IsChoosing);
        Assert.Null(f.Hint);
    }

    [Fact]
    public void Hotkey_as_client_only_shows_hint()
    {
        var f = new SkipFlow();
        f.PressHotkey(isHost: false, canSkip: true, now: 0);
        Assert.False(f.IsChoosing);
        Assert.Equal(SkipHint.NotHost, f.Hint);
    }

    [Fact]
    public void Hotkey_without_running_minigame_shows_hint()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, false, 0);
        Assert.False(f.IsChoosing);
        Assert.Equal(SkipHint.NotRunning, f.Hint);
    }

    [Fact]
    public void Hotkey_twice_cancels()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        f.PressHotkey(true, true, 1);
        Assert.False(f.IsChoosing);
        Assert.Equal(SkipHint.Cancelled, f.Hint);
    }

    [Theory]
    [InlineData(SkipMode.Intermediate)]
    [InlineData(SkipMode.NoScore)]
    public void Choice_returns_scoring_and_closes(SkipMode mode)
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        Assert.Equal(mode, f.Choose(mode, true, true, 1));
        Assert.False(f.IsChoosing);
        Assert.Null(f.Choose(mode, true, true, 2)); // not a second time
    }

    [Fact]
    public void Choice_without_open_menu_does_nothing()
    {
        Assert.Null(new SkipFlow().Choose(SkipMode.Intermediate, true, true, 0));
    }

    [Fact]
    public void Choice_after_minigame_end_does_nothing()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        Assert.Null(f.Choose(SkipMode.Intermediate, true, false, 1));
        Assert.Equal(SkipHint.NotRunning, f.Hint);
    }

    [Fact]
    public void Tick_closes_on_minigame_end()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        f.Tick(true, false, 1);
        Assert.False(f.IsChoosing);
    }

    [Fact]
    public void Tick_closes_after_timeout()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        f.Tick(true, true, SkipFlow.ChoiceTimeoutSeconds - 1);
        Assert.True(f.IsChoosing);
        f.Tick(true, true, SkipFlow.ChoiceTimeoutSeconds + 1);
        Assert.False(f.IsChoosing);
    }

    [Fact]
    public void Hint_disappears_after_timeout()
    {
        var f = new SkipFlow();
        f.PressHotkey(false, true, 0);
        f.Tick(false, true, SkipFlow.HintSeconds - 0.1f);
        Assert.NotNull(f.Hint);
        f.Tick(false, true, SkipFlow.HintSeconds);
        Assert.Null(f.Hint);
    }

    [Fact]
    public void Cancel_closes()
    {
        var f = new SkipFlow();
        f.PressHotkey(true, true, 0);
        f.Cancel(1);
        Assert.False(f.IsChoosing);
    }

    [Theory]
    [InlineData(SkipHint.NotHost, "Nur der Host kann ein Minigame beenden.", "Only the host can end a minigame.")]
    [InlineData(SkipHint.NotRunning, "Gerade läuft kein Minigame, das sich beenden lässt.", "No minigame is running that could be ended.")]
    [InlineData(SkipHint.Cancelled, "Abgebrochen.", "Cancelled.")]
    public void Hint_text_in_both_languages(SkipHint hint, string de, string en)
    {
        Assert.Equal(de, SkipFlow.Text(hint, false));
        Assert.Equal(en, SkipFlow.Text(hint, true));
    }
}
