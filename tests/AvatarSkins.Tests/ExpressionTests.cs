using System.Collections.Generic;
using AvatarSkins;
using Newtonsoft.Json.Linq;
using Xunit;

public class ExpressionTests
{
    private static ExpressionData Sample() => ExpressionData.FromJson(JObject.Parse(@"{
      'controls': [
        {'name': 'Horns', 'path': '', 'param': 'Horns', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 1,
         'effects': [{'slots': {'Body': {'Horn': false}}}, {'slots': {'Body': {'Horn': true}}}]},
        {'name': 'Outfit', 'path': 'Clothes', 'param': 'Outfit', 'kind': 'choice', 'options': ['–', 'Jacket', 'Dress'], 'default': 0,
         'effects': [
           {'meshes': {'Jacket': false}, 'shapes': {'Body': {'Shrink': 0}}, 'slots': {'Body': {'Skin#t0_1': true}}},
           {'meshes': {'Jacket': true}, 'shapes': {'Body': {'Shrink': 100}}, 'slots': {'Body': {'Skin#t0_1': false}}},
           {'meshes': {'Jacket': false}, 'shapes': {'Body': {'Shrink': 250}}, 'slots': {'Body': {'Horn': false}}}]},
        {'name': 'Broken', 'param': 'X', 'options': ['a'], 'effects': [{}]}
      ]}"));

    [Fact]
    public void Reads_controls_and_drops_broken_ones()
    {
        var d = Sample();
        Assert.Equal(2, d.Controls.Count);
        var outfit = d.Find("Outfit");
        Assert.False(outfit.IsToggle);
        Assert.Equal(new[] { "–", "Jacket", "Dress" }, outfit.Options);
        Assert.Equal("Clothes", outfit.Path);
        Assert.Equal(100f, d.Controls[1].Effects[2].Shapes["Body"]["Shrink"]); // clamped to 0–100
        Assert.True(ExpressionData.FromJson(null).IsEmpty);
    }

    [Fact]
    public void Resolves_defaults_and_later_entries_win()
    {
        var d = Sample();
        var r = d.Resolve(new Dictionary<string, int>());
        Assert.True(r.SlotVisible("Body", "Horn"));
        Assert.True(r.SlotVisible("Body", "Skin#t0_1"));
        Assert.False(r.Meshes["Jacket"]);
        Assert.Equal(0f, r.Shapes["Body"]["Shrink"]);

        r = d.Resolve(new Dictionary<string, int> { ["Outfit"] = 1 });
        Assert.True(r.Meshes["Jacket"]);
        Assert.False(r.SlotVisible("Body", "Skin#t0_1"));
        Assert.Equal(100f, r.Shapes["Body"]["Shrink"]);

        // Outfit comes after Horns in the menu and hides the horn even though Horns is on
        r = d.Resolve(new Dictionary<string, int> { ["Outfit"] = 2, ["Horns"] = 1 });
        Assert.False(r.SlotVisible("Body", "Horn"));
        Assert.True(r.SlotVisible("Mesh", "Unknown")); // untouched: visible
    }

    [Fact]
    public void Bone_scales_switch_hair_styles()
    {
        var d = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Hair', 'param': 'Hair', 'kind': 'choice', 'options': ['Short', 'Long'], 'default': 0,
           'effects': [{'bones': {'Hair Short': 1, 'Hair Long': 0}}, {'bones': {'Hair Short': 0.0, 'Hair Long': 1.0, 'Bad': 'x', 'Big': 99}}]}]}"));
        var r = d.Resolve(new Dictionary<string, int>());
        Assert.Equal(1f, r.Bones["Hair Short"]);
        Assert.Equal(0f, r.Bones["Hair Long"]);
        r = d.Resolve(new Dictionary<string, int> { ["Hair"] = 1 });
        Assert.Equal(0f, r.Bones["Hair Short"]);
        Assert.Equal(1f, r.Bones["Hair Long"]);
        Assert.False(r.Bones.ContainsKey("Bad"));
        Assert.Equal(ExpressionData.MaxBoneScale, r.Bones["Big"]);
    }

    [Fact]
    public void Decals_and_emissions_fade_by_number_and_interpolate()
    {
        var d = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Tattoo', 'param': 'Tattoo', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0,
           'effects': [{'decals': {'Body': {'Body': {'2': {'alpha': 0, 'color': [1, 0, 0, 1], 'hue': 0.9}}}},
                        'emissions': {'Body': {'Body': {'1': {'color': [1, 1, 1], 'strength': 0, 'hue': 0}}}}},
                       {'decals': {'Body': {'Body': {'2': {'alpha': 1, 'color': [1, 0, 0, 1], 'hue': 0.9}, '7': {'alpha': 1}, 'x': {}}}},
                        'emissions': {'Body': {'Body': {'1': {'color': [1, 1, 1], 'strength': 99, 'hue': 0}}}}}]},
          {'name': 'Glow', 'param': 'ES', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'emissions': {'Hair': {'H': {'1': {'color': [1, 0, 0], 'strength': 0, 'hue': 0.9}}}}},
                       {'emissions': {'Hair': {'H': {'1': {'color': [0, 0, 1], 'strength': 1.5, 'hue': 0.1}}}}}]}]}"));
        var r = d.Resolve(new Dictionary<string, int>());
        Assert.Equal(0f, r.DecalsOf("Body", "Body")[2].Alpha);
        Assert.Equal(0f, r.EmissionsOf("Body", "Body")[1].Strength);
        r = d.Resolve(new Dictionary<string, int> { ["Tattoo"] = 1, ["ES"] = 50 });
        var decals = r.DecalsOf("Body", "Body#t0_1"); // tile copies use their slot
        Assert.Equal(1f, decals[2].Alpha);
        Assert.Equal(new[] { 1f, 0f, 0f, 1f }, decals[2].Color);
        Assert.Single(decals); // only numbers 0–3
        Assert.Equal(EmissionSetting.MaxStrength, r.EmissionsOf("Body", "Body")[1].Strength);
        var glow = r.EmissionsOf("Hair", "H")[1];
        Assert.Equal(0.75f, glow.Strength, 3);
        Assert.Equal(0f, glow.Hue, 3); // 0.9 → 0.1 the short way round
        Assert.Equal(0.5f, glow.Color[0], 3);
        Assert.Null(r.DecalsOf("Hair", "H"));
        Assert.True(d.Paints("Hair", "H#t1_0"));
        Assert.True(d.Paints("Body", "Body"));
        Assert.False(d.Paints("Body", "Head"));
    }

    [Fact]
    public void Sliders_on_the_same_colour_keep_each_others_fields()
    {
        // FERN: Brightness, Hue and Emission Strength / Colour of one hair material are separate sliders
        var d = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Brightness', 'param': 'B', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 50,
           'effects': [{'colors': {'Hair': {'H': {'gamma': 1, 'brightness': -1}}},  'emissions': {'Hair': {'H': {'1': {'strength': 0}}}}},
                       {'colors': {'Hair': {'H': {'gamma': 0.5, 'brightness': 1}}}, 'emissions': {'Hair': {'H': {'1': {'strength': 1}}}}}]},
          {'name': 'Hue', 'param': 'Hue', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'colors': {'Hair': {'H': {'hue': 0}}}, 'emissions': {'Hair': {'H': {'1': {'hue': 0}}}}},
                       {'colors': {'Hair': {'H': {'hue': 0.5}}}, 'emissions': {'Hair': {'H': {'1': {'hue': 0.5}}}}}]}]}"));
        var r = d.Resolve(new Dictionary<string, int> { ["B"] = 100, ["Hue"] = 50 });
        var c = r.ColorOf("Hair", "H");
        Assert.Equal(1f, c.Adjust[2]); // brightness from the first slider survives the second
        Assert.Equal(0.5f, c.Adjust[0]);
        Assert.Equal(0.25f, c.Hue, 3);
        Assert.True(c.Has(ColorSetting.HueF) && c.Has(ColorSetting.BrightnessF) && c.Has(ColorSetting.GammaF));
        Assert.False(c.Has(ColorSetting.TintF) || c.Has(ColorSetting.SaturationF)); // untouched: the material default stays
        var e = r.EmissionsOf("Hair", "H")[1];
        Assert.Equal((1f, 0.25f), (e.Strength, e.Hue));
        Assert.False(e.Has(EmissionSetting.ColorF));
        Assert.Equal(ColorSetting.All, ColorSetting.FromJson(JObject.Parse("{'hue': 0, 'tint': [1,1,1], 'adjust': [1,0,0], 'alphaMod': 0}")).Set);

        // FERN "Lenses Dark": only the alpha mod (-0.525 → -0.02); the hue slider keeps it
        var lens = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Lenses Dark', 'param': 'L', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0,
           'effects': [{'colors': {'Extras': {'Lenses': {'alphaMod': -0.525}}}}, {'colors': {'Extras': {'Lenses': {'alphaMod': -0.02}}}}]},
          {'name': 'Hue', 'param': 'H', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'colors': {'Extras': {'Lenses': {'hue': 0}}}}, {'colors': {'Extras': {'Lenses': {'hue': 0.5}}}}]}]}"));
        var lc = lens.Resolve(new Dictionary<string, int> { ["L"] = 1, ["H"] = 50 }).ColorOf("Extras", "Lenses");
        Assert.Equal((-0.02f, 0.25f), (lc.AlphaMod, lc.Hue));
        Assert.True(lc.Has(ColorSetting.AlphaF) && lc.Has(ColorSetting.HueF));
        Assert.Equal(-1f, ColorSetting.FromJson(JObject.Parse("{'alphaMod': -5}")).AlphaMod); // clamped
    }

    [Fact]
    public void Colour_masks_matcaps_glitter_and_post_processing_from_the_menu()
    {
        // FERN: Lipstick fades in layer 0 of the head's colour mask, Sclera darkens matcap 2, Oily Skin turns the
        // glitter off, Grayscale and Brightness are two sliders on the same post processing
        var d = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Lipstick', 'param': 'L', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0,
           'effects': [{'rgbmasks': {'Body': {'Head': {'0': {'color': [1, 0, 0, 0]}}}}},
                       {'rgbmasks': {'Body': {'Head': {'0': {'color': [1, 0, 0, 1]}, '7': {'color': [1, 1, 1, 1]}}}},
                        'matcaps': {'Body': {'Head': {'2': {'color': [0, 0, 0, 1]}}}},
                        'glitter': {'Body': {'Head': {'0': {'brightness': 0}}}}}]},
          {'name': 'Grayscale', 'param': 'G', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'post': {'Body': {'Head': {'0': {'saturation': 1}}}}}, {'post': {'Body': {'Head': {'0': {'saturation': 0}}}}}]},
          {'name': 'Brightness', 'param': 'B', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 50,
           'effects': [{'post': {'Body': {'Head': {'0': {'brightness': -1, 'hue': 0.9}}}}},
                       {'post': {'Body': {'Head': {'0': {'brightness': 5, 'hue': 0.1}}}}}]},
          {'name': 'Bad', 'param': 'X', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0,
           'effects': [{}, {'rgbmasks': {'Body': {'Body': {'3': {'color': 'red'}}}}, 'post': {'Body': {'Body': {'0': {'saturation': 99}}}}}]}]}"));
        Assert.True(d.Paints("Body", "Head"));
        Assert.True(d.Paints("Body", "Head#t0_1"));
        var r = d.Resolve(new Dictionary<string, int> { ["L"] = 1, ["G"] = 25, ["B"] = 75 });
        var rgb = r.LayersOf(FieldSetting.RgbMasks, "Body", "Head");
        Assert.Equal(new[] { 1f, 0f, 0f, 1f }, rgb[0].Get("color"));
        Assert.False(rgb.ContainsKey(7)); // numbers 0–3 only
        Assert.Equal(new[] { 0f, 0f, 0f, 1f }, r.LayersOf(FieldSetting.Matcaps, "Body", "Head")[2].Get("color"));
        Assert.Equal(0f, r.LayersOf(FieldSetting.Glitter, "Body", "Head")[0].Get("brightness")[0]);
        var pp = r.LayersOf(FieldSetting.Post, "Body", "Head")[0];
        Assert.Equal(0.75f, pp.Get("saturation")[0], 3); // the brightness slider keeps the grayscale slider's field
        Assert.Equal(3.5f, pp.Get("brightness")[0], 3);
        Assert.Equal(0.05f, pp.Get("hue")[0], 3); // the short way round the colour wheel
        var bad = d.Resolve(new Dictionary<string, int> { ["X"] = 1 });
        Assert.Null(bad.LayersOf(FieldSetting.RgbMasks, "Body", "Body")?.GetValueOrDefault(3)); // malformed colour left out
        Assert.Equal(10f, bad.LayersOf(FieldSetting.Post, "Body", "Body")[0].Get("saturation")[0]); // clamped
        Assert.Null(bad.LayersOf(FieldSetting.Matcaps, "Body", "Head"));

        // FERN "Stocking" switches matcap 1 off (mix 0), "Latex Suit" matcap 3 on; a radial fades between them
        var mc = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Latex', 'param': 'T', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'matcaps': {'Body': {'Body': {'3': {'mix': [0, 0, 0, 0]}, '1': {'mix': [1, 0, 0, 0], 'color': [0.05, 0.05, 0.05, 1]}}}}},
                       {'matcaps': {'Body': {'Body': {'3': {'mix': [1, 0, 0, 0]}, '1': {'mix': [0, 0, 0, 0], 'color': [1, 1, 1, 1]}}}}}]}]}"));
        var half = mc.Resolve(new Dictionary<string, int> { ["T"] = 50 }).LayersOf(FieldSetting.Matcaps, "Body", "Body");
        Assert.Equal(new[] { 0.5f, 0f, 0f, 0f }, half[3].Get("mix"));
        Assert.Equal(new[] { 0.5f, 0f, 0f, 0f }, half[1].Get("mix"));
        Assert.Null(half[3].Get("color")); // only what the entry changes

        var toon = ToonData.FromExtras(JObject.Parse(@"{'extras': {'avatarSkinsToon': {
            'matcap': [{'index': 2}, {}],
            'rgbMask': {'mask': 5, 'maskSt': [2, 2, 0, 0], 'layers': [
                {'index': 0, 'tex': 3, 'color': [1, 0, 0, 0], 'blend': 2, 'channel': 0},
                {'index': 3, 'tex': -1, 'blend': 2, 'channel': 7}, {'index': 3}, {'index': 9}]},
            'post': {'tint': [1, 0.5, 1], 'saturation': 0.25}}}}"));
        Assert.Equal((2, 1), (toon.Matcaps[0].Index, toon.Matcaps[1].Index));
        Assert.Equal(5, toon.RgbMask.Mask);
        Assert.Equal(new[] { 2f, 2f, 0f, 0f }, toon.RgbMask.MaskSt);
        Assert.Equal(new[] { 0, 3 }, toon.RgbMask.Layers.ConvertAll(l => l.Index).ToArray()); // duplicate and 9 left out
        Assert.Equal((3, 2, 0), (toon.RgbMask.Layers[0].Tex, toon.RgbMask.Layers[0].Blend, toon.RgbMask.Layers[0].Channel));
        Assert.Equal(3, toon.RgbMask.Layers[1].Channel); // clamped
        Assert.Equal((0.25f, 1f, 0f), (toon.Post.Saturation, toon.Post.Brightness, toon.Post.Hue));
        Assert.Equal(new[] { 1f, 0.5f, 1f }, toon.Post.Tint);
        Assert.Null(ToonData.FromExtras(JObject.Parse(@"{'extras': {'avatarSkinsToon': {'rgbMask': {'layers': []}}}}")).RgbMask);
    }

    [Fact]
    public void Runtime_decals_read_from_the_material()
    {
        var dd = DecalData.FromJson(JObject.Parse(@"{'mask': 3, 'maskST': [1, 1, 0, 0], 'decals': [
            {'index': 2, 'tex': 4, 'st': [2, 2, 0, 0], 'rect': [0.1, 0.2, 0.5, 0.6], 'rot': [0.3, 0.4, 1, 0], 'tiled': true,
             'blend': 2, 'maskChannel': 1, 'color': [1, 0.5, 0.5, 1], 'alpha': 0.25, 'hue': 0.5},
            {'index': 1, 'tex': -1, 'rect': [0.5, 0.5, 0.5, 0.6], 'rot': [0, 0, 1, 0]},
            {'index': 9, 'rect': [0, 0, 1, 1]},
            {'index': 0, 'rect': 'bad'}]}"));
        Assert.Equal(3, dd.Mask);
        var l = Assert.Single(dd.Layers); // flat rectangle, number out of range and bad rect left out
        Assert.Equal((2, 4, true, 2, 1), (l.Index, l.Tex, l.Tiled, l.Blend, l.MaskChannel));
        Assert.Equal(new[] { 0.1f, 0.2f, 0.5f, 0.6f }, l.Rect);
        Assert.Equal(0.25f, l.Default.Alpha);
        Assert.Equal(0.5f, l.Default.Hue);
        Assert.Null(DecalData.FromJson(JObject.Parse("{'decals': []}")));
        Assert.Null(DecalData.FromJson(null));
        var toon = ToonData.FromExtras(JObject.Parse(@"{'extras': {'avatarSkinsToon': {'emission': [{'index': 1, 'strength': 0}, {'strength': 2}]}}}"));
        Assert.Equal(1, toon.Emissions[0].Index);
        Assert.Equal(1, toon.Emissions[1].Index); // no number: its position
    }

    [Fact]
    public void Clean_keeps_known_non_default_values()
    {
        var d = Sample();
        var c = d.Clean(new Dictionary<string, int> { ["Outfit"] = 2, ["Horns"] = 1, ["Nope"] = 1 });
        Assert.Equal(new Dictionary<string, int> { ["Outfit"] = 2 }, c);
        Assert.Empty(d.Clean(new Dictionary<string, int> { ["Outfit"] = 9 }));
        Assert.Equal(1, ExpressionData.ValueOf(d.Find("Horns"), new Dictionary<string, int> { ["Horns"] = 7 })); // out of range → default
    }

    [Fact]
    public void Settings_carry_the_menu_state()
    {
        var s = AvatarSettings.FromJson("{\"scale\": 1.1, \"expressions\": {\"Outfit\": 2, \"Odd|Name;x=1:2\": 1, \"Bad\": -3, \"Text\": \"a\"}}");
        Assert.Equal(2, s.Expr["Outfit"]);
        Assert.False(s.Expr.ContainsKey("Bad"));
        Assert.False(s.Expr.ContainsKey("Text"));
        string enc = s.Encode();
        Assert.DoesNotContain("|", enc); // the sync joins fields with |
        var back = AvatarSettings.Decode(enc);
        Assert.Equal(s.Expr, back.Expr);
        Assert.Equal(enc, back.Encode());
        Assert.False(back.IsEmpty);
        Assert.Null(AvatarSettings.FromJson("{\"expressions\": {}}").Expr);
        Assert.True(AvatarSettings.FromJson("{\"expressions\": {}}").IsEmpty);
        Assert.Null(AvatarSettings.Decode("g=1;x=garbage").Expr);
    }
}

