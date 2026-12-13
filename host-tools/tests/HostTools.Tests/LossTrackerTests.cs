using System.Collections.Generic;
using HostTools;
using Xunit;

public class LossTrackerTests
{
    private static List<KeyValuePair<int, int>> R(params (int key, int place)[] p)
    {
        var l = new List<KeyValuePair<int, int>>();
        foreach (var (k, v) in p) l.Add(new KeyValuePair<int, int>(k, v));
        return l;
    }

    // 4 players: 1 wins, 4 is always last, 3 second to last
    private static List<KeyValuePair<int, int>> Normal() => R((1, 0), (2, 1), (3, 2), (4, 3));

    [Theory]
    [InlineData(3, 4, true)]
    [InlineData(2, 4, true)]
    [InlineData(1, 4, false)]
    [InlineData(1, 2, true)]   // 2 participants: only the last
    [InlineData(0, 2, false)]
    [InlineData(2, 3, true)]
    [InlineData(1, 3, true)]
    [InlineData(0, 3, false)]
    public void Bad_placement(int placement, int n, bool bad)
    {
        Assert.Equal(bad, new LossTracker(new ConsolationSettings()).IsBadPlacement(placement, n));
    }

    [Fact]
    public void Tie_on_place_2_of_4_is_not_bad()
    {
        // places 0,1,1,3: players on place 1 (shared) do not count as bottom
        var t = new LossTracker(new ConsolationSettings());
        Assert.False(t.IsBadPlacement(1, 4));
        Assert.True(t.IsBadPlacement(3, 4));
    }

    [Fact]
    public void Three_times_bottom_in_five_is_eligible()
    {
        var t = new LossTracker(new ConsolationSettings());
        t.Record(Normal());
        t.Record(Normal());
        Assert.False(t.IsEligible(4));
        t.Record(Normal());
        Assert.True(t.IsEligible(4));
        Assert.True(t.IsEligible(3));
        Assert.False(t.IsEligible(2));
        Assert.False(t.IsEligible(1));
        Assert.Equal(3, t.BadCount(4));
    }

    [Fact]
    public void Window_forgets_old_results()
    {
        var t = new LossTracker(new ConsolationSettings());
        for (int i = 0; i < 3; i++) t.Record(Normal());           // 4 three times at the bottom
        for (int i = 0; i < 3; i++) t.Record(R((4, 0), (1, 1), (2, 2), (3, 3))); // 4 wins three times
        Assert.Equal(5, t.Played(4));
        Assert.Equal(2, t.BadCount(4));
        Assert.False(t.IsEligible(4));
    }

    [Fact]
    public void All_equal_does_not_count()
    {
        var t = new LossTracker(new ConsolationSettings());
        Assert.False(t.Record(R((1, 0), (2, 0), (3, 0), (4, 0))));
        Assert.Equal(0, t.Played(1));
    }

    [Fact]
    public void Single_participant_does_not_count()
    {
        Assert.False(new LossTracker(new ConsolationSettings()).Record(R((1, 0))));
    }

    [Fact]
    public void Cooldown_after_giving()
    {
        var t = new LossTracker(new ConsolationSettings { Cooldown = 2 });
        for (int i = 0; i < 3; i++) t.Record(Normal());
        Assert.True(t.IsEligible(4));
        t.MarkGiven(4);
        Assert.False(t.IsEligible(4));
        t.Record(Normal());
        Assert.Equal(1, t.CooldownLeft(4));
        Assert.False(t.IsEligible(4));
        t.Record(Normal());
        Assert.Equal(0, t.CooldownLeft(4));
        Assert.True(t.IsEligible(4));
    }

    [Fact]
    public void Unscored_minigame_does_not_shorten_cooldown()
    {
        var t = new LossTracker(new ConsolationSettings { Cooldown = 1 });
        for (int i = 0; i < 3; i++) t.Record(Normal());
        t.MarkGiven(4);
        t.Record(R((1, 0), (2, 0), (3, 0), (4, 0)));
        Assert.Equal(1, t.CooldownLeft(4));
    }

    [Fact]
    public void Reset_on_new_match()
    {
        var t = new LossTracker(new ConsolationSettings());
        for (int i = 0; i < 3; i++) t.Record(Normal());
        t.MarkGiven(4);
        t.Reset();
        Assert.Equal(0, t.BadCount(4));
        Assert.Equal(0, t.CooldownLeft(4));
    }

    [Fact]
    public void MinBad_0_disables()
    {
        var t = new LossTracker(new ConsolationSettings { MinBadResults = 0 });
        t.Record(Normal());
        Assert.False(t.IsEligible(4));
    }

    [Fact]
    public void New_player_mid_match()
    {
        var t = new LossTracker(new ConsolationSettings());
        t.Record(Normal());
        t.Record(R((1, 0), (2, 1), (3, 2), (4, 3), (5, 4)));
        Assert.Equal(1, t.Played(5));
        Assert.Equal(2, t.Played(1));
    }
}
