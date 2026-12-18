using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>Toon shader values from extras.avatarSkinsToon of a glTF material (see tools/toon_params.py).</summary>
    public sealed class ToonData
    {
        public const string ExtrasKey = "avatarSkinsToon";
        public const int MaxRim = 2, MaxMatcap = 4, MaxEmission = 2;

        public sealed class Rim
        {
            public float[] Color = { 1, 1, 1, 1 };
            public float Width = 0.8f, Sharpness = 0.25f, Brightness = 1, BaseMix, Blend = 1, Power = 1;
            public int Mask = -1;

            /// <summary>Blend mode as in Poiyomi: 0 add, 1 replace, 2 multiply, 3 mixed, 4 screen.</summary>
            public int Mode;

            /// <summary>Value for the shader's "on" slot: 0 = off, 1 + mode (old shaders treat every value ≥ 0.5 as add).</summary>
            public float ShaderOn => 1 + Mode;
        }

        public sealed class Matcap
        {
            public int Tex = -1, Mask = -1;
            /// <summary>Poiyomi matcap number 0–3 (key of the menu effects).</summary>
            public int Index;
            public float[] Color = { 1, 1, 1, 1 };
            public float Intensity = 1, Border = 0.43f, Replace, Multiply, Add, Screen, AddToLight, Emission, BaseMix, Hue;
        }

        public sealed class Emission
        {
            public int Map = -1, Mask = -1;
            /// <summary>Poiyomi emission number 0–3 (key of the menu effects).</summary>
            public int Index;
            public float[] Color = { 1, 1, 1, 1 };
            public float Strength, Hue;
            public bool BaseColor, Replace;
            public float[] Pan = { 0, 0 }, MaskPan = { 0, 0 };
            /// <summary>Tiling and offset of map and mask.</summary>
            public float[] MapSt = { 1, 1, 0, 0 }, MaskSt = { 1, 1, 0, 0 };
            /// <summary>Blinking: smallest and largest factor, speed, time offset.</summary>
            public float[] Blink = { 1, 1, 0, 0 };
            /// <summary>Light based: factor in the dark and in the light, brightness where it starts and ends.</summary>
            public float[] LightBased = { 1, 1, 0, 1 };
        }

        public sealed class GlitterData
        {
            public int Mask = -1;
            public float[] Color = { 1, 1, 1, 1 };
            public float Frequency = 300, Size = 0.3f, Brightness = 1, SurfaceColor, Bias = 0.8f, Jitter = 1, Angle = 90;
            public float[] MinMaxSize = { 0.1f, 0.5f };
        }

        /// <summary>Poiyomi RGBA colour masking: per layer colour × texture blended onto the base colour where its
        /// channel of the mask is set.</summary>
        public sealed class RgbMaskData
        {
            public const int MaxLayers = 4;
            public int Mask = -1;
            public float[] MaskSt = { 1, 1, 0, 0 };
            public readonly List<RgbLayer> Layers = new List<RgbLayer>();
        }

        public sealed class RgbLayer
        {
            /// <summary>0 red, 1 green, 2 blue, 3 alpha (key of the menu effects).</summary>
            public int Index;
            public int Tex = -1, Blend, Channel;
            public float[] St = { 1, 1, 0, 0 };
            public float[] Color = { 1, 1, 1, 1 };
        }

        /// <summary>Part of Poiyomi's post processing: tint, hue, saturation, brightness.</summary>
        public sealed class PostData
        {
            public float[] Tint = { 1, 1, 1 };
            public float Hue, Saturation = 1, Brightness = 1;
        }

        public sealed class OutlineData
        {
            public float Width;
            public float[] Color = { 0, 0, 0, 1 };
            public int Mask = -1;
        }

        public sealed class NormalData
        {
            public int Tex = -1;
            public float Scale = 1;
            /// <summary>Tiling and offset (x, y, offset x, offset y) like Unity's _BumpMap_ST.</summary>
            public float[] St = { 1, 1, 0, 0 };
        }

        /// <summary>Shading from Poiyomi's lighting mode; null = flat (the global shading setting decides).</summary>
        public sealed class LightingData
        {
            /// <summary>1 toon (shadow colour, border, blur), 2 ramp texture, 3 lambert (with wrap).</summary>
            public int Kind;
            public float Strength = 1, Border = 0.5f, Blur = 0.1f, Offset, Wrap;
            public float[] Color = { 1, 1, 1, 1 };
            public int Tex = -1;

            public static int KindOf(string name) => name == "toon" ? 1 : name == "ramp" ? 2 : name == "lambert" ? 3 : 0;
        }

        public readonly List<Rim> Rims = new List<Rim>();
        public readonly List<Matcap> Matcaps = new List<Matcap>();
        public readonly List<Emission> Emissions = new List<Emission>();
        public GlitterData Glitter;
        public OutlineData Outline;
        public NormalData Normal;
        public LightingData Lighting;
        public RgbMaskData RgbMask;
        public PostData Post;

        /// <summary>All image indices used as matcap (for clamp wrap mode).</summary>
        public IEnumerable<int> MatcapImages()
        {
            foreach (var m in Matcaps)
                if (m.Tex >= 0)
                    yield return m.Tex;
        }

        /// <summary>null if the material has no toon values.</summary>
        public static ToonData FromExtras(JObject material)
        {
            if (!(material?["extras"]?[ExtrasKey] is JObject t))
                return null;
            var res = new ToonData();
            if (t["rim"] is JArray rims)
                foreach (var r in rims)
                {
                    if (res.Rims.Count >= MaxRim) break;
                    res.Rims.Add(new Rim
                    {
                        Color = Col(r["color"], new float[] { 1, 1, 1, 1 }),
                        Width = F(r["width"], 0.8f), Sharpness = F(r["sharpness"], 0.25f), Brightness = F(r["brightness"], 1),
                        BaseMix = F(r["baseMix"], 0), Blend = F(r["blend"], 1), Power = F(r["power"], 1), Mask = I(r["mask"]),
                        Mode = Math.Max(0, Math.Min(4, (int)F(r["mode"], 0))),
                    });
                }
            if (t["matcap"] is JArray mcs)
                foreach (var m in mcs)
                {
                    if (res.Matcaps.Count >= MaxMatcap) break;
                    res.Matcaps.Add(new Matcap
                    {
                        Index = (int)F(m["index"], res.Matcaps.Count),
                        Tex = I(m["tex"]), Mask = I(m["mask"]), Color = Col(m["color"], new float[] { 1, 1, 1, 1 }),
                        Intensity = F(m["intensity"], 1), Border = F(m["border"], 0.43f),
                        Replace = F(m["replace"], 0), Multiply = F(m["multiply"], 0), Add = F(m["add"], 0), Screen = F(m["screen"], 0),
                        AddToLight = F(m["addToLight"], 0), Emission = F(m["emission"], 0), BaseMix = F(m["baseMix"], 0), Hue = F(m["hue"], 0),
                    });
                }
            if (t["emission"] is JArray ems)
                foreach (var e in ems)
                {
                    if (res.Emissions.Count >= MaxEmission) break;
                    res.Emissions.Add(new Emission
                    {
                        Index = (int)F(e["index"], res.Emissions.Count),
                        Map = I(e["map"]), Mask = I(e["mask"]), Color = Col(e["color"], new float[] { 1, 1, 1, 1 }),
                        Strength = F(e["strength"], 0), Hue = F(e["hue"], 0),
                        BaseColor = (bool?)e["baseColor"] ?? false, Replace = (bool?)e["replace"] ?? false,
                        Pan = Vec(e["pan"], 2), MaskPan = Vec(e["maskPan"], 2),
                        MapSt = e["mapSt"] is JArray ? Vec(e["mapSt"], 4) : new float[] { 1, 1, 0, 0 },
                        MaskSt = e["maskSt"] is JArray ? Vec(e["maskSt"], 4) : new float[] { 1, 1, 0, 0 },
                        Blink = e["blink"] is JArray ? Vec(e["blink"], 4) : new float[] { 1, 1, 0, 0 },
                        LightBased = e["lightBased"] is JArray ? Vec(e["lightBased"], 4) : new float[] { 1, 1, 0, 1 },
                    });
                }
            if (t["glitter"] is JObject g)
                res.Glitter = new GlitterData
                {
                    Mask = I(g["mask"]), Color = Col(g["color"], new float[] { 1, 1, 1, 1 }),
                    Frequency = F(g["frequency"], 300), Size = F(g["size"], 0.3f), Brightness = F(g["brightness"], 1),
                    SurfaceColor = F(g["surfaceColor"], 0), Bias = F(g["bias"], 0.8f), Jitter = F(g["jitter"], 1),
                    Angle = F(g["angle"], 90), MinMaxSize = g["minMaxSize"] is JArray ? Vec(g["minMaxSize"], 2) : new[] { 0.1f, 0.5f },
                };
            if (t["normal"] is JObject n && I(n["tex"]) >= 0)
                res.Normal = new NormalData
                {
                    Tex = I(n["tex"]), Scale = F(n["scale"], 1),
                    St = n["st"] is JArray ? Vec(n["st"], 4) : new float[] { 1, 1, 0, 0 },
                };
            if (t["lighting"] is JObject l)
            {
                var kind = LightingData.KindOf((string)l["kind"]);
                if (kind == 2 && I(l["tex"]) < 0)
                    kind = 0; // ramp texture missing: flat
                if (kind > 0)
                    res.Lighting = new LightingData
                    {
                        Kind = kind, Strength = Math.Max(0, Math.Min(1, F(l["strength"], 1))), Border = F(l["border"], 0.5f),
                        Blur = Math.Max(0.0001f, F(l["blur"], 0.1f)), Offset = F(l["offset"], 0), Wrap = Math.Max(0, F(l["wrap"], 0)),
                        Color = Col(l["color"], new float[] { 1, 1, 1, 1 }), Tex = I(l["tex"]),
                    };
            }
            if (t["rgbMask"] is JObject rgb && rgb["layers"] is JArray layers)
            {
                var d = new RgbMaskData { Mask = I(rgb["mask"]), MaskSt = rgb["maskSt"] is JArray ? Vec(rgb["maskSt"], 4) : new float[] { 1, 1, 0, 0 } };
                foreach (var layer in layers)
                {
                    int index = (int)F(layer["index"], -1);
                    if (index < 0 || index >= RgbMaskData.MaxLayers || d.Layers.Exists(x => x.Index == index))
                        continue;
                    d.Layers.Add(new RgbLayer
                    {
                        Index = index, Tex = I(layer["tex"]), Blend = (int)F(layer["blend"], 0), Channel = Math.Max(0, Math.Min(3, (int)F(layer["channel"], index))),
                        St = layer["st"] is JArray ? Vec(layer["st"], 4) : new float[] { 1, 1, 0, 0 }, Color = Col(layer["color"], new float[] { 1, 1, 1, 1 }),
                    });
                }
                if (d.Layers.Count > 0)
                    res.RgbMask = d;
            }
            if (t["post"] is JObject pp)
                res.Post = new PostData
                {
                    Tint = pp["tint"] is JArray ? Vec(pp["tint"], 3) : new float[] { 1, 1, 1 },
                    Hue = F(pp["hue"], 0), Saturation = F(pp["saturation"], 1), Brightness = F(pp["brightness"], 1),
                };
            if (t["outline"] is JObject o)
                res.Outline = new OutlineData { Width = F(o["width"], 0), Color = Col(o["color"], new float[] { 0, 0, 0, 1 }), Mask = I(o["mask"]) };
            return res;
        }

        private static float F(JToken t, float def) => t == null || t.Type == JTokenType.Null ? def : (float)t;
        private static int I(JToken t) => t == null || t.Type != JTokenType.Integer ? -1 : (int)t;

        private static float[] Col(JToken t, float[] def)
        {
            if (!(t is JArray a) || a.Count < 3)
                return def;
            return new[] { (float)a[0], (float)a[1], (float)a[2], a.Count > 3 ? (float)a[3] : 1f };
        }

        private static float[] Vec(JToken t, int n)
        {
            var res = new float[n];
            if (t is JArray a)
                for (int i = 0; i < n && i < a.Count; i++)
                    res[i] = (float)a[i];
            return res;
        }
    }
}
