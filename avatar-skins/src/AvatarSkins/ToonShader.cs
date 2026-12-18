using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>Loads the toon shader from the shader bundle (unity/AvatarSkinsShaders) and sets its values.</summary>
    internal static class ToonShader
    {
        public const string BundleFile = "avatarskins.shaders";
        public const string ShaderName = "AvatarSkins/Toon";
        public static Shader Shader;

        public static void Load(params string[] dirs)
        {
            foreach (string dir in dirs)
            {
                string path = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, BundleFile);
                if (path == null || !File.Exists(path))
                    continue;
                try
                {
                    var bundle = AssetBundle.LoadFromFile(path);
                    if (bundle == null)
                    {
                        Plugin.Log.LogWarning($"shader bundle not loadable: {path} (Unity version or bundle options do not match, see Player.log)");
                        continue;
                    }
                    foreach (var s in bundle.LoadAllAssets<Shader>())
                        if (s.name == ShaderName)
                            Shader = s;
                    if (Shader != null && Shader.isSupported)
                    {
                            Plugin.Log.LogInfo($"toon shader loaded: {path}");
                        return;
                    }
                    Plugin.Log.LogWarning($"toon shader missing from bundle or not supported: {path}");
                    Shader = null;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError("loading shader bundle: " + e);
                }
            }
        }

        /// <summary>Global shader values (apply to all avatars at once).</summary>
        public static void ApplyGlobals(float exposure, float shade)
        {
            Shader.SetGlobalFloat("_AvatarSkinsExposure", Mathf.Clamp(exposure, 0.05f, 3f));
            Shader.SetGlobalFloat("_AvatarSkinsShade", Mathf.Clamp01(shade));
        }

        private static Texture2D Tex(Texture2D[] textures, int i) => i >= 0 && i < textures.Length ? textures[i] : null;
        private static Vector4 V4(params float[] v) => new Vector4(v[0], v[1], v[2], v[3]);
        private static Color C(float[] c) => new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1);

        private static void SetTex(Material m, string prop, Texture2D[] textures, int i)
        {
            var t = Tex(textures, i);
            m.SetTexture(prop, t != null ? t : Texture2D.whiteTexture);
        }

        private static readonly string[] MenuColors = { "_ASTint", "_ASDecal0Color", "_ASDecal1Color", "_ASDecal2Color", "_ASDecal3Color",
            "_Em0Color", "_Em1Color", "_Em2Color", "_Em3Color", "_ASRgb0Color", "_ASRgb1Color", "_ASRgb2Color", "_ASRgb3Color",
            "_Matcap0Color", "_Matcap1Color", "_Matcap2Color", "_Matcap3Color" };
        private static readonly string[] MenuVectors = { "_ASAdjust", "_ASDecal0Params", "_ASDecal1Params", "_ASDecal2Params", "_ASDecal3Params",
            "_Em0Params", "_Em1Params", "_Em2Params", "_Em3Params", "_Matcap0Mix", "_Matcap1Mix", "_Matcap2Mix", "_Matcap3Mix",
            "_Matcap0Params", "_Matcap1Params", "_Matcap2Params", "_Matcap3Params",
            "_Matcap0Params2", "_Matcap1Params2", "_Matcap2Params2", "_Matcap3Params2",
            "_GlitterParams", "_ASPost" };
        private static readonly string[] MenuFloats = { "_ASHue", "_ASAlphaMod" };

        /// <summary>Everything the menu can set on a material (Apply… below) back to the avatar's values: an entry that was
        /// switched off again may leave a value nobody else sets (task 028).</summary>
        public static void RestoreMenuValues(Material m, Material original)
        {
            if (m == null || original == null)
                return;
            foreach (string p in MenuColors)
                if (original.HasProperty(p))
                    m.SetColor(p, original.GetColor(p));
            foreach (string p in MenuVectors)
                if (original.HasProperty(p))
                    m.SetVector(p, original.GetVector(p));
            foreach (string p in MenuFloats)
                if (original.HasProperty(p))
                    m.SetFloat(p, original.GetFloat(p));
        }

        /// <summary>Main colour at runtime (menu colours): hue, tint, colour adjust, alpha mod.</summary>
        public static void ApplyColor(Material m, ColorSetting c)
        {
            if (m == null || c == null)
                return;
            // only what is set: another menu entry may own the other fields
            if (c.Has(ColorSetting.HueF))
                m.SetFloat("_ASHue", c.Hue);
            if (c.Has(ColorSetting.TintF))
                m.SetColor("_ASTint", new Color(c.Tint[0], c.Tint[1], c.Tint[2], 1f));
            var adj = m.GetVector("_ASAdjust");
            for (int i = 0; i < 3; i++)
                if (c.Has(ColorSetting.GammaF << i))
                    adj[i] = c.Adjust[i];
            adj.w = 1f;
            m.SetVector("_ASAdjust", adj);
            if (c.Has(ColorSetting.AlphaF))
                m.SetFloat("_ASAlphaMod", c.AlphaMod);
        }

        /// <summary>Menu values for the decals the shader draws (by Poiyomi number); others stay.</summary>
        public static void ApplyDecals(Material m, IDictionary<int, DecalSetting> decals)
        {
            if (m == null || decals == null)
                return;
            var idx = m.GetVector("_ASDecalIndex");
            for (int k = 0; k < DecalData.MaxDecals; k++)
                if (idx[k] >= 0 && decals.TryGetValue((int)idx[k], out var d) && d != null)
                    SetDecal(m, k, d);
        }

        private static void SetDecal(Material m, int k, DecalSetting d)
        {
            var p = m.GetVector($"_ASDecal{k}Params");
            if (d.Has(DecalSetting.ColorF))
                m.SetColor($"_ASDecal{k}Color", C(d.Color));
            m.SetVector($"_ASDecal{k}Params", new Vector4(d.Has(DecalSetting.AlphaF) ? d.Alpha : p.x, p.y,
                d.Has(DecalSetting.HueF) ? d.Hue : p.z, 1));
        }

        /// <summary>Menu values for the emissions (by Poiyomi number): colour, strength, hue.</summary>
        public static void ApplyEmissions(Material m, IDictionary<int, EmissionSetting> emissions)
        {
            if (m == null || emissions == null)
                return;
            var idx = m.GetVector("_ASEmIndex");
            for (int k = 0; k < ToonData.MaxEmission; k++)
                if (idx[k] >= 0 && emissions.TryGetValue((int)idx[k], out var e) && e != null)
                {
                    var p = m.GetVector($"_Em{k}Params");
                    if (e.Has(EmissionSetting.ColorF))
                        m.SetColor($"_Em{k}Color", new Color(e.Color[0], e.Color[1], e.Color[2], 1f));
                    m.SetVector($"_Em{k}Params", new Vector4(e.Has(EmissionSetting.StrengthF) ? e.Strength : p.x, p.y, p.z,
                        e.Has(EmissionSetting.HueF) ? e.Hue : p.w));
                }
        }

        /// <summary>Menu values for colour mask layers, matcaps, glitter and post processing; fields not set stay.</summary>
        public static void ApplyLayers(Material m, ExpressionResult res, string mesh, string slot)
        {
            if (m == null || res == null)
                return;
            var rgb = res.LayersOf(FieldSetting.RgbMasks, mesh, slot);
            if (rgb != null)
                foreach (var kv in rgb)
                    if (kv.Key >= 0 && kv.Key < ToonData.RgbMaskData.MaxLayers && kv.Value.Get("color") is float[] c)
                        m.SetColor($"_ASRgb{kv.Key}Color", C(c));
            var mcs = res.LayersOf(FieldSetting.Matcaps, mesh, slot);
            if (mcs != null)
            {
                var idx = m.GetVector("_ASMatcapIndex");
                for (int k = 0; k < ToonData.MaxMatcap; k++)
                    if (idx[k] >= 0 && mcs.TryGetValue((int)idx[k], out var mc))
                    {
                        if (mc.Get("color") is float[] c)
                            m.SetColor($"_Matcap{k}Color", C(c));
                        if (mc.Get("mix") is float[] mix)
                            m.SetVector($"_Matcap{k}Mix", new Vector4(mix[0], mix[1], mix[2], mix[3]));
                        if (mc.Get("hue") is float[] mh)
                        {
                            var p2 = m.GetVector($"_Matcap{k}Params2");
                            p2.y = mh[0];
                            m.SetVector($"_Matcap{k}Params2", p2);
                        }
                        if (mc.Get("intensity") is float[] mi)
                        {
                            var p1 = m.GetVector($"_Matcap{k}Params");
                            p1.x = mi[0];
                            m.SetVector($"_Matcap{k}Params", p1);
                        }
                    }
            }
            var gl = res.LayersOf(FieldSetting.Glitter, mesh, slot);
            if (gl != null && gl.TryGetValue(0, out var g) && g.Get("brightness") is float[] b)
            {
                var p = m.GetVector("_GlitterParams");
                m.SetVector("_GlitterParams", new Vector4(p.x, p.y, b[0] * Plugin.GlitterFactor, p.w));
            }
            var post = res.LayersOf(FieldSetting.Post, mesh, slot);
            if (post != null && post.TryGetValue(0, out var pp))
            {
                var v = m.GetVector("_ASPost");
                if (pp.Get("hue") is float[] h)
                    v.x = h[0];
                if (pp.Get("saturation") is float[] sat)
                    v.y = sat[0];
                if (pp.Get("brightness") is float[] br)
                    v.z = br[0];
                v.w = 1;
                m.SetVector("_ASPost", v);
            }
        }

        private static void SetupRgbMask(Material m, ToonData.RgbMaskData d, Texture2D[] textures)
        {
            SetTex(m, "_ASRgbMask", textures, d.Mask);
            m.SetVector("_ASRgbMaskST", V(d.MaskSt));
            foreach (var l in d.Layers)
            {
                var tex = Tex(textures, l.Tex);
                if (tex != null)
                    tex.wrapMode = TextureWrapMode.Repeat;
                SetTex(m, $"_ASRgb{l.Index}Tex", textures, l.Tex);
                m.SetVector($"_ASRgb{l.Index}ST", V(l.St));
                m.SetColor($"_ASRgb{l.Index}Color", C(l.Color));
                m.SetVector($"_ASRgb{l.Index}Params", new Vector4(1, l.Blend, l.Channel, 0));
            }
        }

        private static void SetupDecals(Material m, DecalData dd, Texture2D[] textures)
        {
            var idx = new Vector4(-1, -1, -1, -1);
            SetTex(m, "_ASDecalMask", textures, dd.Mask);
            m.SetVector("_ASDecalMaskST", V(dd.MaskSt));
            for (int k = 0; k < dd.Layers.Count && k < DecalData.MaxDecals; k++)
            {
                var l = dd.Layers[k];
                var tex = Tex(textures, l.Tex);
                if (tex != null)
                    tex.wrapMode = l.Tiled ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                SetTex(m, $"_ASDecal{k}Tex", textures, l.Tex);
                m.SetVector($"_ASDecal{k}ST", V(l.St));
                m.SetVector($"_ASDecal{k}Rect", V(l.Rect));
                m.SetVector($"_ASDecal{k}Rot", V(l.Rot));
                m.SetVector($"_ASDecal{k}Params", new Vector4(1, l.Blend, 0, 1));
                m.SetVector($"_ASDecal{k}Params2", new Vector4(l.Tiled ? 1 : 0, l.MaskChannel, 0, 0));
                SetDecal(m, k, l.Default);
                idx[k] = l.Index;
            }
            m.SetVector("_ASDecalIndex", idx);
        }

        private static Vector4 V(float[] a) => new Vector4(a[0], a[1], a[2], a[3]);

        public static Material Create(MaterialData md, Texture2D[] textures)
        {
            var m = new Material(Shader) { name = "AvatarToon_" + md.Name };
            m.SetTexture("_MainTex", Tex(textures, md.Image) ?? Texture2D.whiteTexture);
            m.SetColor("_Color", C(md.Color));
            if (md.RuntimeColor != null)
                ApplyColor(m, md.RuntimeColor);
            if (md.RuntimeDecals != null)
                SetupDecals(m, md.RuntimeDecals, textures);
            m.SetFloat("_Cutoff", md.AlphaMode == "MASK" ? md.AlphaCutoff : md.AlphaMode == "BLEND" ? md.ZWriteCutoff : 0f);
            m.SetFloat("_Cull", md.DoubleSided ? 0f : 2f);
            if (md.AlphaMode == "BLEND")
            {
                // semi-transparent (Poiyomi Fade/Transparent/TransClipping): alpha blending, drawn after opaque geometry
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                // with depth the parts of one mesh hide each other as in VRChat (Rosary: iris in front of the eye's white)
                m.SetFloat("_ZWrite", md.ZWriteCutoff > 0f ? 1f : 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = md.ZWriteCutoff > 0f ? 2990 : 3000;
                m.SetShaderPassEnabled("Always", false); // outline would draw an opaque hull around it
            }
            else if (md.AlphaMode == "MASK")
                m.renderQueue = 2450;
            var t = md.Toon;
            if (t == null)
                return m;

            for (int i = 0; i < t.Rims.Count; i++)
            {
                var r = t.Rims[i];
                m.SetColor($"_Rim{i}Color", C(r.Color));
                m.SetVector($"_Rim{i}Params", new Vector4(r.Width, r.Sharpness, r.Brightness, r.Power));
                m.SetVector($"_Rim{i}Params2", new Vector4(r.BaseMix, r.Blend, r.ShaderOn, 1));
                SetTex(m, $"_Rim{i}Mask", textures, r.Mask);
            }
            var mcIdx = new Vector4(-1, -1, -1, -1);
            for (int i = 0; i < t.Matcaps.Count; i++)
            {
                var c = t.Matcaps[i];
                mcIdx[i] = c.Index;
                var tex = Tex(textures, c.Tex);
                if (tex != null)
                    tex.wrapMode = TextureWrapMode.Clamp;
                SetTex(m, $"_Matcap{i}Tex", textures, c.Tex);
                SetTex(m, $"_Matcap{i}Mask", textures, c.Mask);
                m.SetColor($"_Matcap{i}Color", C(c.Color));
                m.SetVector($"_Matcap{i}Mix", new Vector4(c.Replace, c.Multiply, c.Add, c.Screen));
                m.SetVector($"_Matcap{i}Params", new Vector4(c.Intensity, c.Border, c.AddToLight, c.Emission));
                m.SetVector($"_Matcap{i}Params2", new Vector4(c.BaseMix, c.Hue, 1, 0));
            }
            m.SetVector("_ASMatcapIndex", mcIdx);
            if (t.RgbMask != null)
                SetupRgbMask(m, t.RgbMask, textures);
            if (t.Post != null)
            {
                m.SetColor("_ASPostTint", new Color(t.Post.Tint[0], t.Post.Tint[1], t.Post.Tint[2], 1));
                m.SetVector("_ASPost", new Vector4(t.Post.Hue, t.Post.Saturation, t.Post.Brightness, 1));
            }
            var emIdx = new Vector4(-1, -1, -1, -1);
            for (int i = 0; i < t.Emissions.Count; i++)
            {
                var e = t.Emissions[i];
                emIdx[i] = e.Index;
                SetTex(m, $"_Em{i}Map", textures, e.Map);
                SetTex(m, $"_Em{i}Mask", textures, e.Mask);
                m.SetColor($"_Em{i}Color", C(e.Color));
                m.SetVector($"_Em{i}Params", new Vector4(e.Strength, e.BaseColor ? 1 : 0, 1, e.Hue));
                // the mesh has Unity's V direction again (Coords.Uvs): move and tile like Poiyomi
                m.SetVector($"_Em{i}Pan", V4(e.Pan[0], e.Pan[1], e.MaskPan[0], e.MaskPan[1]));
                m.SetVector($"_Em{i}MapST", V4(e.MapSt));
                m.SetVector($"_Em{i}MaskST", V4(e.MaskSt));
                m.SetVector($"_Em{i}Blink", V4(e.Blink));
                m.SetVector($"_Em{i}Light", V4(e.LightBased));
            }
            m.SetVector("_ASEmIndex", emIdx);
            if (t.Glitter != null)
            {
                var g = t.Glitter;
                SetTex(m, "_GlitterMask", textures, g.Mask);
                m.SetColor("_GlitterColor", C(g.Color));
                m.SetVector("_GlitterParams", new Vector4(g.Frequency, g.Size, g.Brightness * Plugin.GlitterFactor, g.SurfaceColor));
                m.SetVector("_GlitterParams2", new Vector4(g.Angle, g.Jitter, Plugin.GlitterFactor > 0 ? 1 : 0, 0));
                m.SetVector("_GlitterSize", new Vector4(g.MinMaxSize[0], g.MinMaxSize[1], 0, 0));
            }
            if (t.Normal != null && Tex(textures, t.Normal.Tex) != null)
            {
                // the game renders in gamma space: the texture is sampled unchanged, as a normal map needs
                SetTex(m, "_BumpMap", textures, t.Normal.Tex);
                m.SetFloat("_BumpScale", t.Normal.Scale);
                m.SetVector("_BumpST", new Vector4(t.Normal.St[0], t.Normal.St[1], t.Normal.St[2], t.Normal.St[3]));
            }
            if (t.Lighting != null)
            {
                var l = t.Lighting;
                m.SetFloat("_LightKind", l.Kind);
                m.SetVector("_ShadowParams", new Vector4(l.Strength, l.Border, l.Blur, l.Kind == 3 ? l.Wrap : l.Offset));
                m.SetColor("_ShadowColor", C(l.Color));
                var ramp = Tex(textures, l.Tex);
                if (ramp != null)
                    ramp.wrapMode = TextureWrapMode.Clamp;
                SetTex(m, "_ShadowRamp", textures, l.Tex);
            }
            if (t.Outline != null && Plugin.OutlineFactor > 0)
            {
                SetTex(m, "_OutlineMask", textures, t.Outline.Mask);
                m.SetColor("_OutlineColor", C(t.Outline.Color));
                m.SetFloat("_OutlineWidth", t.Outline.Width * Plugin.OutlineFactor);
            }
            return m;
        }
    }
}
