using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>What one value of a menu entry sets (converter: tools/expressions.py). Mesh and slot names as in the VRM
    /// (node name, material extras.avatarSkinsSlot), blendshape weights 0–100.</summary>
    public sealed class ExpressionEffect
    {
        public readonly Dictionary<string, bool> Meshes = new Dictionary<string, bool>();
        public readonly Dictionary<string, Dictionary<string, bool>> Slots = new Dictionary<string, Dictionary<string, bool>>();
        public readonly Dictionary<string, Dictionary<string, float>> Shapes = new Dictionary<string, Dictionary<string, float>>();
        /// <summary>Local scale per transform name (0 hides a hair style, ears …).</summary>
        public readonly Dictionary<string, float> Bones = new Dictionary<string, float>();
        /// <summary>Material per mesh and slot: name of the Unity material the FX swaps in (FERN "Lace Underwear").</summary>
        public readonly Dictionary<string, Dictionary<string, string>> Materials = new Dictionary<string, Dictionary<string, string>>();
        /// <summary>Main colour per mesh and slot (without the tile suffix "#t…").</summary>
        public readonly Dictionary<string, Dictionary<string, ColorSetting>> Colors = new Dictionary<string, Dictionary<string, ColorSetting>>();
        /// <summary>Decals drawn by the shader per mesh, slot and Poiyomi decal number (0–3).</summary>
        public readonly Dictionary<string, Dictionary<string, Dictionary<int, DecalSetting>>> Decals =
            new Dictionary<string, Dictionary<string, Dictionary<int, DecalSetting>>>();
        /// <summary>Emissions per mesh, slot and Poiyomi emission number (0–3).</summary>
        public readonly Dictionary<string, Dictionary<string, Dictionary<int, EmissionSetting>>> Emissions =
            new Dictionary<string, Dictionary<string, Dictionary<int, EmissionSetting>>>();
        /// <summary>Further toon values by kind (FieldSetting.Kinds), mesh, slot and number.</summary>
        public readonly Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>> Layers =
            new Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>>();
    }

    /// <summary>Toon values at runtime that are only named numbers: colour mask layers ("rgbmasks", colour rgba by layer
    /// 0–3 = red … alpha), matcaps ("matcaps", colour and blend amounts by Poiyomi number), glitter ("glitter", brightness, number 0) and
    /// post processing ("post", hue / saturation / brightness, number 0). A menu entry only sets the fields it changes.</summary>
    public sealed class FieldSetting
    {
        public sealed class Field
        {
            public int Count = 1;
            public float Min, Max;
            public bool Hue;
        }

        public const string RgbMasks = "rgbmasks", Matcaps = "matcaps", Glitter = "glitter", Post = "post";
        private static readonly Field Rgba = new Field { Count = 4, Min = 0f, Max = 16f };

        public static readonly Dictionary<string, Dictionary<string, Field>> Kinds = new Dictionary<string, Dictionary<string, Field>>
        {
            [RgbMasks] = new Dictionary<string, Field> { ["color"] = Rgba },
            // mix = blend amounts (replace, multiply, add, screen); a matcap the menu switches off has mix 0
            [Matcaps] = new Dictionary<string, Field> 
            {
                ["color"] = Rgba, ["mix"] = Rgba,
                ["hue"] = new Field { Hue = true, Min = -100f, Max = 100f },
                ["intensity"] = new Field { Min = 0f, Max = 100f },
            },
            [Glitter] = new Dictionary<string, Field> { ["brightness"] = new Field { Min = 0f, Max = 100f } },
            [Post] = new Dictionary<string, Field>
            {
                ["hue"] = new Field { Hue = true, Min = -100f, Max = 100f },
                ["saturation"] = new Field { Min = -10f, Max = 10f },
                ["brightness"] = new Field { Min = -10f, Max = 10f },
            },
        };

        public readonly Dictionary<string, float[]> Values = new Dictionary<string, float[]>();

        /// <summary>Value of a field; null if this setting does not set it.</summary>
        public float[] Get(string field) => Values.TryGetValue(field, out var v) ? v : null;

        public static Func<JToken, FieldSetting> Reader(string kind) => t => FromJson(kind, t);

        /// <summary>Known fields of the kind; null if malformed (unknown fields are ignored).</summary>
        public static FieldSetting FromJson(string kind, JToken t)
        {
            if (!(t is JObject o) || !Kinds.TryGetValue(kind, out var fields))
                return null;
            var res = new FieldSetting();
            foreach (var f in fields)
            {
                var tok = o[f.Key];
                if (tok == null)
                    continue;
                var v = new float[f.Value.Count];
                if (f.Value.Count == 1 && ColorSetting.IsNumber(tok))
                    v[0] = Math.Max(f.Value.Min, Math.Min((float)tok, f.Value.Max));
                else if (!ColorSetting.Floats(tok, v, f.Value.Min, f.Value.Max))
                    return null;
                if (f.Value.Hue)
                    v[0] = ColorSetting.Wrap(v[0]);
                res.Values[f.Key] = v;
            }
            return res;
        }

        public static Func<FieldSetting, FieldSetting, float, FieldSetting> Lerper(string kind)
        {
            Kinds.TryGetValue(kind, out var fields);
            return (a, b, t) =>
            {
                var res = new FieldSetting();
                foreach (var kv in a.Values)
                {
                    var bv = b.Get(kv.Key);
                    var v = (float[])kv.Value.Clone();
                    if (bv != null && bv.Length == v.Length)
                    {
                        bool hue = fields != null && fields.TryGetValue(kv.Key, out var f) && f.Hue;
                        for (int i = 0; i < v.Length; i++)
                            v[i] = hue ? ColorSetting.LerpHue(v[i], bv[i], t) : v[i] + (bv[i] - v[i]) * t;
                    }
                    res.Values[kv.Key] = v;
                }
                return res;
            };
        }

        /// <summary>a with the fields b sets taken from b. own: what that entry sets at its default (see ColorMix).</summary>
        public static FieldSetting Overlay(FieldSetting a, FieldSetting b, FieldSetting own)
        {
            var res = new FieldSetting();
            foreach (var kv in a.Values)
                res.Values[kv.Key] = kv.Value;
            foreach (var kv in b.Values)
            {
                float[] cur = a.Get(kv.Key), was = own?.Get(kv.Key);
                res.Values[kv.Key] = cur == null || was == null ? kv.Value
                    : kv.Key == "color" ? ColorMix.Color(cur, was, kv.Value)
                    : kv.Key == "hue" ? new[] { ColorMix.Hue(cur[0], was[0], kv.Value[0]) }
                    : ColorMix.Each(cur, was, kv.Value);
            }
            return res;
        }
    }

    /// <summary>A decal at runtime: fade 0–1, colour rgba, hue shift 0–1 (effects "decals", extras.avatarSkinsDecals).
    /// Set: which fields a menu entry sets (the others stay as they are).</summary>
    public sealed class DecalSetting
    {
        public const int AlphaF = 1, ColorF = 2, HueF = 4, All = 7;
        public int Set;
        public float Alpha = 1f, Hue;
        public float[] Color = { 1, 1, 1, 1 };

        public bool Has(int f) => (Set & f) != 0;

        public static DecalSetting FromJson(JToken t)
        {
            if (!(t is JObject o))
                return null;
            var d = new DecalSetting();
            if (ColorSetting.IsNumber(o["alpha"]))
            {
                d.Alpha = Math.Max(0f, Math.Min((float)o["alpha"], 1f));
                d.Set |= AlphaF;
            }
            if (ColorSetting.IsNumber(o["hue"]))
            {
                d.Hue = ColorSetting.Wrap((float)o["hue"]);
                d.Set |= HueF;
            }
            if (!ColorSetting.Floats(o["color"], d.Color, 0f, 16f))
                return null;
            if (o["color"] != null)
                d.Set |= ColorF;
            return d;
        }

        public static DecalSetting Lerp(DecalSetting a, DecalSetting b, float t)
        {
            var d = new DecalSetting { Set = a.Set, Alpha = a.Alpha + (b.Alpha - a.Alpha) * t, Hue = ColorSetting.LerpHue(a.Hue, b.Hue, t) };
            for (int i = 0; i < 4; i++)
                d.Color[i] = a.Color[i] + (b.Color[i] - a.Color[i]) * t;
            return d;
        }

        /// <summary>a with the fields b sets taken from b. own: what that entry sets at its default (see ColorMix).</summary>
        public static DecalSetting Overlay(DecalSetting a, DecalSetting b, DecalSetting own)
        {
            if (own != null)
                b = new DecalSetting
                {
                    Set = b.Set,
                    Alpha = (a.Set & own.Set & AlphaF) != 0 ? ColorMix.Number(a.Alpha, own.Alpha, b.Alpha) : b.Alpha,
                    Hue = (a.Set & own.Set & HueF) != 0 ? ColorMix.Hue(a.Hue, own.Hue, b.Hue) : b.Hue,
                    Color = (a.Set & own.Set & ColorF) != 0 ? ColorMix.Color(a.Color, own.Color, b.Color) : b.Color,
                };
            var d = new DecalSetting { Set = a.Set | b.Set, Alpha = b.Has(AlphaF) ? b.Alpha : a.Alpha, Hue = b.Has(HueF) ? b.Hue : a.Hue };
            Array.Copy(b.Has(ColorF) ? b.Color : a.Color, d.Color, 4);
            return d;
        }
    }

    /// <summary>An emission at runtime: colour rgb (0–1), strength, hue shift 0–1 (effects "emissions").
    /// Set: which fields a menu entry sets.</summary>
    public sealed class EmissionSetting
    {
        public const int ColorF = 1, StrengthF = 2, HueF = 4;
        public const float MaxStrength = 4f;
        public int Set;
        public float Strength, Hue;
        public float[] Color = { 1, 1, 1 };

        public bool Has(int f) => (Set & f) != 0;

        public static EmissionSetting FromJson(JToken t)
        {
            if (!(t is JObject o))
                return null;
            var e = new EmissionSetting();
            if (ColorSetting.IsNumber(o["strength"]))
            {
                e.Strength = Math.Max(0f, Math.Min((float)o["strength"], MaxStrength));
                e.Set |= StrengthF;
            }
            if (ColorSetting.IsNumber(o["hue"]))
            {
                e.Hue = ColorSetting.Wrap((float)o["hue"]);
                e.Set |= HueF;
            }
            if (!ColorSetting.Floats(o["color"], e.Color, 0f, 1f))
                return null;
            if (o["color"] != null)
                e.Set |= ColorF;
            return e;
        }

        public static EmissionSetting Lerp(EmissionSetting a, EmissionSetting b, float t)
        {
            var e = new EmissionSetting { Set = a.Set, Strength = a.Strength + (b.Strength - a.Strength) * t, Hue = ColorSetting.LerpHue(a.Hue, b.Hue, t) };
            for (int i = 0; i < 3; i++)
                e.Color[i] = a.Color[i] + (b.Color[i] - a.Color[i]) * t;
            return e;
        }

        public static EmissionSetting Overlay(EmissionSetting a, EmissionSetting b, EmissionSetting own)
        {
            if (own != null)
                b = new EmissionSetting
                {
                    Set = b.Set,
                    Strength = (a.Set & own.Set & StrengthF) != 0 ? ColorMix.Number(a.Strength, own.Strength, b.Strength) : b.Strength,
                    Hue = (a.Set & own.Set & HueF) != 0 ? ColorMix.Hue(a.Hue, own.Hue, b.Hue) : b.Hue,
                    Color = (a.Set & own.Set & ColorF) != 0 ? ColorMix.Color(a.Color, own.Color, b.Color) : b.Color,
                };
            var e = new EmissionSetting
            {
                Set = a.Set | b.Set, Strength = b.Has(StrengthF) ? b.Strength : a.Strength, Hue = b.Has(HueF) ? b.Hue : a.Hue,
            };
            Array.Copy(b.Has(ColorF) ? b.Color : a.Color, e.Color, 3);
            return e;
        }
    }

    /// <summary>Main colour of a material at runtime (shader AvatarSkins/Toon): hue shift 0–1, tint rgb, Poiyomi colour
    /// adjust (gamma, saturation, brightness). Effects "colors" and material extras.avatarSkinsColor. A menu entry only
    /// sets the fields it changes (Set): "adjust" as a whole or "gamma" / "saturation" / "brightness" alone.</summary>
    public sealed class ColorSetting
    {
        public const int HueF = 1, TintF = 2, GammaF = 4, SaturationF = 8, BrightnessF = 16, AlphaF = 32, All = 63;
        public int Set;
        public float Hue;
        /// <summary>Poiyomi _AlphaMod: added to the texture alpha (FERN "Lenses Dark").</summary>
        public float AlphaMod;
        public float[] Tint = { 1, 1, 1 };
        public float[] Adjust = { 1, 0, 0 };

        public bool Has(int f) => (Set & f) != 0;

        public static ColorSetting FromJson(JToken t)
        {
            if (!(t is JObject o))
                return null;
            var c = new ColorSetting();
            if (IsNumber(o["hue"]))
            {
                c.Hue = Wrap((float)o["hue"]);
                c.Set |= HueF;
            }
            if (!Triple(o["tint"], c.Tint, 0f, 4f) | !Triple(o["adjust"], c.Adjust, -10f, 10f))
                return null;
            if (o["tint"] != null)
                c.Set |= TintF;
            if (o["adjust"] != null)
                c.Set |= GammaF | SaturationF | BrightnessF;
            string[] parts = { "gamma", "saturation", "brightness" };
            for (int i = 0; i < 3; i++)
                if (IsNumber(o[parts[i]]))
                {
                    c.Adjust[i] = Math.Max(-10f, Math.Min((float)o[parts[i]], 10f));
                    c.Set |= GammaF << i;
                }
            if (IsNumber(o["alphaMod"]))
            {
                c.AlphaMod = Math.Max(-1f, Math.Min((float)o["alphaMod"], 1f));
                c.Set |= AlphaF;
            }
            return c;
        }

        internal static bool IsNumber(JToken t) => t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer);

        private static bool Triple(JToken t, float[] into, float min, float max) => Floats(t, into, min, max);

        /// <summary>Reads as many numbers as into has (missing token: keep the defaults); false if malformed.</summary>
        internal static bool Floats(JToken t, float[] into, float min, float max)
        {
            if (t == null)
                return true;
            if (!(t is JArray a) || a.Count < into.Length)
                return false;
            for (int i = 0; i < into.Length; i++)
            {
                if (!IsNumber(a[i]))
                    return false;
                into[i] = Math.Max(min, Math.Min((float)a[i], max));
            }
            return true;
        }

        public static float Wrap(float h) => h - (float)Math.Floor(h);

        /// <summary>Hue blend the short way round the colour wheel.</summary>
        public static float LerpHue(float a, float b, float t)
        {
            float d = Wrap(b - a);
            if (d > 0.5f)
                d -= 1f;
            return Wrap(a + d * t);
        }

        /// <summary>Blend for sliders: hue the short way round the colour wheel, the rest linear.</summary>
        public static ColorSetting Lerp(ColorSetting a, ColorSetting b, float t)
        {
            var c = new ColorSetting { Set = a.Set, Hue = LerpHue(a.Hue, b.Hue, t), AlphaMod = a.AlphaMod + (b.AlphaMod - a.AlphaMod) * t };
            for (int i = 0; i < 3; i++)
            {
                c.Tint[i] = a.Tint[i] + (b.Tint[i] - a.Tint[i]) * t;
                c.Adjust[i] = a.Adjust[i] + (b.Adjust[i] - a.Adjust[i]) * t;
            }
            return c;
        }

        /// <summary>a with the fields b sets taken from b. own: what that entry sets at its default (see ColorMix).</summary>
        public static ColorSetting Overlay(ColorSetting a, ColorSetting b, ColorSetting own)
        {
            if (own != null)
            {
                int both = a.Set & own.Set;
                b = new ColorSetting
                {
                    Set = b.Set,
                    Hue = (both & HueF) != 0 ? ColorMix.Hue(a.Hue, own.Hue, b.Hue) : b.Hue,
                    AlphaMod = (both & AlphaF) != 0 ? ColorMix.Number(a.AlphaMod, own.AlphaMod, b.AlphaMod) : b.AlphaMod,
                    Tint = (both & TintF) != 0 ? ColorMix.Color(a.Tint, own.Tint, b.Tint) : b.Tint,
                    Adjust = (float[])b.Adjust.Clone(),
                };
                for (int i = 0; i < 3; i++)
                    if ((both & (GammaF << i)) != 0)
                        b.Adjust[i] = ColorMix.Number(a.Adjust[i], own.Adjust[i], b.Adjust[i]);
            }
            var c = new ColorSetting { Set = a.Set | b.Set, Hue = b.Has(HueF) ? b.Hue : a.Hue, AlphaMod = b.Has(AlphaF) ? b.AlphaMod : a.AlphaMod };
            Array.Copy(b.Has(TintF) ? b.Tint : a.Tint, c.Tint, 3);
            for (int i = 0; i < 3; i++)
                c.Adjust[i] = b.Has(GammaF << i) ? b.Adjust[i] : a.Adjust[i];
            return c;
        }
    }

    /// <summary>A menu entry of the avatar: toggle (options off/on) or choice.</summary>
    public sealed class ExpressionControl
    {
        public string Name = "", Path = "", Param = "", Kind = "toggle";
        public string[] Options = new string[0];
        public int Default;
        /// <summary>Image index in the VRM (-1 = none): the entry's icon, for a choice the icon of its submenu.</summary>
        public int Icon = -1;
        /// <summary>Image index per value of a choice (-1 = none).</summary>
        public int[] OptionIcons = new int[0];
        public readonly List<ExpressionEffect> Effects = new List<ExpressionEffect>();
        /// <summary>Slider: parameter values (0–1, ascending) at which the effects were evaluated.</summary>
        public float[] Samples = new float[0];
        /// <summary>Toggle/choice: VRChat parameter value of each option (for the VRChat import), empty if unknown.</summary>
        public float[] ParamValues = new float[0];

        public bool IsToggle => Kind == "toggle";
        /// <summary>Slider (VRChat radial puppet): value 0–100 percent, effects interpolated between the samples.</summary>
        public bool IsRadial => Kind == "radial";
        /// <summary>Number of values: options of a toggle/choice, 101 steps for a slider.</summary>
        public int Count => IsRadial ? ExpressionData.RadialSteps + 1 : Effects.Count;
    }

    /// <summary>Result for a state: what each mesh, slot and blendshape is set to (only what a menu entry touches).</summary>
    public sealed class ExpressionResult
    {
        public readonly Dictionary<string, bool> Meshes = new Dictionary<string, bool>();
        public readonly Dictionary<string, Dictionary<string, bool>> Slots = new Dictionary<string, Dictionary<string, bool>>();
        public readonly Dictionary<string, Dictionary<string, float>> Shapes = new Dictionary<string, Dictionary<string, float>>();

        public readonly Dictionary<string, float> Bones = new Dictionary<string, float>();
        public readonly Dictionary<string, Dictionary<string, string>> Materials = new Dictionary<string, Dictionary<string, string>>();
        public readonly Dictionary<string, Dictionary<string, ColorSetting>> Colors = new Dictionary<string, Dictionary<string, ColorSetting>>();
        public readonly Dictionary<string, Dictionary<string, Dictionary<int, DecalSetting>>> Decals =
            new Dictionary<string, Dictionary<string, Dictionary<int, DecalSetting>>>();
        public readonly Dictionary<string, Dictionary<string, Dictionary<int, EmissionSetting>>> Emissions =
            new Dictionary<string, Dictionary<string, Dictionary<int, EmissionSetting>>>();
        public readonly Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>> Layers =
            new Dictionary<string, Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>>();

        /// <summary>Material name a menu entry puts on the slot (tile copies use their slot's); null if none does.</summary>
        public string MaterialOf(string mesh, string slot) => Of(Materials, mesh, slot);

        /// <summary>Toon values of one kind (FieldSetting.Kinds) of a slot by number; null if no menu entry sets them.</summary>
        public Dictionary<int, FieldSetting> LayersOf(string kind, string mesh, string slot) =>
            Layers.TryGetValue(kind, out var d) ? Of(d, mesh, slot) : null;

        /// <summary>Decals of a slot by number (tile copies use their slot's); null if no menu entry sets them.</summary>
        public Dictionary<int, DecalSetting> DecalsOf(string mesh, string slot) => Of(Decals, mesh, slot);

        /// <summary>Emissions of a slot by number; null if no menu entry sets them.</summary>
        public Dictionary<int, EmissionSetting> EmissionsOf(string mesh, string slot) => Of(Emissions, mesh, slot);

        private static T Of<T>(Dictionary<string, Dictionary<string, T>> d, string mesh, string slot) where T : class =>
            slot != null && d.TryGetValue(mesh, out var m) && m.TryGetValue(ExpressionData.BaseSlot(slot), out var v) ? v : null;

        /// <summary>Colour of a slot; tile copies ("H#t0_1") use their slot's colour. Null if no menu entry sets it.</summary>
        public ColorSetting ColorOf(string mesh, string slot) =>
            slot != null && Colors.TryGetValue(mesh, out var d) && d.TryGetValue(ExpressionData.BaseSlot(slot), out var c) ? c : null;

        public bool SlotVisible(string mesh, string slot, bool fallback = true) =>
            Slots.TryGetValue(mesh, out var s) && s.TryGetValue(slot, out bool v) ? v : fallback;
    }

    /// <summary>The avatar's in-game menu (task 003) from extras.avatarSkins.expressions.</summary>
    public sealed class ExpressionData
    {
        public const int MaxControls = 256;
        public readonly List<ExpressionControl> Controls = new List<ExpressionControl>();
        /// <summary>Icon (image index) per submenu path ("Clothes / Upper").</summary>
        public readonly Dictionary<string, int> Icons = new Dictionary<string, int>();

        /// <summary>State below all entries: defaults that several entries share (task 028; empty in older files).</summary>
        public ExpressionEffect Base = new ExpressionEffect();

        public bool IsEmpty => Controls.Count == 0;

        public static ExpressionData FromJson(JToken token)
        {
            var d = new ExpressionData();
            if (!(token?["controls"] is JArray arr))
                return d;
            foreach (var t in arr)
            {
                if (!(t is JObject o) || d.Controls.Count >= MaxControls)
                    continue;
                var c = new ExpressionControl
                {
                    Name = (string)o["name"] ?? "",
                    Path = (string)o["path"] ?? "",
                    Param = (string)o["param"] ?? "",
                    Kind = (string)o["kind"] ?? "toggle",
                    Default = (int?)o["default"] ?? 0,
                    Icon = IntOr(o["icon"], -1),
                };
                if (o["option_icons"] is JArray oi)
                {
                    c.OptionIcons = new int[oi.Count];
                    for (int i = 0; i < oi.Count; i++)
                        c.OptionIcons[i] = IntOr(oi[i], -1);
                }
                if (o["options"] is JArray opts)
                {
                    c.Options = new string[opts.Count];
                    for (int i = 0; i < opts.Count; i++)
                        c.Options[i] = (string)opts[i] ?? "";
                }
                if (o["effects"] is JArray effs)
                    foreach (var e in effs)
                        c.Effects.Add(ReadEffect(e as JObject));
                if (c.IsRadial)
                {
                    if (!(o["values"] is JArray vals) || !ReadSamples(vals, out c.Samples) || c.Samples.Length != c.Effects.Count)
                        continue;
                }
                else if (c.Options.Length != c.Effects.Count)
                    continue;
                else if (o["values"] is JArray pv && ReadNumbers(pv, out float[] nums) && nums.Length == c.Options.Length)
                    c.ParamValues = nums;
                if (c.Param.Length == 0 || c.Effects.Count < 2)
                    continue;
                c.Default = Math.Max(0, Math.Min(c.Default, c.Count - 1));
                d.Controls.Add(c);
            }
            d.Base = ReadEffect(token["base"] as JObject);
            if (token["icons"] is JObject icons)
                foreach (var p in icons.Properties())
                {
                    int i = IntOr(p.Value, -1);
                    if (i >= 0)
                        d.Icons[p.Name] = i;
                }
            return d;
        }

        public const int RadialSteps = 100;

        private static bool ReadNumbers(JArray vals, out float[] res)
        {
            res = new float[vals.Count];
            for (int i = 0; i < vals.Count; i++)
            {
                if (vals[i].Type != JTokenType.Float && vals[i].Type != JTokenType.Integer && vals[i].Type != JTokenType.Boolean)
                    return false;
                res[i] = vals[i].Type == JTokenType.Boolean ? ((bool)vals[i] ? 1f : 0f) : (float)vals[i];
            }
            return true;
        }

        private static bool ReadSamples(JArray vals, out float[] samples)
        {
            samples = new float[vals.Count];
            for (int i = 0; i < vals.Count; i++)
            {
                if (vals[i].Type != JTokenType.Float && vals[i].Type != JTokenType.Integer)
                    return false;
                samples[i] = (float)vals[i];
                if (samples[i] < 0f || samples[i] > 1f || (i > 0 && samples[i] <= samples[i - 1]))
                    return false;
            }
            return true;
        }

        /// <summary>What a value sets: the effect of a toggle/choice value; for a slider (value in percent) blendshapes
        /// and scales interpolated between the neighbouring samples, on/off from the nearer one.</summary>
        public static ExpressionEffect EffectAt(ExpressionControl c, int value)
        {
            if (!c.IsRadial)
                return c.Effects[value];
            float x = value / (float)RadialSteps;
            int i = 0;
            while (i < c.Samples.Length - 2 && x > c.Samples[i + 1])
                i++;
            float a = c.Samples[i], b = c.Samples[i + 1];
            float t = x <= a ? 0f : x >= b ? 1f : (x - a) / (b - a);
            var lo = c.Effects[i];
            var hi = c.Effects[i + 1];
            if (t <= 0f)
                return lo;
            if (t >= 1f)
                return hi;
            var near = t < 0.5f ? lo : hi;
            var e = new ExpressionEffect();
            foreach (var kv in near.Meshes)
                e.Meshes[kv.Key] = kv.Value;
            foreach (var m in near.Slots)
                e.Slots[m.Key] = new Dictionary<string, bool>(m.Value);
            foreach (var m in near.Materials)
                e.Materials[m.Key] = new Dictionary<string, string>(m.Value);
            foreach (var m in lo.Shapes)
            {
                var d = new Dictionary<string, float>();
                hi.Shapes.TryGetValue(m.Key, out var h);
                foreach (var kv in m.Value)
                    d[kv.Key] = h != null && h.TryGetValue(kv.Key, out float hv) ? kv.Value + (hv - kv.Value) * t : kv.Value;
                e.Shapes[m.Key] = d;
            }
            foreach (var kv in lo.Bones)
                e.Bones[kv.Key] = hi.Bones.TryGetValue(kv.Key, out float hv) ? kv.Value + (hv - kv.Value) * t : kv.Value;
            foreach (var m in lo.Colors)
            {
                var d = new Dictionary<string, ColorSetting>();
                hi.Colors.TryGetValue(m.Key, out var h);
                foreach (var kv in m.Value)
                    d[kv.Key] = h != null && h.TryGetValue(kv.Key, out var hc) ? ColorSetting.Lerp(kv.Value, hc, t) : kv.Value;
                e.Colors[m.Key] = d;
            }
            LerpNumbered(lo.Decals, hi.Decals, e.Decals, t, DecalSetting.Lerp);
            LerpNumbered(lo.Emissions, hi.Emissions, e.Emissions, t, EmissionSetting.Lerp);
            foreach (var kv in lo.Layers)
            {
                hi.Layers.TryGetValue(kv.Key, out var h);
                var into = new Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>();
                LerpNumbered(kv.Value, h ?? new Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>(), into, t,
                    FieldSetting.Lerper(kv.Key));
                e.Layers[kv.Key] = into;
            }
            return e;
        }

        private static void LerpNumbered<T>(Dictionary<string, Dictionary<string, Dictionary<int, T>>> lo,
            Dictionary<string, Dictionary<string, Dictionary<int, T>>> hi, Dictionary<string, Dictionary<string, Dictionary<int, T>>> into,
            float t, Func<T, T, float, T> lerp)
        {
            foreach (var m in lo)
            {
                hi.TryGetValue(m.Key, out var hm);
                var slots = new Dictionary<string, Dictionary<int, T>>();
                foreach (var s in m.Value)
                {
                    Dictionary<int, T> hs = null;
                    hm?.TryGetValue(s.Key, out hs);
                    var d = new Dictionary<int, T>();
                    foreach (var kv in s.Value)
                        d[kv.Key] = hs != null && hs.TryGetValue(kv.Key, out var hv) ? lerp(kv.Value, hv, t) : kv.Value;
                    slots[s.Key] = d;
                }
                into[m.Key] = slots;
            }
        }

        private static void ReadNumbered<T>(JToken token, Dictionary<string, Dictionary<string, Dictionary<int, T>>> into,
            Func<JToken, T> read) where T : class
        {
            if (!(token is JObject meshes))
                return;
            foreach (var m in meshes.Properties())
            {
                if (!(m.Value is JObject slots))
                    continue;
                var ms = new Dictionary<string, Dictionary<int, T>>();
                foreach (var s in slots.Properties())
                {
                    if (!(s.Value is JObject nums))
                        continue;
                    var d = new Dictionary<int, T>();
                    foreach (var p in nums.Properties())
                    {
                        var v = read(p.Value);
                        if (v != null && int.TryParse(p.Name, out int n) && n >= 0 && n < 4)
                            d[n] = v;
                    }
                    ms[s.Name] = d;
                }
                into[m.Name] = ms;
            }
        }

        private static void MergeNumbered<T>(Dictionary<string, Dictionary<string, Dictionary<int, T>>> from,
            Dictionary<string, Dictionary<string, Dictionary<int, T>>> into, Dictionary<string, Dictionary<string, Dictionary<int, T>>> own,
            Func<T, T, T, T> overlay) where T : class
        {
            foreach (var m in from)
            {
                if (!into.TryGetValue(m.Key, out var ms))
                    into[m.Key] = ms = new Dictionary<string, Dictionary<int, T>>();
                foreach (var s in m.Value)
                {
                    if (!ms.TryGetValue(s.Key, out var d))
                        ms[s.Key] = d = new Dictionary<int, T>();
                    foreach (var kv in s.Value)
                        d[kv.Key] = d.TryGetValue(kv.Key, out var prev) ? overlay(prev, kv.Value, Own(Own(own, m.Key, s.Key), kv.Key)) : kv.Value;
                }
            }
        }

        private static T Own<T>(Dictionary<string, Dictionary<string, T>> d, string mesh, string slot) where T : class =>
            d != null && d.TryGetValue(mesh, out var m) && m.TryGetValue(slot, out var v) ? v : null;

        private static T Own<T>(Dictionary<int, T> d, int number) where T : class => d != null && d.TryGetValue(number, out var v) ? v : null;

        private static int IntOr(JToken t, int fallback)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float))
                return fallback;
            int v = (int)t;
            return v >= 0 ? v : fallback;
        }

        /// <summary>Icon of a choice value, -1 if none.</summary>
        public static int OptionIcon(ExpressionControl c, int value) =>
            value >= 0 && value < c.OptionIcons.Length ? c.OptionIcons[value] : -1;

        private static ExpressionEffect ReadEffect(JObject o)
        {
            var e = new ExpressionEffect();
            if (o == null)
                return e;
            if (o["meshes"] is JObject meshes)
                foreach (var p in meshes.Properties())
                    e.Meshes[p.Name] = (bool?)p.Value ?? true;
            if (o["slots"] is JObject slots)
                foreach (var m in slots.Properties())
                    if (m.Value is JObject so)
                    {
                        var d = new Dictionary<string, bool>();
                        foreach (var p in so.Properties())
                            d[p.Name] = (bool?)p.Value ?? true;
                        e.Slots[m.Name] = d;
                    }
            if (o["materials"] is JObject materials)
                foreach (var m in materials.Properties())
                    if (m.Value is JObject so)
                    {
                        var d = new Dictionary<string, string>();
                        foreach (var p in so.Properties())
                            if (p.Value.Type == JTokenType.String)
                                d[p.Name] = (string)p.Value;
                        e.Materials[m.Name] = d;
                    }
            if (o["shapes"] is JObject shapes)
                foreach (var m in shapes.Properties())
                    if (m.Value is JObject so)
                    {
                        var d = new Dictionary<string, float>();
                        foreach (var p in so.Properties())
                            d[p.Name] = Math.Max(0f, Math.Min((float?)p.Value ?? 0f, 100f));
                        e.Shapes[m.Name] = d;
                    }
            if (o["colors"] is JObject colors)
                foreach (var m in colors.Properties())
                    if (m.Value is JObject so)
                    {
                        var d = new Dictionary<string, ColorSetting>();
                        foreach (var p in so.Properties())
                        {
                            var c = ColorSetting.FromJson(p.Value);
                            if (c != null)
                                d[p.Name] = c;
                        }
                        e.Colors[m.Name] = d;
                    }
            if (o["bones"] is JObject bones)
                foreach (var p in bones.Properties())
                    if (p.Value.Type == JTokenType.Float || p.Value.Type == JTokenType.Integer)
                        e.Bones[p.Name] = Math.Max(0f, Math.Min((float)p.Value, MaxBoneScale));
            ReadNumbered(o["decals"], e.Decals, DecalSetting.FromJson);
            ReadNumbered(o["emissions"], e.Emissions, EmissionSetting.FromJson);
            foreach (var kind in FieldSetting.Kinds.Keys)
                if (o[kind] is JObject)
                {
                    var d = new Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>();
                    ReadNumbered(o[kind], d, FieldSetting.Reader(kind));
                    e.Layers[kind] = d;
                }
            return e;
        }

        public const float MaxBoneScale = 10f;

        /// <summary>Slot name without the suffix of a split-off UV tile ("H#t0_1" → "H").</summary>
        public static string BaseSlot(string slot)
        {
            int i = slot.LastIndexOf("#t", StringComparison.Ordinal);
            return i > 0 ? slot.Substring(0, i) : slot;
        }

        /// <summary>True if a menu entry sets colour, decals, emission or other toon values of the slot (it needs its own material copy);
        /// tile copies ("H#t0_1") count as their slot.</summary>
        public bool Paints(string mesh, string slot)
        {
            slot = BaseSlot(slot);
            foreach (var c in Controls)
                foreach (var e in c.Effects)
                {
                    if (Has(e.Colors, mesh, slot) || Has(e.Decals, mesh, slot) || Has(e.Emissions, mesh, slot))
                        return true;
                    foreach (var kind in e.Layers.Values)
                        if (Has(kind, mesh, slot))
                            return true;
                }
            return false;
        }

        private static bool Has<T>(Dictionary<string, Dictionary<string, T>> d, string mesh, string slot) =>
            d.TryGetValue(mesh, out var m) && m.ContainsKey(slot);

        public ExpressionControl Find(string param)
        {
            foreach (var c in Controls)
                if (c.Param == param)
                    return c;
            return null;
        }

        /// <summary>Value index of a control in a state (parameter → index); default if missing or out of range.</summary>
        public static int ValueOf(ExpressionControl c, IDictionary<string, int> state) =>
            state != null && state.TryGetValue(c.Param, out int v) && v >= 0 && v < c.Count ? v : c.Default;

        /// <summary>Applies the effects of all controls: first those at their default, then the changed ones over them, each in
        /// menu order (later ones win). So an entry nobody touched never undoes a changed one, and sliders that share a
        /// colour (hue, saturation, brightness) work together (ColorMix).</summary>
        public ExpressionResult Resolve(IDictionary<string, int> state)
        {
            var r = new ExpressionResult();
            var at = Controls.Select(c => new { Control = c, Value = ValueOf(c, state) }).ToList();
            var steps = new[] { new { Effect = Base, Own = (ExpressionEffect)null } }
                .Concat(at.Where(x => x.Value == x.Control.Default).Select(x => new { Effect = EffectAt(x.Control, x.Value), Own = (ExpressionEffect)null }))
                .Concat(at.Where(x => x.Value != x.Control.Default).Select(x => new { Effect = EffectAt(x.Control, x.Value), Own = EffectAt(x.Control, x.Control.Default) }));
            foreach (var step in steps)
            {
                ExpressionEffect e = step.Effect, own = step.Own;
                foreach (var kv in e.Meshes)
                    r.Meshes[kv.Key] = kv.Value;
                foreach (var m in e.Slots)
                {
                    if (!r.Slots.TryGetValue(m.Key, out var d))
                        r.Slots[m.Key] = d = new Dictionary<string, bool>();
                    foreach (var kv in m.Value)
                        d[kv.Key] = kv.Value;
                }
                foreach (var kv in e.Bones)
                    r.Bones[kv.Key] = kv.Value;
                foreach (var m in e.Materials)
                {
                    if (!r.Materials.TryGetValue(m.Key, out var d))
                        r.Materials[m.Key] = d = new Dictionary<string, string>();
                    foreach (var kv in m.Value)
                        d[kv.Key] = kv.Value;
                }
                foreach (var m in e.Colors)
                {
                    if (!r.Colors.TryGetValue(m.Key, out var d))
                        r.Colors[m.Key] = d = new Dictionary<string, ColorSetting>();
                    foreach (var kv in m.Value)
                        d[kv.Key] = d.TryGetValue(kv.Key, out var old) ? ColorSetting.Overlay(old, kv.Value, Own(own?.Colors, m.Key, kv.Key)) : kv.Value;
                }
                MergeNumbered(e.Decals, r.Decals, own?.Decals, DecalSetting.Overlay);
                MergeNumbered(e.Emissions, r.Emissions, own?.Emissions, EmissionSetting.Overlay);
                foreach (var kv in e.Layers)
                {
                    if (!r.Layers.TryGetValue(kv.Key, out var into))
                        r.Layers[kv.Key] = into = new Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>>();
                    Dictionary<string, Dictionary<string, Dictionary<int, FieldSetting>>> was = null;
                    own?.Layers.TryGetValue(kv.Key, out was);
                    MergeNumbered(kv.Value, into, was, FieldSetting.Overlay);
                }
                foreach (var m in e.Shapes)
                {
                    if (!r.Shapes.TryGetValue(m.Key, out var d))
                        r.Shapes[m.Key] = d = new Dictionary<string, float>();
                    foreach (var kv in m.Value)
                        d[kv.Key] = kv.Value;
                }
            }
            return r;
        }

        /// <summary>Keeps only known controls and valid values (also against nonsense from other players).</summary>
        public Dictionary<string, int> Clean(IDictionary<string, int> state)
        {
            var res = new Dictionary<string, int>();
            if (state == null)
                return res;
            foreach (var c in Controls)
                if (state.TryGetValue(c.Param, out int v) && v >= 0 && v < c.Count && v != c.Default)
                    res[c.Param] = v;
            return res;
        }
    }
}
