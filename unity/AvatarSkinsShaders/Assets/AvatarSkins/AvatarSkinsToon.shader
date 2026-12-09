// Toon shader for avatar-skins (built-in render pipeline, Unity 2021.3).
// Reproduces part of Poiyomi: flat lighting, 2 rim lights, 4 matcaps, 2 emissions, glitter, outline.
// The mod sets the values from extras.avatarSkinsToon of the VRM file.
Shader "AvatarSkins/Toon"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff (0 = off)", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        _LightCap ("Light Cap", Float) = 1
        _MinLight ("Min Light", Float) = 0.1

        // Normal map (tangent space, OpenGL convention); _BumpScale 0 = off. Tangents come from screen-space derivatives.
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 0
        _BumpST ("Normal Tiling/Offset", Vector) = (1,1,0,0)

        // Rim: Params = (width, sharpness, brightness, exponent), Params2 = (base colour, strength, on, light)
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
        _Em1Map ("Emission 1", 2D) = "white" {}
        _Em1Mask ("Emission 1 Mask", 2D) = "white" {}
        _Em1Color ("Emission 1 Color", Color) = (1,1,1,1)
        _Em1Params ("Emission 1 Params", Vector) = (0,0,0,0)
        _Em1Pan ("Emission 1 Pan", Vector) = (0,0,0,0)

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

    // Set globally by the mod (config Brightness/Shading); 0 = not set
    float _AvatarSkinsExposure, _AvatarSkinsShade;

    float Exposure() { return _AvatarSkinsExposure > 0 ? _AvatarSkinsExposure : 0.65; }

    // Ambient light from the normal's direction plus main light with a soft shadow side (half Lambert),
    // times brightness. Instead of pure flat light, which clips to full brightness in the game.
    float3 ToonLight(float3 n)
    {
        float3 amb = Lin(ShadeSH9(float4(n, 1)));
        float3 ldir = normalize(_WorldSpaceLightPos0.xyz + float3(0, 1e-4, 0));
        float wrap = saturate(dot(n, ldir) * 0.5 + 0.5);
        float shade = lerp(1, wrap, saturate(_AvatarSkinsShade));
        float3 l = (amb + Lin(_LightColor0.rgb) * shade) * Exposure();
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

            float3 Rim(float3 col, float3 base, float3 light, float ndv, float2 uv, fixed4 c, float4 p, float4 p2, float mask)
            {
                if (p2.z < 0.5) return col;
                float width = max(p.x, 1e-3);
                float rim = 1 - smoothstep(min(p.y, width), width, ndv);
                rim = pow(saturate(rim), max(p.w, 0.05)) * c.a * mask;
                float3 rc = Lin(c.rgb) * lerp(1, base, p2.x) * p.z;
                rc *= lerp(1, light, p2.w);
                return col + rc * rim * p2.y;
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
                                 SAMPLE(_Em0Map, i.uv + _Em0Pan.xy * t).rgb, SAMPLE(_Em0Mask, i.uv + _Em0Pan.zw * t).r);
                emis += Emission(base, i.uv, _Em1Color, _Em1Params, _Em1Pan,
                                 SAMPLE(_Em1Map, i.uv + _Em1Pan.xy * t).rgb, SAMPLE(_Em1Mask, i.uv + _Em1Pan.zw * t).r);
                emis += Glitter(base, light, i.uv, n, v);

                fixed4 o = fixed4(Gam(col + emis), tex.a);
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
                if (_Cutoff > 0) clip(tex.a - _Cutoff);
                UNITY_LIGHT_ATTENUATION(atten, i, i.wpos);
                fixed4 o = fixed4(tex.rgb * min(_LightColor0.rgb * atten * Exposure(), _LightCap) * 0.5, tex.a);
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
                o.pos = w > 0 ? UnityObjectToClipPos(p) : float4(0, 0, -1, 1); // discard without width
                o.uv = uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = UNITY_SAMPLE_TEX2D(_MainTex, i.uv) * _Color;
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
                if (_Cutoff > 0) clip(UNITY_SAMPLE_TEX2D(_MainTex, i.uv).a * _Color.a - _Cutoff);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
