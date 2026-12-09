using System;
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
        private static Color C(float[] c) => new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1);

        private static void SetTex(Material m, string prop, Texture2D[] textures, int i)
        {
            var t = Tex(textures, i);
            m.SetTexture(prop, t != null ? t : Texture2D.whiteTexture);
        }

        public static Material Create(MaterialData md, Texture2D[] textures)
        {
            var m = new Material(Shader) { name = "AvatarToon_" + md.Name };
            m.SetTexture("_MainTex", Tex(textures, md.Image) ?? Texture2D.whiteTexture);
            m.SetColor("_Color", C(md.Color));
            m.SetFloat("_Cutoff", md.AlphaMode == "MASK" ? md.AlphaCutoff : 0f);
            m.SetFloat("_Cull", md.DoubleSided ? 0f : 2f);
            if (md.AlphaMode == "BLEND")
            {
                // semi-transparent (Poiyomi Fade/Transparent/TransClipping): alpha blending, drawn after opaque geometry
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = 3000;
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
                m.SetVector($"_Rim{i}Params2", new Vector4(r.BaseMix, r.Blend, 1, 1));
                SetTex(m, $"_Rim{i}Mask", textures, r.Mask);
            }
            for (int i = 0; i < t.Matcaps.Count; i++)
            {
                var c = t.Matcaps[i];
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
            for (int i = 0; i < t.Emissions.Count; i++)
            {
                var e = t.Emissions[i];
                SetTex(m, $"_Em{i}Map", textures, e.Map);
                SetTex(m, $"_Em{i}Mask", textures, e.Mask);
                m.SetColor($"_Em{i}Color", C(e.Color));
                m.SetVector($"_Em{i}Params", new Vector4(e.Strength, e.BaseColor ? 1 : 0, 1, e.Hue));
            // glTF V is flipped: invert movement in V
                m.SetVector($"_Em{i}Pan", new Vector4(e.Pan[0], -e.Pan[1], e.MaskPan[0], -e.MaskPan[1]));
            }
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
