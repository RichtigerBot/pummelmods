using System.Linq;
using HostTools;
using HostTools.Logic;
using Xunit;

public class GiveMenuTests
{
    // 6 columns, 3 rows visible
    private static GiveMenu Menu(int items = 20, params int[] players)
    {
        var m = new GiveMenu(6, 100f, 300f);
        m.SetPlayers(players.Length > 0 ? players : new[] { 10, 11, 12 });
        m.SetItems(items, 0);
        return m;
    }

    [Fact]
    public void Players_can_be_ticked_individually_all_and_none()
    {
        GiveMenu m = Menu();
        Assert.Empty(m.Selected);
        m.TogglePlayer(0);
        m.TogglePlayer(2);
        Assert.Equal(new[] { 10, 12 }, m.Selected.OrderBy(i => i));
        m.TogglePlayer(0);
        Assert.False(m.IsSelected(10));
        m.All();
        Assert.Equal(3, m.Selected.Count);
        m.None();
        Assert.Empty(m.Selected);
        m.TogglePlayer(3); // outside
        Assert.Empty(m.Selected);
    }

    [Fact]
    public void Ticks_stay_for_remaining_players_only()
    {
        GiveMenu m = Menu();
        m.All();
        m.Move(0, 1);
        m.Move(0, 1);
        m.SetPlayers(new[] { 11 });
        Assert.Equal(new[] { 11 }, m.Selected);
        Assert.Equal(0, m.PlayerRow);
    }

    [Fact]
    public void Arrows_go_from_players_to_items_and_back()
    {
        GiveMenu m = Menu();
        m.Move(0, 1);
        Assert.Equal(1, m.PlayerRow);
        m.Move(1, 0);
        Assert.Equal(GiveArea.Items, m.Area);
        Assert.Equal(0, m.Item); // entering does not move the choice
        m.Move(1, 0);
        Assert.Equal(1, m.Item);
        m.Move(-1, 0);
        m.Move(-1, 0);
        Assert.Equal(GiveArea.Players, m.Area);
        Assert.Equal(0, m.Item);
    }

    [Fact]
    public void Grid_stays_inside_and_handles_the_short_last_row()
    {
        GiveMenu m = Menu(20); // last row: 18, 19
        m.ClickItem(17);
        m.Move(1, 0);
        Assert.Equal(17, m.Item); // no jump to the next row
        m.Move(0, 1);
        Assert.Equal(19, m.Item);
        m.Move(0, 1);
        m.Move(1, 0);
        Assert.Equal(19, m.Item);
        m.Move(0, -1);
        Assert.Equal(13, m.Item);
        m.ClickItem(2);
        m.Move(0, -1);
        Assert.Equal(2, m.Item);
    }

    [Fact]
    public void Grid_scrolls_to_the_choice()
    {
        GiveMenu m = Menu(20); // 4 rows, 3 visible
        Assert.Equal(100f, m.MaxScroll);
        m.ClickItem(19);
        Assert.Equal(100f, m.Scroll);
        m.ScrollBy(-500f);
        Assert.Equal(0f, m.Scroll);
        m.ScrollBy(500f);
        Assert.Equal(100f, m.Scroll);
        m.ClickItem(0);
        Assert.Equal(0f, m.Scroll);
        m.ScrollBy(100f);
        m.SetItems(6, 0); // fewer items: nothing left to scroll
        Assert.Equal(0f, m.Scroll);
    }

    [Fact]
    public void Without_items_the_focus_stays_with_the_players()
    {
        GiveMenu m = Menu(0);
        Assert.Equal(-1, m.Item);
        m.Move(1, 0);
        m.SwitchArea();
        Assert.Equal(GiveArea.Players, m.Area);
    }

    [Fact]
    public void Amount_stays_in_range()
    {
        GiveMenu m = Menu();
        foreach (var (tile, start, min, max) in new[] { (0, 10, 5, 100), (1, 1, 1, 3), (2, 1, 1, 5) })
        {
            m.ClickItem(tile);
            Assert.Equal(start, m.Amount);
            for (int i = 0; i < 30; i++)
                m.ChangeAmount(-1);
            Assert.Equal(min, m.Amount);
            for (int i = 0; i < 30; i++)
                m.ChangeAmount(1);
            Assert.Equal(max, m.Amount);
        }
    }

