using System.Linq;
using HostTools;
using HostTools.Logic;
using Xunit;

public class ItemGrantsTests
{
    private static ItemGrants.Player P(int id, string name, int? team = null) =>
        new ItemGrants.Player { Id = id, Name = name, Team = team };

    private static ItemGrants.Result R(string name, int wanted, int given) =>
        new ItemGrants.Result { Name = name, Wanted = wanted, Given = given };

    [Fact]
    public void Recipients_are_the_selected_players()
    {
        var players = new[] { P(0, "Anna"), P(1, "Bot 1"), P(2, "Cem") };
        Assert.Equal(new[] { 0, 2 }, ItemGrants.Recipients(players, new[] { 2, 0 }).Select(p => p.Id));
        Assert.Empty(ItemGrants.Recipients(players, new int[0]));
        Assert.Equal(1, ItemGrants.Recipients(players, new[] { 1, 7 }).Single().Id); // 7 has left
    }

    [Fact]
    public void Team_gets_the_item_once_however_many_members_are_selected()
    {
        var players = new[] { P(0, "A", 1), P(1, "B", 2), P(2, "C", 1), P(3, "D", 2) };
        var all = ItemGrants.Recipients(players, new[] { 0, 1, 2, 3 });
        Assert.Equal(new[] { 0, 1 }, all.Select(p => p.Id));
        Assert.Equal(new[] { "A + C", "B + D" }, all.Select(p => p.Name));
        Assert.Equal("C", ItemGrants.Recipients(players, new[] { 2 }).Single().Name);
        Assert.Equal("A", players[0].Name); // input unchanged
    }

    [Fact]
    public void Everyone_means_all_players_or_all_teams()
    {
        var solo = new[] { P(0, "A"), P(1, "B") };
        Assert.True(ItemGrants.IsEveryone(solo, ItemGrants.Recipients(solo, new[] { 0, 1 })));
        Assert.False(ItemGrants.IsEveryone(solo, ItemGrants.Recipients(solo, new[] { 1 })));
        var teams = new[] { P(0, "A", 1), P(1, "B", 2), P(2, "C", 1) };
        Assert.True(ItemGrants.IsEveryone(teams, ItemGrants.Recipients(teams, new[] { 1, 2 })));
        Assert.False(ItemGrants.IsEveryone(teams, ItemGrants.Recipients(teams, new[] { 0, 2 })));
        var one = new[] { P(0, "A") };
        Assert.False(ItemGrants.IsEveryone(one, ItemGrants.Recipients(one, new[] { 0 })));
    }

    [Theory]
    [InlineData(0, 3, 3)]
    [InlineData(253, 3, 2)]
    [InlineData(255, 1, 0)]
    public void Fitting_respects_the_limit(int current, int wanted, int expected) =>
        Assert.Equal(expected, ItemGrants.Fitting(GiftKind.Item, current, wanted));

    [Fact]
    public void Announcement_for_one_player()
    {
        Assert.Equal("Host gibt Anna: Shotgun", ItemGrants.Announcement(new[] { R("Anna", 1, 1) }, GiftKind.Item, "Shotgun", false, false, false));
        Assert.Equal("Host gibt Anna: 3× Shotgun", ItemGrants.Announcement(new[] { R("Anna", 3, 3) }, GiftKind.Item, "Shotgun", false, false, false));
        Assert.Equal("Host gibt Anna (Teamvorrat): Shotgun", ItemGrants.Announcement(new[] { R("Anna", 1, 1) }, GiftKind.Item, "Shotgun", false, true, false));
    }

    [Fact]
    public void Announcement_for_everyone()
    {
        var r = new[] { R("Anna", 2, 2), R("Ben", 2, 2) };
        Assert.Equal("Host gibt allen: 2× Shotgun", ItemGrants.Announcement(r, GiftKind.Item, "Shotgun", true, false, false));
        Assert.Equal("Host gibt allen Teams: 2× Shotgun", ItemGrants.Announcement(r, GiftKind.Item, "Shotgun", true, true, false));
    }

    [Fact]
    public void Announcement_names_only_what_was_given()
    {
        var r = new[] { R("Anna", 2, 2), R("Ben", 2, 1), R("Cem", 2, 0), R("Dana", 2, 2) };
        Assert.Equal("Host gibt Anna, Dana: 2× Shotgun; Ben: Shotgun", ItemGrants.Announcement(r, GiftKind.Item, "Shotgun", true, false, false));
        Assert.Null(ItemGrants.Announcement(new[] { R("Cem", 1, 0) }, GiftKind.Item, "Shotgun", false, false, false));
    }

