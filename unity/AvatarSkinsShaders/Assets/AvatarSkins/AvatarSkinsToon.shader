// Toon shader for avatar-skins (built-in render pipeline, Unity 2021.3).
// Reproduces part of Poiyomi: shading per lighting mode, 2 rim lights, 4 matcaps, 2 emissions, glitter, outline,
// RGBA colour masks, decals and part of the post processing.
// The mod sets the values from extras.avatarSkinsToon of the VRM file.
Shader "AvatarSkins/Toon"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = off)", Range(0,1)) = 0
        // Main colour at runtime (menu, task 003): hue shift 0–1, tint, adjust = (gamma, saturation, brightness, on)
        _ASHue ("Hue Shift", Float) = 0
        _ASAlphaMod ("Alpha Mod (Poiyomi _AlphaMod, runtime)", Range(-1,1)) = 0
        _ASTint ("Tint", Color) = (1,1,1,1)
        _ASAdjust ("Adjust (gamma, saturation, brightness, on)", Vector) = (1,0,0,0)
        // Decals drawn at runtime (menu fades and colours them); the export bakes the others
        _ASDecal0Tex ("Decal 0", 2D) = "white" {}
        _ASDecal0Color ("Decal 0 Color", Color) = (1,1,1,1)
        _ASDecal0ST ("Decal 0 Texture ST", Vector) = (1,1,0,0)
        _ASDecal0Rect ("Decal 0 Rect (lo uv, hi uv)", Vector) = (0,0,1,1)
        _ASDecal0Rot ("Decal 0 Rotation (centre uv, cos, sin)", Vector) = (0.5,0.5,1,0)
        _ASDecal0Params ("Decal 0 (alpha, blend, hue, on)", Vector) = (1,0,0,0)
        _ASDecal0Params2 ("Decal 0 (tiled, mask channel, -, -)", Vector) = (0,0,0,0)
        _ASDecal1Tex ("Decal 1", 2D) = "white" {}
        _ASDecal1Color ("Decal 1 Color", Color) = (1,1,1,1)
        _ASDecal1ST ("Decal 1 Texture ST", Vector) = (1,1,0,0)
        _ASDecal1Rect ("Decal 1 Rect (lo uv, hi uv)", Vector) = (0,0,1,1)
        _ASDecal1Rot ("Decal 1 Rotation (centre uv, cos, sin)", Vector) = (0.5,0.5,1,0)
        _ASDecal1Params ("Decal 1 (alpha, blend, hue, on)", Vector) = (1,0,0,0)
        _ASDecal1Params2 ("Decal 1 (tiled, mask channel, -, -)", Vector) = (0,0,0,0)
        _ASDecal2Tex ("Decal 2", 2D) = "white" {}
        _ASDecal2Color ("Decal 2 Color", Color) = (1,1,1,1)
        _ASDecal2ST ("Decal 2 Texture ST", Vector) = (1,1,0,0)
        _ASDecal2Rect ("Decal 2 Rect (lo uv, hi uv)", Vector) = (0,0,1,1)
        _ASDecal2Rot ("Decal 2 Rotation (centre uv, cos, sin)", Vector) = (0.5,0.5,1,0)
        _ASDecal2Params ("Decal 2 (alpha, blend, hue, on)", Vector) = (1,0,0,0)
        _ASDecal2Params2 ("Decal 2 (tiled, mask channel, -, -)", Vector) = (0,0,0,0)
        _ASDecal3Tex ("Decal 3", 2D) = "white" {}
        _ASDecal3Color ("Decal 3 Color", Color) = (1,1,1,1)
        _ASDecal3ST ("Decal 3 Texture ST", Vector) = (1,1,0,0)
        _ASDecal3Rect ("Decal 3 Rect (lo uv, hi uv)", Vector) = (0,0,1,1)
        _ASDecal3Rot ("Decal 3 Rotation (centre uv, cos, sin)", Vector) = (0.5,0.5,1,0)
        _ASDecal3Params ("Decal 3 (alpha, blend, hue, on)", Vector) = (1,0,0,0)
        _ASDecal3Params2 ("Decal 3 (tiled, mask channel, -, -)", Vector) = (0,0,0,0)
        // Poiyomi numbers of the shader's decal slots 0–3, emission slots 0–1 and matcap slots 0–3 (-1 = empty), for the menu
        _ASDecalIndex ("Decal Numbers", Vector) = (-1,-1,-1,-1)
        _ASEmIndex ("Emission Numbers", Vector) = (-1,-1,-1,-1)
        _ASMatcapIndex ("Matcap Numbers", Vector) = (-1,-1,-1,-1)
        // RGBA colour masks (Poiyomi "RGBA Color Masking"), layer 0–3 = red … alpha: colour × texture blended onto the
        // main colour where the layer's mask channel is set. Params = (on, blend mode, mask channel, -)
        _ASRgbMask ("Colour Mask", 2D) = "white" {}
        _ASRgbMaskST ("Colour Mask ST", Vector) = (1,1,0,0)
        _ASRgb0Tex ("Colour Layer 0", 2D) = "white" {}
        _ASRgb0Color ("Colour Layer 0 Color", Color) = (1,1,1,1)
        _ASRgb0ST ("Colour Layer 0 ST", Vector) = (1,1,0,0)
        _ASRgb0Params ("Colour Layer 0 (on, blend, channel, -)", Vector) = (0,0,0,0)
        _ASRgb1Tex ("Colour Layer 1", 2D) = "white" {}
        _ASRgb1Color ("Colour Layer 1 Color", Color) = (1,1,1,1)
        _ASRgb1ST ("Colour Layer 1 ST", Vector) = (1,1,0,0)
        _ASRgb1Params ("Colour Layer 1 (on, blend, channel, -)", Vector) = (0,0,0,0)
        _ASRgb2Tex ("Colour Layer 2", 2D) = "white" {}
        _ASRgb2Color ("Colour Layer 2 Color", Color) = (1,1,1,1)
        _ASRgb2ST ("Colour Layer 2 ST", Vector) = (1,1,0,0)
        _ASRgb2Params ("Colour Layer 2 (on, blend, channel, -)", Vector) = (0,0,0,0)
        _ASRgb3Tex ("Colour Layer 3", 2D) = "white" {}
        _ASRgb3Color ("Colour Layer 3 Color", Color) = (1,1,1,1)
        _ASRgb3ST ("Colour Layer 3 ST", Vector) = (1,1,0,0)
        _ASRgb3Params ("Colour Layer 3 (on, blend, channel, -)", Vector) = (0,0,0,0)
        // Post processing (Poiyomi): tint, then (hue, saturation, brightness, on) on the final colour
        _ASPostTint ("Post Tint", Color) = (1,1,1,1)
        _ASPost ("Post (hue, saturation, brightness, on)", Vector) = (0,1,1,0)
        _ASDecalMask ("Decal Mask", 2D) = "white" {}
        _ASDecalMaskST ("Decal Mask ST", Vector) = (1,1,0,0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        _LightCap ("Light Cap", Float) = 1
        _MinLight ("Min Light", Float) = 0.1

        // Shading: kind 0 = flat (global shading setting), 1 = toon (colour, border, blur), 2 = ramp texture, 3 = lambert.
        // Params = (strength, border, blur, ramp offset or lambert wrap)
        _LightKind ("Shading Kind", Float) = 0
        _ShadowParams ("Shading", Vector) = (1,0.5,0.1,0)
        _ShadowColor ("Shadow Color", Color) = (0.7,0.75,0.85,1)
        _ShadowRamp ("Shadow Ramp", 2D) = "white" {}

        // Normal map (tangent space, OpenGL convention); _BumpScale 0 = off. Tangents come from screen-space derivatives.
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 0
        _BumpST ("Normal Tiling/Offset", Vector) = (1,1,0,0)

        // Rim: Params = (width, sharpness, brightness, exponent), Params2 = (base colour, strength, 1 + blend mode or 0 = off, light)
        _Rim0Color ("Rim 0 Color", Color) = (1,1,1,1)
        _Rim0Params ("Rim 0", Vector) = (0.8,0.25,1,1)
        _Rim0Params2 ("Rim 0 b", Vector) = (0,1,0,1)
        _Rim0Mask ("Rim 0 Mask", 2D) = "white" {}
        _Rim1Color ("Rim 1 Color", Color) = (1,1,1,1)
        _Rim1Params ("Rim 1", Vector) = (0.8,0.25,1,1)
        _Rim1Params2 ("Rim 1 b", Vector) = (0,1,0,1)
        _Rim1Mask ("Rim 1 Mask", 2D) = "white" {}

        // Matcap: Mix = (replace, multiply, add, screen),
        // Params = (intensity, border, towards light, emission), Params2 = (base colour, hue, on, -)
        _Matcap0Tex ("Matcap 0", 2D) = "white" {}
        _Matcap0Mask ("Matcap 0 Mask", 2D) = "white" {}
        _Matcap0Color ("Matcap 0 Color", Color) = (1,1,1,1)
        _Matcap0Mix ("Matcap 0 Mix", Vector) = (0,0,0,0)
        _Matcap0Params ("Matcap 0 Params", Vector) = (1,0.43,0,0)
        _Matcap0Params2 ("Matcap 0 Params b", Vector) = (0,0,0,0)
        _Matcap1Tex ("Matcap 1", 2D) = "white" {}
        _Matcap1Mask ("Matcap 1 Mask", 2D) = "white" {}
        _Matcap1Color ("Matcap 1 Color", Color) = (1,1,1,1)
        _Matcap1Mix ("Matcap 1 Mix", Vector) = (0,0,0,0)
        _Matcap1Params ("Matcap 1 Params", Vector) = (1,0.43,0,0)
        _Matcap1Params2 ("Matcap 1 Params b", Vector) = (0,0,0,0)
        _Matcap2Tex ("Matcap 2", 2D) = "white" {}
        _Matcap2Mask ("Matcap 2 Mask", 2D) = "white" {}
        _Matcap2Color ("Matcap 2 Color", Color) = (1,1,1,1)
        _Matcap2Mix ("Matcap 2 Mix", Vector) = (0,0,0,0)
        _Matcap2Params ("Matcap 2 Params", Vector) = (1,0.43,0,0)
        _Matcap2Params2 ("Matcap 2 Params b", Vector) = (0,0,0,0)
        _Matcap3Tex ("Matcap 3", 2D) = "white" {}
        _Matcap3Mask ("Matcap 3 Mask", 2D) = "white" {}
        _Matcap3Color ("Matcap 3 Color", Color) = (1,1,1,1)
        _Matcap3Mix ("Matcap 3 Mix", Vector) = (0,0,0,0)
        _Matcap3Params ("Matcap 3 Params", Vector) = (1,0.43,0,0)
        _Matcap3Params2 ("Matcap 3 Params b", Vector) = (0,0,0,0)

        // Emission: Params = (strength, base colour as map, on, hue), Pan = (map xy, mask zw)
        _Em0Map ("Emission 0", 2D) = "white" {}
        _Em0Mask ("Emission 0 Mask", 2D) = "white" {}
        _Em0Color ("Emission 0 Color", Color) = (1,1,1,1)
        _Em0Params ("Emission 0 Params", Vector) = (0,0,0,0)
        _Em0Pan ("Emission 0 Pan", Vector) = (0,0,0,0)
        _Em0MapST ("Emission 0 ST", Vector) = (1,1,0,0)
        _Em0MaskST ("Emission 0 Mask ST", Vector) = (1,1,0,0)
        _Em0Blink ("Emission 0 Blinking", Vector) = (1,1,0,0)
        _Em0Light ("Emission 0 Light Based", Vector) = (1,1,0,1)
        _Em1Map ("Emission 1", 2D) = "white" {}
        _Em1Mask ("Emission 1 Mask", 2D) = "white" {}
        _Em1Color ("Emission 1 Color", Color) = (1,1,1,1)
        _Em1Params ("Emission 1 Params", Vector) = (0,0,0,0)
        _Em1Pan ("Emission 1 Pan", Vector) = (0,0,0,0)
        _Em1MapST ("Emission 1 ST", Vector) = (1,1,0,0)
        _Em1MaskST ("Emission 1 Mask ST", Vector) = (1,1,0,0)
        _Em1Blink ("Emission 1 Blinking", Vector) = (1,1,0,0)
        _Em1Light ("Emission 1 Light Based", Vector) = (1,1,0,1)

        // Glitter: Params = (frequency, size, brightness, surface colour), Params2 = (angle°, random, on, -),
        // Size = (min, max)
        _GlitterMask ("Glitter Mask", 2D) = "white" {}
        _GlitterColor ("Glitter Color", Color) = (1,1,1,1)
        _GlitterParams ("Glitter Params", Vector) = (300,0.3,1,0)
        _GlitterParams2 ("Glitter Params b", Vector) = (90,1,0,0)
        _GlitterSize ("Glitter Size", Vector) = (0.1,0.5,0,0)

        // Outline: width in cm (Poiyomi _LineWidth), 0 = off
        _OutlineMask ("Outline Mask", 2D) = "white" {}
        _OutlineColor ("Outline Color", Color) = (0,0,0,1)
        _OutlineWidth ("Outline Width", Float) = 0
    }

    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #include "AutoLight.cginc"

    UNITY_DECLARE_TEX2D(_MainTex);
    float4 _MainTex_ST;
    fixed4 _Color;
    float _Cutoff, _LightCap, _MinLight;
    float _LightKind;
    float4 _ShadowParams;
    fixed4 _ShadowColor;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ShadowRamp);

    float3 HueShift(float3 c, float shift)
    {
        if (shift == 0) return c;
        // HSV rotation as in the converter
        float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
        float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
        float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
        float d = q.x - min(q.w, q.y);
        float e = 1.0e-10;
        float3 hsv = float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
        hsv.x = frac(hsv.x + shift);
        float3 rgb = saturate(abs(frac(hsv.x + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0);
        return hsv.z * lerp(float3(1, 1, 1), rgb, hsv.y);
    }

    // Colour space: Poiyomi values come from a linear project (VRChat), the game renders in gamma.
    // So colours and colour textures are converted to linear, computed there and converted back to gamma at the end.
    // Masks stay unchanged (data, not colours).
    float3 Lin(float3 c)
    {
    #ifdef UNITY_COLORSPACE_GAMMA
        return GammaToLinearSpace(max(c, 0));
    #else
        return c;
    #endif
    }
    float3 Gam(float3 c)
    {
    #ifdef UNITY_COLORSPACE_GAMMA
        return LinearToGammaSpace(max(c, 0));
    #else
        return c;
    #endif
    }

    float _ASHue, _ASAlphaMod;
    fixed4 _ASTint;
    float4 _ASAdjust;

    // Main texture colour like Poiyomi: hue shift, tint, then colour adjust in linear space (gamma, saturation
    // towards luma, brightness). Same order as the converter's bake (blender_export.hue_rotate).
    float3 MainColor(float3 rgb)
    {
        if (_ASAdjust.w < 0.5) return rgb;
        rgb = HueShift(rgb, _ASHue) * _ASTint.rgb;
        float3 lin = Lin(saturate(rgb));
        lin = pow(max(lin, 0), _ASAdjust.x);
        float luma = dot(lin, float3(0.3, 0.59, 0.11));
        lin = lerp(lin, luma.xxx, -_ASAdjust.y);
        lin = saturate(lin * (1 + _ASAdjust.z));
        return Gam(lin);
    }

    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASDecalMask);
    float4 _ASDecalMaskST;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASDecal0Tex);
    float4 _ASDecal0Color, _ASDecal0ST, _ASDecal0Rect, _ASDecal0Rot, _ASDecal0Params, _ASDecal0Params2;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASDecal1Tex);
    float4 _ASDecal1Color, _ASDecal1ST, _ASDecal1Rect, _ASDecal1Rot, _ASDecal1Params, _ASDecal1Params2;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASDecal2Tex);
    float4 _ASDecal2Color, _ASDecal2ST, _ASDecal2Rect, _ASDecal2Rot, _ASDecal2Params, _ASDecal2Params2;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASDecal3Tex);
    float4 _ASDecal3Color, _ASDecal3ST, _ASDecal3Rect, _ASDecal3Rot, _ASDecal3Params, _ASDecal3Params2;

    // Poiyomi customBlend() on linear colours (modes as in blender_export.blend_colors)
    float3 DecalBlend(float3 b, float3 d, int mode)
    {
        if (mode == 1) return min(b, d);
        if (mode == 2) return b * d;
        if (mode == 5) return max(b, d);
        if (mode == 6) return 1 - (1 - b) * (1 - d);
        if (mode == 7) return max(b - d, 0);
        if (mode == 8) return min(b + d, 1);
        if (mode == 9) return lerp(2 * b * d, 1 - 2 * (1 - b) * (1 - d), step(0.5, b));
        if (mode == 19) return b / max(d, 1e-4);
        if (mode == 20) return b + b * d;
        return d;
    }

    // One decal like the converter's bake (blender_export.bake_decal_pixels): rotate around the centre, map the
    // rectangle to 0..1, colour × texture in linear space, hue, fade × mask channel, blend.
    float3 Decal(float3 lin, float2 uv, Texture2D tex, float4 c, float4 st, float4 rect, float4 rot, float4 p, float4 p2, float4 mask)
    {
        if (p.w < 0.5) return lin;
        float2 x = uv - rot.xy;
        float2 r = float2(x.x * rot.z - x.y * rot.w, x.x * rot.w + x.y * rot.z) + rot.xy;
        float2 duv = (r - rect.xy) / (rect.zw - rect.xy);
        float inside = p2.x > 0.5 ? 1 : step(0, duv.x) * step(duv.x, 1) * step(0, duv.y) * step(duv.y, 1);
        float4 t = tex.Sample(sampler_MainTex, duv * st.xy + st.zw);  // duv is affine in uv: smooth derivatives
        float3 d = Lin(t.rgb) * Lin(c.rgb);
        if (p.z != 0) d = Lin(HueShift(Gam(d), p.z));
        float a = saturate(t.a * c.a * p.x * inside * mask[(int)round(p2.y)]);
        return lerp(lin, DecalBlend(lin, d, (int)round(p.y)), a);
    }

    float3 Decals(float3 rgb, float2 uv)
    {
        if (_ASDecal0Params.w + _ASDecal1Params.w + _ASDecal2Params.w + _ASDecal3Params.w < 0.5) return rgb;
        float4 mask = UNITY_SAMPLE_TEX2D_SAMPLER(_ASDecalMask, _MainTex, uv * _ASDecalMaskST.xy + _ASDecalMaskST.zw);
        float3 lin = Lin(saturate(rgb));
        lin = Decal(lin, uv, _ASDecal0Tex, _ASDecal0Color, _ASDecal0ST, _ASDecal0Rect, _ASDecal0Rot, _ASDecal0Params, _ASDecal0Params2, mask);
        lin = Decal(lin, uv, _ASDecal1Tex, _ASDecal1Color, _ASDecal1ST, _ASDecal1Rect, _ASDecal1Rot, _ASDecal1Params, _ASDecal1Params2, mask);
        lin = Decal(lin, uv, _ASDecal2Tex, _ASDecal2Color, _ASDecal2ST, _ASDecal2Rect, _ASDecal2Rot, _ASDecal2Params, _ASDecal2Params2, mask);
        lin = Decal(lin, uv, _ASDecal3Tex, _ASDecal3Color, _ASDecal3ST, _ASDecal3Rect, _ASDecal3Rot, _ASDecal3Params, _ASDecal3Params2, mask);
        return Gam(saturate(lin));
    }

    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASRgbMask);
    float4 _ASRgbMaskST;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASRgb0Tex);
    float4 _ASRgb0Color, _ASRgb0ST, _ASRgb0Params;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASRgb1Tex);
    float4 _ASRgb1Color, _ASRgb1ST, _ASRgb1Params;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASRgb2Tex);
    float4 _ASRgb2Color, _ASRgb2ST, _ASRgb2Params;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ASRgb3Tex);
    float4 _ASRgb3Color, _ASRgb3ST, _ASRgb3Params;

    // One layer of Poiyomi's RGBA colour masking: colour × texture (linear), alpha × mask channel, blend like a decal.
    float3 RgbLayer(float3 lin, float2 uv, Texture2D tex, float4 c, float4 st, float4 p, float4 mask)
    {
        if (p.x < 0.5) return lin;
        float4 t = tex.Sample(sampler_MainTex, uv * st.xy + st.zw);
        float3 d = Lin(t.rgb) * Lin(c.rgb);
        float a = saturate(t.a * c.a * mask[(int)round(p.z)]);
        return lerp(lin, DecalBlend(lin, d, (int)round(p.y)), a);
    }

    float3 RgbMask(float3 rgb, float2 uv)
    {
        if (_ASRgb0Params.x + _ASRgb1Params.x + _ASRgb2Params.x + _ASRgb3Params.x < 0.5) return rgb;
        float4 mask = UNITY_SAMPLE_TEX2D_SAMPLER(_ASRgbMask, _MainTex, uv * _ASRgbMaskST.xy + _ASRgbMaskST.zw);
        float3 lin = Lin(saturate(rgb));
        lin = RgbLayer(lin, uv, _ASRgb0Tex, _ASRgb0Color, _ASRgb0ST, _ASRgb0Params, mask);
        lin = RgbLayer(lin, uv, _ASRgb1Tex, _ASRgb1Color, _ASRgb1ST, _ASRgb1Params, mask);
        lin = RgbLayer(lin, uv, _ASRgb2Tex, _ASRgb2Color, _ASRgb2ST, _ASRgb2Params, mask);
        lin = RgbLayer(lin, uv, _ASRgb3Tex, _ASRgb3Color, _ASRgb3ST, _ASRgb3Params, mask);
        return Gam(saturate(lin));
    }

    fixed4 _ASPostTint;
    float4 _ASPost;

    // Poiyomi post processing on the final linear colour: tint, hue, saturation (towards luma), brightness.
    float3 Post(float3 lin)
    {
        if (_ASPost.w < 0.5) return lin;
        lin *= Lin(_ASPostTint.rgb);
        lin = HueShift(lin, _ASPost.x);
        float luma = dot(lin, float3(0.2126, 0.7152, 0.0722));
        lin = lerp(luma.xxx, lin, _ASPost.y);
        return max(lin * _ASPost.z, 0);
    }

    // Set globally by the mod (config Brightness/Shading); 0 = not set
    float _AvatarSkinsExposure, _AvatarSkinsShade;

    float Exposure() { return _AvatarSkinsExposure > 0 ? _AvatarSkinsExposure : 0.65; }

    // How much of the main light reaches the surface (1 = lit side). Flat materials get a soft half-Lambert side
    // as strong as the global setting; the other kinds follow the material's Poiyomi lighting mode.
    float3 Shading(float ndl)
    {
        float halfL = saturate(ndl * 0.5 + 0.5);
        float4 p = _ShadowParams;
        if (_LightKind < 0.5)
            return lerp(1, halfL, saturate(_AvatarSkinsShade));
        float3 s;
        if (_LightKind < 1.5)        // toon: shadow colour below the border, blurred
            s = lerp(Lin(_ShadowColor.rgb), 1, saturate((halfL - p.y + p.z * 0.5) / max(p.z, 1e-4)));
        else if (_LightKind < 2.5)   // ramp texture by half Lambert (Poiyomi TextureRamp)
            s = Lin(UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_ShadowRamp, _MainTex, float2(clamp(halfL + p.w, 0.01, 0.99), 0.5), 0).rgb);
        else                         // lambert with wrap (Realistic, Skin, Wrapped)
            s = saturate((ndl + p.w) / (1 + p.w));
        // the game's ambient light is weak, so a black ramp would leave only black: the global setting limits the
        // depth (default 0.35 -> 70 % of the material's strength, 0.5 or more -> full)
        return lerp(1, s, saturate(p.x) * saturate(_AvatarSkinsShade * 2));
    }

    // Ambient light from the normal's direction plus main light with the material's shading, times brightness.
    // Instead of pure flat light, which clips to full brightness in the game.
    float3 ToonLight(float3 n)
    {
        float3 amb = Lin(ShadeSH9(float4(n, 1)));
        float3 ldir = normalize(_WorldSpaceLightPos0.xyz + float3(0, 1e-4, 0));
        float3 l = (amb + Lin(_LightColor0.rgb) * Shading(dot(n, ldir))) * Exposure();
        return clamp(l, _MinLight, _LightCap);
    }

    float3 FlatLight() { return ToonLight(float3(0, 1, 0)); }
    ENDCG

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog

            UNITY_DECLARE_TEX2D_NOSAMPLER(_Rim0Mask);
            UNITY_DECLARE_TEX2D_NOSAMPLER(_Rim1Mask);
            fixed4 _Rim0Color, _Rim1Color;
            float4 _Rim0Params, _Rim0Params2, _Rim1Params, _Rim1Params2;

            UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap0Tex); UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap0Mask);
            UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap1Tex); UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap1Mask);
            UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap2Tex); UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap2Mask);
            UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap3Tex); UNITY_DECLARE_TEX2D_NOSAMPLER(_Matcap3Mask);
            fixed4 _Matcap0Color, _Matcap1Color, _Matcap2Color, _Matcap3Color;
            float4 _Matcap0Mix, _Matcap1Mix, _Matcap2Mix, _Matcap3Mix;
            float4 _Matcap0Params, _Matcap1Params, _Matcap2Params, _Matcap3Params;
            float4 _Matcap0Params2, _Matcap1Params2, _Matcap2Params2, _Matcap3Params2;

            UNITY_DECLARE_TEX2D_NOSAMPLER(_Em0Map); UNITY_DECLARE_TEX2D_NOSAMPLER(_Em0Mask);
            UNITY_DECLARE_TEX2D_NOSAMPLER(_Em1Map); UNITY_DECLARE_TEX2D_NOSAMPLER(_Em1Mask);
            float4 _Em0Color, _Em1Color, _Em0Params, _Em1Params, _Em0Pan, _Em1Pan;
            float4 _Em0MapST, _Em1MapST, _Em0MaskST, _Em1MaskST, _Em0Blink, _Em1Blink, _Em0Light, _Em1Light;

            UNITY_DECLARE_TEX2D_NOSAMPLER(_GlitterMask);
            fixed4 _GlitterColor;
            float4 _GlitterParams, _GlitterParams2, _GlitterSize;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float3 wnorm : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnorm = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            #define SAMPLE(tex, uv) UNITY_SAMPLE_TEX2D_SAMPLER(tex, _MainTex, uv)

            // Poiyomi's own rim style. p2.z: 0 = off, 1 + blend mode (0 add, 1 replace, 2 multiply, 3 mixed, 4 screen).
            float3 Rim(float3 col, float3 base, float3 light, float ndv, float2 uv, fixed4 c, float4 p, float4 p2, float mask)
            {
                if (p2.z < 0.5) return col;
                float width = max(lerp(-0.05, 1, p.x), 1e-3);
                float rim = 1 - smoothstep(min(p.y, width), width, pow(saturate(ndv), max(p.w, 0.05)));
                float k = saturate(rim) * c.a * mask * p2.y;
                float3 rc = Lin(c.rgb) * lerp(1, base, p2.x) * p.z;
                float3 l = lerp(1, light, p2.w);
                int mode = (int)round(p2.z) - 1;
                if (mode == 1) return lerp(col, rc * l, k);
                if (mode == 2) return lerp(col, col * rc, k);
                if (mode == 3) return lerp(col, col + col * rc, k);
                if (mode == 4) return col + (1 - saturate(base)) * rc * l * k;
                return col + rc * l * k;
            }

            void Matcap(inout float3 col, inout float3 emis, float3 base, float3 light, float3 vn, float2 uv,
                        float3 mc, fixed4 c, float4 mix, float4 p, float4 p2, float mask)
            {
                if (p2.z < 0.5) return;
                mc = HueShift(Lin(mc) * Lin(c.rgb), p2.y) * p.x;
                mc = lerp(mc, mc * base, p2.x);
                float m = mask * c.a;
                col = lerp(col, mc * light, saturate(mix.x * m));
                col *= lerp(1, mc, saturate(mix.y * m));
                col += mc * light * mix.z * m;
                col = lerp(col, 1 - (1 - col) * (1 - saturate(mc)), saturate(mix.w * m));
                col += base * mc * light * p.z * m;
                emis += mc * p.w * m;
            }

            float2 MatcapUV(float3 vn, float border) { return vn.xy * border + 0.5; }

            // Poiyomi "Blinking" (sine between two factors) and "Light Based" (factor in the dark → in the light)
            float Pulse(float4 blink, float4 lb, float3 light)
            {
                float f = lerp(blink.x, blink.y, sin((_Time.y + blink.w) * blink.z) * 0.5 + 0.5);
                float l = dot(light, float3(0.2126, 0.7152, 0.0722)) / Exposure();
                return f * lerp(lb.x, lb.y, saturate((l - lb.z) / max(lb.w - lb.z, 1e-4)));
            }

            float3 Emission(float3 base, float2 uv, float4 c, float4 p, float4 pan, float3 map, float mask)
            {
                if (p.z < 0.5) return 0;
                float3 e = Lin(map) * Lin(c.rgb) * p.x * mask;
                e *= lerp(1, base, p.y);
                return HueShift(e, p.w);
            }

            float3 Hash3(float2 p)
            {
                float3 q = float3(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)), dot(p, float2(419.2, 371.9)));
                return frac(sin(q) * 43758.5453);
            }

            float3 Glitter(float3 base, float3 light, float2 uv, float3 n, float3 v)
            {
                if (_GlitterParams2.z < 0.5) return 0;
                float mask = SAMPLE(_GlitterMask, uv).r;
                if (mask <= 0) return 0;
                // cells not smaller than ~3 pixels, otherwise it flickers
                float2 fw = fwidth(uv);
                float maxFreq = 0.33 / max(max(fw.x, fw.y), 1e-6);
                float freq = min(_GlitterParams.x, exp2(floor(log2(maxFreq))));
                float2 p = uv * freq;
                float2 cell = floor(p);
                float2 f = frac(p);
                float3 r = Hash3(cell);
                float2 center = 0.5 + (r.xy - 0.5) * _GlitterParams2.y;
                float size = lerp(_GlitterSize.x, _GlitterSize.y, r.z) * _GlitterParams.y;
                float d = length(f - center);
                float spark = 1 - smoothstep(size * 0.35, size * 0.5, d);
                // sparkle: random direction per cell, visible within the angle range to the view direction
                float3 rd = normalize(Hash3(cell + 17.3) * 2 - 1);
                rd = normalize(rd * sign(dot(rd, n)) + n * 0.5);
                float cosA = cos(radians(clamp(_GlitterParams2.x, 0.5, 90)));
                spark *= smoothstep(cosA, lerp(cosA, 1, 0.3), dot(rd, v));
                float3 gc = lerp(Lin(_GlitterColor.rgb), base, _GlitterParams.w);
                return gc * spark * mask * _GlitterParams.z * light;
            }

            UNITY_DECLARE_TEX2D_NOSAMPLER(_BumpMap);
            float _BumpScale;
            float4 _BumpST;

            // Normal map without mesh tangents: cotangent frame from screen-space derivatives (Schueler 2013).
            float3 PerturbNormal(float3 n, float3 p, float2 uv)
            {
                float3 dp1 = ddx(p), dp2 = ddy(p);
                float2 duv1 = ddx(uv), duv2 = ddy(uv);
                float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
                float3 t = dp2perp * duv1.x + dp1perp * duv2.x;
                float3 b = dp2perp * duv1.y + dp1perp * duv2.y;
                float len = max(dot(t, t), dot(b, b));
                if (len < 1e-20) return n;
                float inv = rsqrt(len);
                float3 tn = UNITY_SAMPLE_TEX2D_SAMPLER(_BumpMap, _MainTex, uv).rgb * 2 - 1;
                tn.xy *= _BumpScale;
                return normalize(tn.x * t * inv + tn.y * b * inv + max(tn.z, 1e-3) * n);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = UNITY_SAMPLE_TEX2D(_MainTex, i.uv) * _Color;
                tex.rgb = MainColor(tex.rgb);
                tex.a = saturate(tex.a + _ASAlphaMod);
                tex.rgb = RgbMask(tex.rgb, i.uv);
                tex.rgb = Decals(tex.rgb, i.uv);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                float3 base = Lin(tex.rgb);
                float3 n = normalize(i.wnorm);
                if (_BumpScale != 0) n = PerturbNormal(n, i.wpos, i.uv * _BumpST.xy + _BumpST.zw);
                float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                float ndv = abs(dot(n, v));
                float3 vn = normalize(mul((float3x3)UNITY_MATRIX_V, n));
                float3 light = ToonLight(n);

                float3 col = base * light;
                float3 emis = 0;

                Matcap(col, emis, base, light, vn, i.uv, SAMPLE(_Matcap0Tex, MatcapUV(vn, _Matcap0Params.y)).rgb,
                       _Matcap0Color, _Matcap0Mix, _Matcap0Params, _Matcap0Params2, SAMPLE(_Matcap0Mask, i.uv).r);
                Matcap(col, emis, base, light, vn, i.uv, SAMPLE(_Matcap1Tex, MatcapUV(vn, _Matcap1Params.y)).rgb,
                       _Matcap1Color, _Matcap1Mix, _Matcap1Params, _Matcap1Params2, SAMPLE(_Matcap1Mask, i.uv).r);
                Matcap(col, emis, base, light, vn, i.uv, SAMPLE(_Matcap2Tex, MatcapUV(vn, _Matcap2Params.y)).rgb,
                       _Matcap2Color, _Matcap2Mix, _Matcap2Params, _Matcap2Params2, SAMPLE(_Matcap2Mask, i.uv).r);
                Matcap(col, emis, base, light, vn, i.uv, SAMPLE(_Matcap3Tex, MatcapUV(vn, _Matcap3Params.y)).rgb,
                       _Matcap3Color, _Matcap3Mix, _Matcap3Params, _Matcap3Params2, SAMPLE(_Matcap3Mask, i.uv).r);

                col = Rim(col, base, light, ndv, i.uv, _Rim0Color, _Rim0Params, _Rim0Params2, SAMPLE(_Rim0Mask, i.uv).r);
                col = Rim(col, base, light, ndv, i.uv, _Rim1Color, _Rim1Params, _Rim1Params2, SAMPLE(_Rim1Mask, i.uv).r);

                float t = _Time.x;
                emis += Emission(base, i.uv, _Em0Color, _Em0Params, _Em0Pan,
                                 SAMPLE(_Em0Map, i.uv * _Em0MapST.xy + _Em0MapST.zw + _Em0Pan.xy * t).rgb,
                                 SAMPLE(_Em0Mask, i.uv * _Em0MaskST.xy + _Em0MaskST.zw + _Em0Pan.zw * t).r) * Pulse(_Em0Blink, _Em0Light, light);
                emis += Emission(base, i.uv, _Em1Color, _Em1Params, _Em1Pan,
                                 SAMPLE(_Em1Map, i.uv * _Em1MapST.xy + _Em1MapST.zw + _Em1Pan.xy * t).rgb,
                                 SAMPLE(_Em1Mask, i.uv * _Em1MaskST.xy + _Em1MaskST.zw + _Em1Pan.zw * t).r) * Pulse(_Em1Blink, _Em1Light, light);
                emis += Glitter(base, light, i.uv, n, v);

                fixed4 o = fixed4(Gam(Post(col + emis)), tex.a);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }

        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode"="ForwardAdd" }
            Blend [_SrcBlend] One
            ZWrite Off
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_SHADOW_COORDS(3)
            };

            v2f vert(appdata_full v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_SHADOW(o, v.texcoord1.xy);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = UNITY_SAMPLE_TEX2D(_MainTex, i.uv) * _Color;
                tex.rgb = MainColor(tex.rgb);
                tex.a = saturate(tex.a + _ASAlphaMod);
                tex.rgb = RgbMask(tex.rgb, i.uv);
                tex.rgb = Decals(tex.rgb, i.uv);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                UNITY_LIGHT_ATTENUATION(atten, i, i.wpos);
                fixed4 o = fixed4(tex.rgb * min(_LightColor0.rgb * atten * Exposure(), _LightCap) * 0.5, tex.a);
                o.rgb = Gam(Post(Lin(o.rgb)));
                UNITY_APPLY_FOG_COLOR(i.fogCoord, o, fixed4(0, 0, 0, 0));
                return o;
            }
            ENDCG
        }

        Pass
        {
            Name "OUTLINE"
            Tags { "LightMode"="Always" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_fog

            sampler2D _OutlineMask;
            fixed4 _OutlineColor;
            float _OutlineWidth;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                float2 uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                float mask = tex2Dlod(_OutlineMask, float4(uv, 0, 0)).r;
                float w = _OutlineWidth * 0.01 * mask;
                float4 p = v.vertex;
                p.xyz += normalize(v.normal) * w;
                // Without any width the whole pass is dropped (same for every vertex). A vertex where only the mask is 0
                // stays on the surface and the fragment clips it: sending single vertices out of view stretched the
                // triangles towards the screen centre (stripes on the score screen, task 035).
                o.pos = _OutlineWidth > 0 ? UnityObjectToClipPos(p) : float4(0, 0, -1, 1);
                o.uv = uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                clip(tex2D(_OutlineMask, i.uv).r - 0.001);
                fixed4 tex = UNITY_SAMPLE_TEX2D(_MainTex, i.uv) * _Color;
                tex.rgb = MainColor(tex.rgb);
                tex.a = saturate(tex.a + _ASAlphaMod);
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                fixed4 o = fixed4(Gam(Lin(_OutlineColor.rgb) * FlatLight()), 1);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.0
            #pragma multi_compile_shadowcaster

            struct v2f
            {
                V2F_SHADOW_CASTER;
                float2 uv : TEXCOORD1;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                if (_Cutoff > 0) clip(saturate(UNITY_SAMPLE_TEX2D(_MainTex, i.uv).a * _Color.a + _ASAlphaMod) - _Cutoff);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
