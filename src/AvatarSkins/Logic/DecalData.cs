using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AvatarSkins
{
    /// <summary>Decals the toon shader draws at runtime because the menu fades or colours them
    /// (material extras.avatarSkinsDecals, converter: vrm_patch.add_runtime_decals). No Unity dependency.</summary>
    public sealed class DecalData
    {
        public const int MaxDecals = 4;

        public sealed class Layer
        {
            /// <summary>Poiyomi decal number 0–3 (key of the menu effects).</summary>
            public int Index;
            public int Tex = -1;
            public float[] St = { 1, 1, 0, 0 };
            /// <summary>Decal rectangle in UV (lo u, lo v, hi u, hi v) and rotation (centre u, centre v, cos, sin).</summary>
            public float[] Rect = { 0, 0, 1, 1 }, Rot = { 0.5f, 0.5f, 1, 0 };
            public bool Tiled;
            public int Blend, MaskChannel;
            public DecalSetting Default = new DecalSetting();
        }

        public int Mask = -1;
        public float[] MaskSt = { 1, 1, 0, 0 };
        public readonly List<Layer> Layers = new List<Layer>();

        public static DecalData FromJson(JToken token)
        {
            if (!(token is JObject o) || !(o["decals"] is JArray arr))
                return null;
            var d = new DecalData { Mask = Int(o["mask"], -1) };
            Floats(o["maskST"], d.MaskSt);
            foreach (var t in arr)
            {
                if (!(t is JObject j) || d.Layers.Count >= MaxDecals)
                    continue;
                var l = new Layer
                {
                    Index = Int(j["index"], -1), Tex = Int(j["tex"], -1), Tiled = (bool?)j["tiled"] ?? false,
                    Blend = Int(j["blend"], 0), MaskChannel = Math.Min(Int(j["maskChannel"], 0), 3),
                    Default = DecalSetting.FromJson(j),
                };
                if (l.Default != null)
                    l.Default.Set = DecalSetting.All; // the material default covers every field
                if (l.Index < 0 || l.Index > 3 || l.Default == null || !Floats(j["rect"], l.Rect) || !Floats(j["rot"], l.Rot)
                    || !Floats(j["st"], l.St))
                    continue;
                // a flat rectangle would divide by zero in the shader
                if (Math.Abs(l.Rect[2] - l.Rect[0]) < 1e-6f || Math.Abs(l.Rect[3] - l.Rect[1]) < 1e-6f)
                    continue;
                d.Layers.Add(l);
            }
            return d.Layers.Count > 0 ? d : null;
        }

        private static int Int(JToken t, int fallback) =>
            t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) && (int)t >= 0 ? (int)t : fallback;

        private static bool Floats(JToken t, float[] into) => t == null || ColorSetting.Floats(t, into, -1000f, 1000f);
    }
}
