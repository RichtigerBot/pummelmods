using System.Collections.Generic;
using System.Linq;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

public class RadialMenuTests
{
    private static ExpressionData Data(params string[] controls) =>
        ExpressionData.FromJson(JObject.Parse("{'controls': [" + string.Join(",", controls) + "]}"));

    private static string Toggle(string name, string path = "") =>
        $"{{'name': '{name}', 'path': '{path}', 'param': '{name}', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0, 'effects': [{{}}, {{}}]}}";

    private const string Outfit =
        "{'name': 'Outfit', 'path': 'Clothes', 'param': 'Outfit', 'kind': 'choice', 'options': ['–', 'Jacket', 'Dress'], 'default': 0, 'effects': [{}, {}, {}]}";

    [Fact]
    public void Clicks_on_the_radial_stay_in_the_menu()
    {
        // centre 500/400, outer radius 250 plus margin
        Assert.True(RadialMenu.Covers(500, 400, 500, 400, 250));       // centre
        Assert.True(RadialMenu.Covers(500, 400 - 250, 500, 400, 250)); // outer edge of the top segment
        Assert.True(RadialMenu.Covers(754, 400, 500, 400, 250));       // inside the margin
        Assert.False(RadialMenu.Covers(800, 400, 500, 400, 250));      // beside the menu: the game gets the click
        Assert.False(RadialMenu.Covers(10, 10, 500, 400, 250));
    }

    [Fact]
    public void Paths_become_submenus_and_choices_list_their_values()
    {
        var root = RadialMenu.Build(Data(Toggle("Horns"), Toggle("Hat", "Clothes / Head"), Outfit), "FERN");
        Assert.Equal(new[] { "Horns", "Clothes" }, root.Entries.Select(e => e.Label));
        Assert.Equal(RadialKind.Toggle, root.Entries[0].Kind);
        var clothes = root.Entries[1].Child;
        Assert.Same(root, clothes.Parent);
        Assert.Equal(new[] { "Head", "Outfit" }, clothes.Entries.Select(e => e.Label)); // same path → same submenu
        Assert.Equal("Hat", clothes.Entries[0].Child.Entries.Single().Label);
        var outfit = clothes.Entries[1].Child;
        Assert.Equal(new[] { "–", "Jacket", "Dress" }, outfit.Entries.Select(e => e.Label));
        Assert.All(outfit.Entries, e => Assert.Equal(RadialKind.Option, e.Kind));
        Assert.Equal(2, outfit.Entries[2].Value);
        Assert.Empty(RadialMenu.Build(null, "x").Entries);
    }

