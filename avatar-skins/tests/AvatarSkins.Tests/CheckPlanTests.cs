using System.Linq;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

public class CheckPlanTests
{
    private static string Toggle(string p, string off, string on, int def = 0) =>
        $"{{\"name\":\"{p}\",\"param\":\"{p}\",\"kind\":\"toggle\",\"options\":[\"off\",\"on\"],\"default\":{def},\"effects\":[{off},{on}]}}";

    private static ExpressionData Data(string extra, params string[] controls) =>
        ExpressionData.FromJson(JToken.Parse("{" + extra + "\"controls\":[" + string.Join(",", controls) + "]}"));

    private static readonly string Coat = Toggle("coat", "{\"meshes\":{\"Coat\":false}}", "{\"meshes\":{\"Coat\":true}}");
    private static readonly string Hue = Toggle("hue", "{\"colors\":{\"Coat\":{\"Cloth\":{\"hue\":0.1}}}}", "{\"colors\":{\"Coat\":{\"Cloth\":{\"hue\":0.5}}}}");

    [Fact]
    public void Every_value_gets_a_picture_with_what_it_needs_to_be_seen()
    {
        string size = "{\"name\":\"s\",\"param\":\"s\",\"kind\":\"radial\",\"values\":[0,1],\"default\":30,\"effects\":[{\"bones\":{\"Tail\":0.5}},{\"bones\":{\"Tail\":1}}]}";
        var shots = CheckPlan.Shots(Data("", Hue, Coat, size));
        Assert.Equal(new[] { "hue=1", "coat=1", "s=0", "s=100" }, shots.Select(x => x.Control.Param + "=" + x.Value));
        Assert.Equal(1, shots[0].With["coat"]);       // the coat is off by default: put it on for its colour
        Assert.Equal(2, shots[0].State.Count);
        Assert.All(shots.Skip(1), x => Assert.Empty(x.With));
    }

    [Fact]
    public void Split_off_tiles_that_are_off_count_as_hidden()
    {
        string tile = Toggle("top", "{\"slots\":{\"Main\":{\"Top#t0_3\":false}}}", "{\"slots\":{\"Main\":{\"Top#t0_3\":true}}}");
        string decal = Toggle("print", "{\"decals\":{\"Main\":{\"Top\":{\"0\":{\"alpha\":0}}}}}", "{\"decals\":{\"Main\":{\"Top\":{\"0\":{\"alpha\":1}}}}}");
        var shots = CheckPlan.Shots(Data("", decal, tile));
        Assert.Equal(1, shots.Single(x => x.Control.Param == "print").With["top"]);
    }

    [Fact]
    public void Shared_defaults_lie_below_all_entries()
    {
        string a = Toggle("a", "{}", "{\"shapes\":{\"Body\":{\"Slim\":0}}}");
        string b = Toggle("b", "{}", "{\"shapes\":{\"Body\":{\"Slim\":50}}}");
        var d = Data("\"base\":{\"shapes\":{\"Body\":{\"Slim\":100}}},", a, b);
        Assert.Equal(100f, d.Resolve(null).Shapes["Body"]["Slim"]);
        Assert.Equal(50f, d.Resolve(new System.Collections.Generic.Dictionary<string, int> { ["b"] = 1 }).Shapes["Body"]["Slim"]);
        Assert.False(Data("", a, b).Resolve(null).Shapes.ContainsKey("Body")); // older file: nothing set, the mod goes back to 0
    }

    [Fact]
    public void Matcap_hue_and_intensity_are_read_and_blended()
    {
        var d = Data("", "{\"name\":\"h\",\"param\":\"h\",\"kind\":\"radial\",\"values\":[0,1],\"default\":0,\"effects\":["
            + "{\"matcaps\":{\"Body\":{\"Skin\":{\"1\":{\"hue\":0,\"intensity\":0}}}}},{\"matcaps\":{\"Body\":{\"Skin\":{\"1\":{\"hue\":0.4,\"intensity\":2}}}}}]}");
        var m = d.Resolve(new System.Collections.Generic.Dictionary<string, int> { ["h"] = 50 }).LayersOf(FieldSetting.Matcaps, "Body", "Skin")[1];
        Assert.Equal(0.2f, m.Get("hue")[0], 3);
        Assert.Equal(1f, m.Get("intensity")[0], 3);
        Assert.Null(m.Get("color"));
    }

    [Fact]
    public void Large_menus_are_loaded_completely()
    {
        var d = Data("", Enumerable.Range(0, 135).Select(i => Coat.Replace("\"coat\"", $"\"p{i}\"")).ToArray()); // Gemini
        Assert.Equal(135, d.Controls.Count);
    }

    private static byte[] Image(params int[] rgb) =>
        rgb.SelectMany(c => new[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)255 }).ToArray();

    private static CheckDiff.Result Compare(int from, int to, int pixels = 1000, bool noisy = false)
    {
        var r = new CheckDiff.Result();
        CheckDiff.Compare(r, Image(Enumerable.Repeat(from, pixels).ToArray()), Image(Enumerable.Repeat(to, pixels).ToArray()),
            Enumerable.Repeat(noisy, pixels).ToArray(), new byte[] { 90, 100, 120 });
        return r;
    }

    [Fact]
    public void Pictures_worth_a_look_are_flagged()
    {
        const int back = 0x5a6478, skin = 0xc08060;
        Assert.Equal("same", CheckDiff.Flag(Compare(skin, skin)));
        Assert.Equal("same", CheckDiff.Flag(Compare(skin, 0xc48464)));              // compression and rounding
        Assert.Equal("same", CheckDiff.Flag(Compare(skin, 0x2040c0, noisy: true))); // glitter moves anyway
        Assert.Null(CheckDiff.Flag(Compare(skin, 0x2040c0)));
        Assert.Equal("pink", CheckDiff.Flag(Compare(skin, 0xff00ff)));
        Assert.Equal("gone", CheckDiff.Flag(Compare(skin, back)));
        Assert.Equal("white", CheckDiff.Flag(Compare(skin, 0xffffff)));
    }

    [Fact]
    public void Flickering_pixels_are_ignored()
    {
        var noise = new bool[2];
        CheckDiff.AddNoise(noise, Image(0x101010, 0x101010), Image(0x101010, 0xf0f0f0));
        Assert.Equal(new[] { false, true }, noise);
    }
}