    [Fact]
    public void Full_inventory_is_reported()
    {
        Assert.Null(ItemGrants.FullNotice(new[] { R("Anna", 2, 2) }, GiftKind.Item, "Shotgun", false));
        Assert.Equal("Inventar voll, mehr als 255× Shotgun geht nicht: Ben (1 von 2 vergeben)",
            ItemGrants.FullNotice(new[] { R("Anna", 2, 2), R("Ben", 2, 1) }, GiftKind.Item, "Shotgun", false));
    }

    [Theory]
    [InlineData(GiftKind.Keys, 0, 100, 100)]
    [InlineData(GiftKind.Keys, 32760, 10, 7)] // short, would turn negative
    [InlineData(GiftKind.Keys, 32767, 5, 0)]
    [InlineData(GiftKind.Trophies, 254, 3, 1)]
    public void Fitting_of_keys_and_trophies(GiftKind kind, int current, int wanted, int expected) =>
        Assert.Equal(expected, ItemGrants.Fitting(kind, current, wanted));

    [Fact]
    public void Announcement_of_keys_and_trophies()
    {
        var anna = new[] { R("Anna", 10, 10) };
        Assert.Equal("Host gibt Anna: 10 Schlüssel", ItemGrants.Announcement(anna, GiftKind.Keys, null, false, false, false));
        Assert.Equal("Host gibt Anna: 1 Pokal", ItemGrants.Announcement(new[] { R("Anna", 1, 1) }, GiftKind.Trophies, null, false, false, false));
        var all = new[] { R("Anna", 2, 2), R("Ben", 2, 2) };
        Assert.Equal("Host gibt allen: 2 Pokale", ItemGrants.Announcement(all, GiftKind.Trophies, null, true, false, false));
        Assert.Equal("Host gibt Anna (Teamvorrat): 10 Schlüssel", ItemGrants.Announcement(anna, GiftKind.Keys, null, false, true, false));
    }

    [Fact]
    public void Limit_of_keys_and_trophies_is_reported()
    {
        Assert.Equal("Mehr als 32767 Schlüssel gehen nicht: Ben (7 von 10 vergeben)",
            ItemGrants.FullNotice(new[] { R("Ben", 10, 7) }, GiftKind.Keys, null, false));
        Assert.Equal("Mehr als 255 Pokale gehen nicht: Ben (0 von 1 vergeben)",
            ItemGrants.FullNotice(new[] { R("Ben", 1, 0) }, GiftKind.Trophies, null, false));
    }

    [Fact]
    public void Blocked_reasons_in_order()
    {
        Assert.Equal(ItemGrants.HintNotHost, ItemGrants.BlockedReason(false, false, false, false));
        Assert.Equal(ItemGrants.HintDisabled, ItemGrants.BlockedReason(true, false, false, false));
        Assert.Equal(ItemGrants.HintNotOnBoard, ItemGrants.BlockedReason(true, true, false, false));
        Assert.Null(ItemGrants.BlockedReason(true, true, true, false));
        Assert.StartsWith("Only the host", ItemGrants.BlockedReason(false, true, true, true));
    }

    [Fact]
    public void Texts_in_english()
    {
        Assert.Equal("Host gives Anna: 3× Shotgun", ItemGrants.Announcement(new[] { R("Anna", 3, 3) }, GiftKind.Item, "Shotgun", false, false, true));
        Assert.Equal("Host gives Anna (team stock): 1 key", ItemGrants.Announcement(new[] { R("Anna", 1, 1) }, GiftKind.Keys, null, false, true, true));
        var all = new[] { R("Anna", 2, 2), R("Ben", 2, 2) };
        Assert.Equal("Host gives everyone: 2 trophies", ItemGrants.Announcement(all, GiftKind.Trophies, null, true, false, true));
        Assert.Equal("Host gives all teams: 2 keys", ItemGrants.Announcement(all, GiftKind.Keys, null, true, true, true));
        Assert.Equal("Inventory full, more than 255× Shotgun is not possible: Ben (1 of 2 given)",
            ItemGrants.FullNotice(new[] { R("Ben", 2, 1) }, GiftKind.Item, "Shotgun", true));
        Assert.Equal("More than 255 trophies is not possible: Ben (0 of 1 given)",
            ItemGrants.FullNotice(new[] { R("Ben", 1, 0) }, GiftKind.Trophies, null, true));
        Assert.Equal("No player selected.", ItemGrants.NoPlayer(true));
        Assert.Equal("Player or item no longer available.", ItemGrants.Gone(true));
        Assert.Equal("Giving failed, see the BepInEx log.", ItemGrants.Failed(true));
        Assert.Equal("Kein Spieler ausgewählt.", ItemGrants.NoPlayer(false));
    }
}
