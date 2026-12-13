using System;
using System.Collections.Generic;
using HostTools;
using Xunit;

public class ItemPickerTests
{
    private static readonly string[] Names = { "BoxingGlove", "Shotgun", "HealthKit", "Magnet" };

    private static int? Resolve(string n)
    {
        int i = Array.FindIndex(Names, x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? (int?)null : i;
    }

    [Fact]
    public void Parses_list_with_spaces_duplicates_and_unknowns()
    {
        var unknown = new List<string>();
        var ids = ItemPicker.ParseList(" HealthKit, magnet;HealthKit, Lightsaber ,", Resolve, unknown);
        Assert.Equal(new[] { 2, 3 }, ids);
        Assert.Equal(new[] { "Lightsaber" }, unknown);
    }

    [Fact]
    public void Empty_list()
    {
        Assert.Empty(ItemPicker.ParseList("  ", Resolve));
        Assert.Equal(ItemPicker.NoItem, ItemPicker.Pick(new List<int>(), _ => true, new Random(1)));
    }

    [Fact]
    public void Only_active_items()
    {
        var r = new Random(42);
        for (int i = 0; i < 50; i++)
            Assert.Equal(2, ItemPicker.Pick(new[] { 0, 2, 3 }, id => id == 2, r));
    }

    [Fact]
    public void None_active()
    {
        Assert.Equal(ItemPicker.NoItem, ItemPicker.Pick(new[] { 0, 1 }, _ => false, new Random(1)));
    }

    [Fact]
    public void Random_hits_all()
    {
        var r = new Random(7);
        var seen = new HashSet<int>();
        for (int i = 0; i < 200; i++) seen.Add(ItemPicker.Pick(new[] { 0, 1, 2 }, _ => true, r));
        Assert.Equal(new HashSet<int> { 0, 1, 2 }, seen);
    }
}