    [Fact]
    public void Icons_reach_entries_and_submenus()
    {
        var d = ExpressionData.FromJson(JObject.Parse(@"{
          'icons': {'Clothes': 4, 'Bad': -1, 'Text': 'x'},
          'controls': [
            {'name': 'Hat', 'path': 'Clothes', 'param': 'Hat', 'kind': 'toggle', 'options': ['off', 'on'], 'icon': 2, 'effects': [{}, {}]},
            {'name': 'Outfit', 'path': 'Clothes', 'param': 'Outfit', 'kind': 'choice', 'options': ['–', 'Jacket'], 'icon': 5,
             'option_icons': [-1, 7], 'effects': [{}, {}]},
            {'name': 'Plain', 'param': 'Plain', 'kind': 'toggle', 'options': ['off', 'on'], 'effects': [{}, {}]}]}"));
        Assert.Equal(new Dictionary<string, int> { ["Clothes"] = 4 }, d.Icons);
        var root = RadialMenu.Build(d, "A");
        Assert.Equal(4, root.Entries[0].Icon);   // submenu "Clothes"
        Assert.Equal(-1, root.Entries[1].Icon);  // "Plain": none
        var clothes = root.Entries[0].Child;
        Assert.Equal(2, clothes.Entries[0].Icon);
        Assert.Equal(5, clothes.Entries[1].Icon); // the choice's own submenu icon
        Assert.Equal(new[] { -1, 7 }, clothes.Entries[1].Child.Entries.Select(e => e.Icon));
        Assert.Equal(-1, ExpressionData.OptionIcon(d.Find("Outfit"), 9));
    }

    [Fact]
    public void Long_menus_continue_in_more()
    {
        var root = RadialMenu.Build(Data(Enumerable.Range(0, 17).Select(i => Toggle("T" + i)).ToArray()), "A");
        Assert.Equal(RadialMenu.MaxPerRing, root.Entries.Count);
        Assert.Equal(RadialMenu.MoreLabel, root.Entries[7].Label);
        var more = root.Entries[7].Child;
        Assert.Equal(RadialMenu.MaxPerRing, more.Entries.Count);
        Assert.Equal("T7", more.Entries[0].Label);
        Assert.Equal(new[] { "T14", "T15", "T16" }, more.Entries[7].Child.Entries.Select(e => e.Label));
        Assert.Same(more, more.Entries[7].Child.Parent);
    }

    [Fact]
    public void Direction_picks_the_slice_clockwise_from_the_top()
    {
        Assert.Equal(-1, RadialMenu.IndexAt(0.05f, 0.05f, 4, 0.2f)); // dead zone
        Assert.Equal(-1, RadialMenu.IndexAt(1, 0, 0, 0.2f));
        Assert.Equal(0, RadialMenu.IndexAt(0, 1, 4, 0.2f));
        Assert.Equal(1, RadialMenu.IndexAt(1, 0, 4, 0.2f));
        Assert.Equal(2, RadialMenu.IndexAt(0, -1, 4, 0.2f));
        Assert.Equal(3, RadialMenu.IndexAt(-1, 0, 4, 0.2f));
        Assert.Equal(0, RadialMenu.IndexAt(-0.3f, 1, 4, 0.2f)); // slightly left of the top: still the top slice
        Assert.Equal(0, RadialMenu.IndexAt(0.5f, -1, 1, 0.2f)); // one entry: everywhere
        Assert.Equal(90f, RadialMenu.AngleOf(1, 4));
    }

    [Fact]
    public void Clicks_hit_slices_the_centre_or_nothing()
    {
        // 4 segments around (500, 400), hub radius 40, outer radius 130; screen y down
        Assert.Equal(0, RadialMenu.HitAt(500, 300, 4, 500, 400, 130, 40)); // top
        Assert.Equal(1, RadialMenu.HitAt(620, 410, 4, 500, 400, 130, 40)); // right, slightly off
        Assert.Equal(2, RadialMenu.HitAt(500, 500, 4, 500, 400, 130, 40)); // bottom
        Assert.Equal(3, RadialMenu.HitAt(400, 400, 4, 500, 400, 130, 40)); // left
        Assert.Equal(RadialMenu.HitCentre, RadialMenu.HitAt(510, 390, 4, 500, 400, 130, 40));
        Assert.Equal(0, RadialMenu.HitAt(555, 340, 4, 500, 400, 130, 40)); // whole segment, no gap to the next
        Assert.Equal(1, RadialMenu.HitAt(565, 345, 4, 500, 400, 130, 40));
        Assert.Equal(RadialMenu.HitNone, RadialMenu.HitAt(900, 400, 4, 500, 400, 130, 40));
        Assert.Equal(RadialMenu.HitNone, RadialMenu.HitAt(500, 300, 0, 500, 400, 130, 40)); // empty menu
    }

    private const string Chest =
        "{'name': 'Chest', 'path': 'Body', 'param': 'Chest', 'kind': 'radial', 'values': [0, 0.5, 1], 'options': [], 'default': 30, " +
        "'effects': [{'shapes': {'Body': {'Chest': 0}}, 'bones': {'Ears': 1}, 'slots': {'Body': {'Big': false}}}, " +
        "{'shapes': {'Body': {'Chest': 50}}, 'bones': {'Ears': 1}, 'slots': {'Body': {'Big': true}}}, " +
        "{'shapes': {'Body': {'Chest': 100}}, 'bones': {'Ears': 3}, 'slots': {'Body': {'Big': true}}}]}";

    [Fact]
    public void Sliders_interpolate_between_samples()
    {
        var d = Data(Chest, "{'name': 'Bad', 'param': 'Bad', 'kind': 'radial', 'values': [0, 0], 'effects': [{}, {}]}");
        var c = d.Controls.Single(); // samples must rise
        Assert.True(c.IsRadial);
        Assert.Equal(101, c.Count);
        Assert.Equal(30, c.Default);
        var r = d.Resolve(new Dictionary<string, int>());
        Assert.Equal(30f, r.Shapes["Body"]["Chest"], 3);
        Assert.True(r.SlotVisible("Body", "Big")); // on/off from the nearer sample (0.5)
        r = d.Resolve(new Dictionary<string, int> { ["Chest"] = 10 });
        Assert.False(r.SlotVisible("Body", "Big"));
        Assert.Equal(1f, r.Bones["Ears"], 3);
        r = d.Resolve(new Dictionary<string, int> { ["Chest"] = 75 });
        Assert.Equal(75f, r.Shapes["Body"]["Chest"], 3);
        Assert.Equal(2f, r.Bones["Ears"], 3);
        r = d.Resolve(new Dictionary<string, int> { ["Chest"] = 100 });
        Assert.Equal(3f, r.Bones["Ears"], 3);
        Assert.Empty(d.Clean(new Dictionary<string, int> { ["Chest"] = 101 }));
        Assert.Equal(55, d.Clean(new Dictionary<string, int> { ["Chest"] = 55 })["Chest"]);
    }

    [Fact]
    public void Colours_resolve_per_slot_and_turn_the_short_way_round()
    {
        // FERN "Hue": samples 0 … 0.75, then 0 again at the end (1.0 = 0 on the colour wheel)
        var d = Data("{'name': 'Hue', 'param': 'Hue', 'kind': 'radial', 'values': [0, 0.5, 1], 'default': 0, 'effects': [" +
                     "{'colors': {'Hair': {'H': {'hue': 0.0, 'tint': [1, 1, 1], 'adjust': [1, -1, -0.85]}}}}, " +
                     "{'colors': {'Hair': {'H': {'hue': 0.75, 'tint': [1, 0.5, 0], 'adjust': [1, 0, 0]}}}}, " +
                     "{'colors': {'Hair': {'H': {'hue': 0.0, 'tint': [1, 0.5, 0], 'adjust': [1, 0, 0]}, 'Bad': {'tint': 'x'}}}}]}");
        var r = d.Resolve(new Dictionary<string, int>());
        var c = r.ColorOf("Hair", "H#t0_1"); // tile copies use their slot's colour
        Assert.Equal(0f, c.Hue);
        Assert.Equal(-1f, c.Adjust[1]);
        Assert.Null(r.ColorOf("Hair", "Fur"));
        Assert.Null(r.ColorOf("Hair", "Bad"));
        c = d.Resolve(new Dictionary<string, int> { ["Hue"] = 25 }).ColorOf("Hair", "H");
        Assert.Equal(0.875f, c.Hue, 3);   // 0 → 0.75 is −0.25 the short way: halfway = 0.875
        Assert.Equal(0.75f, c.Tint[1], 3);
        Assert.Equal(-0.425f, c.Adjust[2], 3);
        c = d.Resolve(new Dictionary<string, int> { ["Hue"] = 75 }).ColorOf("Hair", "H");
        Assert.Equal(0.875f, c.Hue, 3);   // 0.75 → 0 (= 1) forwards
        Assert.Equal("H", ExpressionData.BaseSlot("H#t0_1"));
        Assert.Equal("Body", ExpressionData.BaseSlot("Body"));
    }

    [Fact]
    public void Slider_values_follow_the_angle_without_jumping_over_the_top()
    {
        Assert.Equal(25, RadialMenu.SliderValue(1, 0, 20));
        Assert.Equal(50, RadialMenu.SliderValue(0, -1, 50));
        Assert.Equal(100, RadialMenu.SliderValue(0.1f, 1, 90)); // just past the top from a high value: stays full
        Assert.Equal(0, RadialMenu.SliderValue(-0.1f, 1, 10));  // just before the top from a low value: stays empty
        Assert.Equal(2, RadialMenu.SliderValue(0.1f, 1, 10));
        Assert.Equal(51, RadialMenu.SliderStep(50, 1));    // one notch up
        Assert.Equal(48, RadialMenu.SliderStep(50, -2));
        Assert.Equal(51, RadialMenu.SliderStep(50, 0.3f)); // smooth wheels: still one step
        Assert.Equal(100, RadialMenu.SliderStep(100, 1));
        Assert.Equal(0, RadialMenu.SliderStep(0, -1));
    }

    [Fact]
    public void Navigation_opens_and_closes_sliders()
    {
        var root = RadialMenu.Build(Data(Chest), "A");
        var body = root.Entries.Single().Child;
        Assert.Equal(RadialKind.Slider, body.Entries.Single().Kind);
        var nav = new RadialNav(root);
        nav.Activate(0, c => 0, (c, v) => { });
        nav.Activate(0, c => 0, (c, v) => Assert.Fail("a slider sets nothing on open"));
        Assert.Equal("Chest", nav.Slider.Label);
        Assert.True(nav.Back());
        Assert.Null(nav.Slider);
        Assert.Same(body, nav.Current);
    }

    [Fact]
    public void Navigation_enters_switches_and_goes_back()
    {
        var root = RadialMenu.Build(Data(Toggle("Horns"), Outfit), "FERN");
        var state = new Dictionary<string, int>();
        int Get(ExpressionControl c) => ExpressionData.ValueOf(c, state);
        void Set(ExpressionControl c, int v) => state[c.Param] = v;
        var nav = new RadialNav(root);

        Assert.True(nav.Activate(0, Get, Set));
        Assert.Equal(1, state["Horns"]);
        Assert.True(root.Entries[0].IsActive(Get));
        nav.Activate(0, Get, Set);
        Assert.Equal(0, state["Horns"]);

        Assert.False(nav.Activate(5, Get, Set));
        nav.Activate(1, Get, Set); // Clothes
        nav.Activate(0, Get, Set); // Outfit
        Assert.Equal("Outfit", nav.Current.Title);
        nav.Activate(2, Get, Set);
        Assert.Equal(2, state["Outfit"]);
        Assert.True(nav.Current.Entries[2].IsActive(Get));
        Assert.False(nav.Current.Entries[1].IsActive(Get));

        // menu rebuilt (file reloaded): stays where it was
        nav.Rebase(RadialMenu.Build(Data(Toggle("Horns"), Outfit), "FERN"));
        Assert.Equal("Outfit", nav.Current.Title);
        nav.Rebase(RadialMenu.Build(Data(Toggle("Horns")), "FERN"));
        Assert.Same(nav.Root, nav.Current);

        Assert.False(nav.Back()); // at the top
        nav.Activate(0, Get, Set);
        Assert.Same(nav.Root, nav.Current); // toggles do not navigate
    }
}
