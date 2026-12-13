using System;
using System.Collections.Generic;
using HarmonyLib;
using ModMenue.Logic;
using TMPro;
using UnityEngine;

namespace ModMenue
{
    /// <summary>Colours, graphics and font: opaque, strong, thick dark outline, the game's font.</summary>
    internal static class Style
    {
        public static readonly Color Ink = Hex(0x1c172b);
        public static readonly Color Window = Hex(0x2b2140);
        public static readonly Color Row = Hex(0x45376e);
        public static readonly Color RowBlocked = Hex(0x2f2649);
        public static readonly Color Selected = Hex(0xffd23f);
        public static readonly Color Text = Color.white;
        public static readonly Color TextDim = Hex(0xb9b0d6);
        public static readonly Color TextBlocked = Hex(0x8a82a8);
        public static readonly Color On = Hex(0x3fd16b);
        public static readonly Color Off = Hex(0xe5484d);
        public static readonly Color Field = Hex(0x1f1830);
        public static readonly Color KeyCap = Hex(0xf4f1ff);
        public static readonly Color Warn = Hex(0xff8a1f);
        public static readonly Color Description = Hex(0x382b58);

        public static readonly Color[] PageColors =
        {
            Hex(0xff8a1f), Hex(0x2fa8ff), Hex(0xff4f9a), Hex(0x3fd16b), Hex(0x9b5cff), Hex(0x22c7b8),
        };

        public static Sprite Box, BoxFlat, Disc, Triangle;
        public static TMP_FontAsset Font;
        /// <summary>Font with outline: material of the game title (like "View Map"), otherwise our own with a thin outline.</summary>
        public static Material Outlined;
        public static bool FontFromGame;
        private static readonly Dictionary<IconKind, Sprite> IconSprites = new Dictionary<IconKind, Sprite>();

        // render graphics finer than shown (sharp edges also at 1440p/4K), mipmaps for small resolutions
        private const int Fine = 4;

        public static Sprite Icon(IconKind kind)
        {
            if (!IconSprites.TryGetValue(kind, out Sprite sp) || sp == null)
                IconSprites[kind] = sp = MakeSprite(ShapeArt.Icon(kind, 2), false, 2);
            return sp;
        }

        public static void Ensure()
        {
            if (Box == null)
            {
                Box = MakeSprite(ShapeArt.RoundedBox(96, 22f, 5f, true, Fine), true, Fine);
                BoxFlat = MakeSprite(ShapeArt.RoundedBox(64, 16f, 4f, false, Fine), true, Fine);
                Disc = MakeSprite(ShapeArt.Disc(64, 5f, Fine), false, Fine);
                Triangle = MakeSprite(ShapeArt.Triangle(48, 4f, Fine), false, Fine);
            }
            if (Font == null || !FontFromGame)
                FindFont();
        }

        public static Color Darker(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, 1f);

        private static Sprite MakeSprite(ShapeArt art, bool sliced, int scale)
        {
            var tex = new Texture2D(art.Width, art.Height, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                anisoLevel = 1,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixelData(art.Rgba, 0); // only level 0; Apply creates the mipmaps (LoadRawTextureData needs all levels)
            tex.Apply(true, true);
            float b = sliced ? art.Border : 0f;
            var sprite = Sprite.Create(tex, new Rect(0, 0, art.Width, art.Height), new Vector2(0.5f, 0.5f), 100f * scale, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>The game's font: title of the map view, otherwise the most common font of the loaded texts.</summary>
        private static void FindFont()
        {
            TMP_FontAsset found = null;
            Material titleMaterial = null;
            try
            {
                object ui = GameManager.UIController;
                if (ui != null)
                {
                    object mapView = Traverse.Create(ui).Field("map_view_ui").GetValue();
                    var title = mapView != null ? Traverse.Create(mapView).Field("m_viewingMapText").GetValue<TextMeshProUGUI>() : null;
                    if (title != null)
                    {
                        found = title.font;
                        titleMaterial = title.fontSharedMaterial;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.LogOnce("font1", "Font (map view): " + e.Message);
            }
            if (found == null)
            {
                var counts = new Dictionary<TMP_FontAsset, int>();
                foreach (TextMeshProUGUI t in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
                    if (t != null && t.font != null)
                        counts[t.font] = counts.TryGetValue(t.font, out int n) ? n + 1 : 1;
                int best = 0;
                foreach (var kv in counts)
                    if (kv.Value > best)
                    {
                        best = kv.Value;
                        found = kv.Key;
                    }
            }
            FontFromGame = found != null;
            if (found == null)
                found = TMP_Settings.defaultFontAsset;
            if (found == null || (found == Font && Outlined != null))
                return;
            Font = found;
            if (titleMaterial != null)
            {
                Outlined = titleMaterial; // like the game's titles, do not change (shared)
                Plugin.Log.LogInfo($"Font: {found.name}, outline material {titleMaterial.name} from the game");
                return;
            }
            Outlined = new Material(found.material) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // keep the outline thin: too wide and it eats the letters (then the font looks black)
                Outlined.EnableKeyword(ShaderUtilities.Keyword_Outline);
                Outlined.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.12f);
                Outlined.SetColor(ShaderUtilities.ID_OutlineColor, Ink);
                Outlined.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                Outlined.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.6f));
                Outlined.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
                Outlined.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.2f);
            }
            catch (Exception e)
            {
                Plugin.LogOnce("font2", "Font outline: " + e.Message);
            }
            Plugin.Log.LogInfo($"Font: {found.name} (from the game: {FontFromGame})");
        }

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
    }
}
