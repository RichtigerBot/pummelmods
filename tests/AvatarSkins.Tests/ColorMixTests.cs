using System.Collections.Generic;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

/// <summary>Task 028: menu entries that set the same value must not undo each other.</summary>
public class ColorMixTests
{
    private static string Slider(string p, int def, params string[] effects) =>
        $"{{'name':'{p}','param':'{p}','kind':'radial','values':[0,1],'default':{def},'effects':[{string.Join(",", effects)}]}}";

    private static string Toggle(string p, string off, string on) =>
        $"{{'name':'{p}','param':'{p}','kind':'toggle','options':['off','on'],'default':0,'effects':[{off},{on}]}}";

    private static string Glow(string color, string more = "") => "{'emissions':{'Hair':{'H':{'0':{'color':" + color + more + "}}}}}";

    private static string Tint(string color) => "{'colors':{'Hair':{'H':{'tint':" + color + "}}}}";

    private static ExpressionData Data(params string[] controls) =>
        ExpressionData.FromJson(JToken.Parse("{'controls':[" + string.Join(",", controls) + "]}"));

    private static Dictionary<string, int> State(params (string, int)[] values)
    {
        var d = new Dictionary<string, int>();
        foreach (var (k, v) in values)
            d[k] = v;
        return d;
    }

    private static void Near(float[] expected, float[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], actual[i], 2);
    }

    [Fact]
    public void Untouched_slider_does_not_undo_a_changed_one()
    {
        // Max: "Hair Brightness" comes first in the menu, "Hair Saturation" sets the same tint at its default
        var d = Data(Slider("value", 100, Tint("[0,0,0]"), Tint("[1,1,1]")), Slider("sat", 0, Tint("[1,1,1]"), Tint("[1,0,0]")));
        Near(new[] { 0f, 0f, 0f }, d.Resolve(State(("value", 0))).ColorOf("Hair", "H").Tint);
        Near(new[] { 1f, 0f, 0f }, d.Resolve(State(("sat", 100))).ColorOf("Hair", "H").Tint);
        Near(new[] { 0.5f, 0f, 0f }, d.Resolve(State(("value", 50), ("sat", 100))).ColorOf("Hair", "H").Tint);
    }

    [Fact]
    public void Hue_saturation_and_brightness_add_up_in_any_order()
    {
        string hue = Slider("hue", 0, Glow("[1,0,0]"), Glow("[0,0,1]")), sat = Slider("sat", 100, Glow("[1,1,1]"), Glow("[1,0,0]"));
        string value = Slider("value", 100, Glow("[0,0,0]", ",'strength':0"), Glow("[1,0,0]", ",'strength':1.5"));
        foreach (var d in new[] { Data(hue, sat, value), Data(value, sat, hue) })
        {
            Near(new[] { 0f, 0f, 1f }, d.Resolve(State(("hue", 100))).EmissionsOf("Hair", "H")[0].Color);
            Near(new[] { 0.5f, 0.5f, 1f }, d.Resolve(State(("hue", 100), ("sat", 50))).EmissionsOf("Hair", "H")[0].Color);
            var all = d.Resolve(State(("hue", 100), ("sat", 50), ("value", 50))).EmissionsOf("Hair", "H")[0];
            Near(new[] { 0.25f, 0.25f, 0.5f }, all.Color);
            Assert.Equal(0.75f, all.Strength, 3);
            Near(new[] { 1f, 0f, 0f }, d.Resolve(null).EmissionsOf("Hair", "H")[0].Color);
        }
    }

    [Fact]
    public void Switched_on_effect_that_sets_nothing_drops_the_default_one()
    {
        // "off" paints the hair red, "on" leaves the material alone: the red must not stay
        var d = Data(Toggle("plain", Tint("[1,0,0]"), "{}"));
        Near(new[] { 1f, 0f, 0f }, d.Resolve(null).ColorOf("Hair", "H").Tint);
        Assert.Null(d.Resolve(State(("plain", 1))).ColorOf("Hair", "H"));
    }

    [Fact]
    public void Changed_clothes_win_over_entries_at_default()
    {
        string coat = Toggle("coat", "{'meshes':{'Coat':true}}", "{'meshes':{'Coat':false}}");
        string outfit = Toggle("outfit", "{'meshes':{'Coat':true}}", "{'meshes':{'Coat':false,'Dress':true}}");
        Assert.False(Data(coat, outfit).Resolve(State(("coat", 1))).Meshes["Coat"]);
        Assert.False(Data(coat, outfit).Resolve(State(("outfit", 1))).Meshes["Coat"]);
    }

    [Fact]
    public void Grey_takes_the_hue_of_the_other_entry()
    {
        float[] grey = { 1, 1, 1 }, red = { 1, 0, 0 }, blue = { 0, 0, 1 };
        Near(blue, ColorMix.Color(blue, grey, red)); // saturation on top of a chosen hue
        Near(red, ColorMix.Color(grey, grey, red));
        Near(new[] { 0.5f, 0.5f, 0.5f, 0.3f }, ColorMix.Color(new[] { 0.5f, 0.5f, 0.5f, 1f }, new[] { 1f, 0f, 0f, 1f }, new[] { 1f, 0f, 0f, 0.3f }));
        Near(new[] { 0f, 1f }, ColorMix.Each(new[] { 0f, 0.2f }, new[] { 1f, 0f }, new[] { 1f, 1f }));
    }
}