    [Fact]
    public void Amount_is_kept_per_kind()
    {
        GiveMenu m = Menu();
        Assert.Equal(GiftKind.Keys, m.Kind);
        m.ChangeAmount(1);
        Assert.Equal(15, m.Amount); // steps of 5
        m.ClickItem(1);
        Assert.Equal(GiftKind.Trophies, m.Kind);
        m.ChangeAmount(1);
        m.ClickItem(5);
        Assert.Equal(GiftKind.Item, m.Kind);
        m.ChangeAmount(3);
        m.ClickItem(9);
        Assert.Equal(4, m.Amount); // all items share one amount
        m.ClickItem(0);
        Assert.Equal(15, m.Amount);
        m.ClickItem(1);
        Assert.Equal(2, m.Amount);
    }

    [Theory]
    [InlineData(112f)]
    [InlineData(90f)]
    public void Name_is_above_the_icon_without_overlap(float height)
    {
        var t = new TileLayout(height, true);
        Assert.True(t.NameY + t.NameH / 2f <= height / 2f);
        Assert.True(t.NameY - t.NameH / 2f > t.IconY + t.IconH / 2f);
        Assert.True(t.IconY - t.IconH / 2f >= -height / 2f);
        Assert.True(t.IconH > 0f);
        var nameOnly = new TileLayout(height, false);
        Assert.Equal(0f, nameOnly.NameY);
    }

    [Fact]
    public void Held_key_repeats_after_a_pause()
    {
        var r = new KeyRepeat();
        Assert.Equal(1, r.Step(1, 0f));
        Assert.Equal(0, r.Step(1, 0.2f));
        Assert.Equal(1, r.Step(1, 0.36f));
        Assert.Equal(0, r.Step(1, 0.4f));
        Assert.Equal(-1, r.Step(-1, 0.41f));
        Assert.Equal(0, r.Step(0, 0.42f));
        Assert.Equal(1, r.Step(1, 0.43f));
    }

    [Fact]
    public void Cursor_is_restored_as_it_was()
    {
        var before = new CursorSnapshot { Visible = false, Lock = 2 };
        CursorSnapshot after = CursorSnapshot.AfterClose(before, false, false);
        Assert.False(after.Visible);
        Assert.Equal(2, after.Lock);
    }

    [Theory]
    [InlineData(false, false, true, false, false)]  // game captured the mouse meanwhile
    [InlineData(true, false, false, false, true)]   // capture ended meanwhile
    [InlineData(false, true, false, false, true)]   // controller → mouse
    [InlineData(false, false, false, true, false)]  // mouse → controller
    public void Cursor_follows_the_game_if_it_changed(bool capBefore, bool padBefore, bool capNow, bool padNow, bool visible)
    {
        bool hiddenBefore = capBefore || padBefore;
        var before = new CursorSnapshot { Captured = capBefore, Controller = padBefore, Visible = !hiddenBefore, Lock = hiddenBefore ? 1 : 0 };
        CursorSnapshot after = CursorSnapshot.AfterClose(before, capNow, padNow);
        Assert.Equal(visible, after.Visible);
        Assert.Equal(visible ? 0 : 1, after.Lock);
    }

    [Fact]
    public void Border_is_hollow_and_stretchable()
    {
        var b = new BorderArt(2.5f, 4);
        int Alpha(int x, int y) => b.Rgba[(y * b.Size + x) * 4 + 3];
        int m = b.Size / 2;
        Assert.Equal(0, Alpha(m, m));
        Assert.Equal(0, Alpha(0, 0));
        Assert.Equal(255, Alpha(6, m));
        Assert.Equal(Alpha(6, m), Alpha(b.Size - 7, m));
        Assert.Equal(Alpha(m, 6), Alpha(m, b.Size - 7));
        Assert.True(b.Border * 2 < b.Size);
    }
}