public class ConfigReactionTests
{
    [Fact]
    public void Config_changes_map_to_what_they_need()
    {
        Assert.Equal(ConfigReaction.Active, ConfigReactions.Of("Enabled"));
        Assert.Equal(ConfigReaction.Rebuild, ConfigReactions.Of("Scale"));
        Assert.Equal(ConfigReaction.Rebuild, ConfigReactions.Of("OwnAvatar"));
        Assert.Equal(ConfigReaction.Reload, ConfigReactions.Of("Shader"));
        Assert.Equal(ConfigReaction.None, ConfigReactions.Of("Brightness")); // read live already
        Assert.True(ConfigReaction.Reload > ConfigReaction.Rebuild); // the bigger need wins
    }

    [Fact]
    public void Material_swaps_from_the_menu()
    {
        // FERN "Lace Underwear" swaps the material of the Underwear slot; a slider takes the nearer sample
        var d = ExpressionData.FromJson(JObject.Parse(@"{'controls': [
          {'name': 'Lace Underwear', 'param': 'S', 'kind': 'toggle', 'options': ['off', 'on'], 'default': 0,
           'effects': [{'materials': {'Underwear': {'Underwear': 'Underwear'}}}, {'materials': {'Underwear': {'Underwear': 'Underwear 1'}}}]},
          {'name': 'Fade', 'param': 'F', 'kind': 'radial', 'values': [0, 1], 'options': [], 'default': 0,
           'effects': [{'materials': {'Body': {'Eye L': 'Eye L'}}}, {'materials': {'Body': {'Eye L': 'EyeSL', 'Bad': 3}}}]}]}"));
        Assert.Null(d.Resolve(new Dictionary<string, int>()).MaterialOf("Body", "Body"));
        var r = d.Resolve(new Dictionary<string, int> { ["S"] = 1, ["F"] = 60 });
        Assert.Equal("Underwear 1", r.MaterialOf("Underwear", "Underwear"));
        Assert.Equal("Underwear 1", r.MaterialOf("Underwear", "Underwear#t0_1")); // tile copies use their slot's
        Assert.Equal("EyeSL", r.MaterialOf("Body", "Eye L"));
        Assert.Null(r.MaterialOf("Body", "Bad")); // not a name
        Assert.Equal("Eye L", d.Resolve(new Dictionary<string, int> { ["F"] = 40 }).MaterialOf("Body", "Eye L"));

        var js = new JObject
        {
            ["asset"] = new JObject { ["version"] = "2.0" },
            ["materials"] = new JArray
            {
                new JObject { ["name"] = "Underwear_Underwear@v0", ["extras"] = new JObject { ["avatarSkinsVariant"] =
                    new JObject { ["mesh"] = "Underwear", ["slot"] = "Underwear", ["name"] = "Underwear 1" } } },
                new JObject { ["name"] = "X", ["extras"] = new JObject { ["avatarSkinsVariant"] = new JObject { ["mesh"] = "Underwear" } } },
            },
        };
        var m = AvatarModel.FromGlb(Glb.Parse(GlbTests.Pack(js, new byte[0])));
        Assert.Equal(("Underwear", "Underwear", "Underwear 1"), (m.Materials[0].VariantMesh, m.Materials[0].VariantSlot, m.Materials[0].VariantName));
        Assert.Null(m.Materials[1].VariantName); // incomplete: an ordinary material
        Assert.Equal("Underwear\nUnderwear\nUnderwear 1", MaterialData.VariantKey("Underwear", "Underwear", "Underwear 1"));
    }
}
