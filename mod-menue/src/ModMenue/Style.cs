using System;
using System.Collections.Generic;
using HarmonyLib;
using ModMenue.Logic;
using TMPro;
using UnityEngine;

namespace ModMenue
{
    /// <summary>Colours, graphics and font like the game's menus: dark transparent areas, white and grey lines, coloured icon tiles.</summary>
    internal static class Style
    {
        public static readonly Color Line = Color.white;
        public static readonly Color LineDim = Hex(0x767472);
        public static readonly Color Bar = Hex(0x141312, 0.93f);
        public static readonly Color Panel = Hex(0x12100f, 0.80f);
        public static readonly Color Field = Hex(0x0c0b0a, 0.88f);
        public static readonly Color FieldSelected = Hex(0x3a3836, 0.95f);
        public static readonly Color Text = Hex(0xf0efee);
        public static readonly Color TextDim = Hex(0xb5b2b0);
        public static readonly Color TextBlocked = Hex(0x807d7b);
        // the coloured buttons at the bottom of the lobby
        public static readonly Color On = Hex(0x7ed63a);
        public static readonly Color Off = Hex(0xe0592f);
        public static readonly Color Warn = Hex(0xf2a33c);

        // tiles of the main menu
        private static readonly Color Blue = Hex(0x3466b0), Green = Hex(0x2f9d6e), Grey = Hex(0x565554), Teal = Hex(0x47aaa4),
            Orange = Hex(0xd98f3f), Purple = Hex(0x7a55b5);
        private static readonly Color[] Others = { Purple, Teal, Grey };

        /// <summary>Tile colour of a mod; the same in the menu and in notifications.</summary>
        public static Color ColorOf(string guid)
        {
            switch (guid)
            {
                case "hosttools.pummelparty": return Orange;
                case "avatarskins.pummelparty": return Blue;
                case "gametracking.pummelparty": return Green;
                case "gametracking.mapshot": return Teal;
                case MyPluginInfo.PLUGIN_GUID: return Grey;
            }
            int sum = 0;
            foreach (char c in guid ?? "")
                sum += c;
            return Others[sum % Others.Length];
        }

        /// <summary>Size of the page buttons; their frame is drawn for exactly this size (with nicks in the edge).</summary>
        public const int TabW = 370, TabH = 78, TabTile = 80;
        public const int NoteTile = 78;
        private const float FrameLine = 5f, TabCut = 34f, NoteCut = 26f;

        public static Sprite TabFrame, TabPlate, NoteFrame, NotePlate, Thin, Thick, Arrow, Facets, Triangles;
        public static TMP_FontAsset Font;
        /// <summary>Font with the hard drop shadow of the game's menu texts (its own material), otherwise our own.</summary>
        public static Material Shadowed;
        public static bool FontFromGame;
        private static readonly Dictionary<IconKind, Sprite> IconSprites = new Dictionary<IconKind, Sprite>();

        // render graphics finer than shown (sharp edges also at 1440p/4K), mipmaps for small resolutions
        private const int Fine = 2;

        public static Sprite Icon(IconKind kind)
        {
            if (!IconSprites.TryGetValue(kind, out Sprite sp) || sp == null)
                IconSprites[kind] = sp = MakeSprite(ShapeArt.Icon(kind), 1);
            return sp;
        }

        public static void Ensure()
        {
            if (Thin == null)
            {
                TabFrame = MakeSprite(ShapeArt.Frame(TabW, TabH, TabTile, FrameLine, TabCut, true, Fine), Fine, sliced: false);
                TabPlate = MakeSprite(ShapeArt.Plate(TabW, TabH, TabCut, Fine), Fine, sliced: false);
                NoteFrame = MakeSprite(ShapeArt.Frame(140, 78, NoteTile, FrameLine, NoteCut, false, Fine), Fine);
                NotePlate = MakeSprite(ShapeArt.Plate(80, 78, NoteCut, Fine), Fine);
                Thin = MakeSprite(ShapeArt.Border(2.5f, 4), 4);
                Thick = MakeSprite(ShapeArt.Border(4.5f, 4), 4);
                Arrow = MakeSprite(ShapeArt.Arrow(48, Fine), Fine);
                Facets = MakeSprite(ShapeArt.Facets(128, 26, 5), 1);
                Triangles = MakeSprite(ShapeArt.Triangles(64, 96), 1, repeat: true);
            }
            if (Font == null || !FontFromGame)
                FindFont();
        }

        public static Color Darker(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, c.a);

        private static Sprite MakeSprite(ShapeArt art, int scale, bool sliced = true, bool repeat = false)
        {
            var tex = new Texture2D(art.Width, art.Height, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                anisoLevel = 1,
                wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixelData(art.Rgba, 0); // only level 0; Apply creates the mipmaps (LoadRawTextureData needs all levels)
            tex.Apply(true, true);
            Vector4 border = sliced ? new Vector4(art.Left, art.Bottom, art.Right, art.Top) : Vector4.zero;
            var sprite = Sprite.Create(tex, new Rect(0, 0, art.Width, art.Height), new Vector2(0.5f, 0.5f), 100f * scale, 0,
                SpriteMeshType.FullRect, border);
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
            if (found == null || (found == Font && Shadowed != null))
                return;
            Font = found;
            if (titleMaterial != null)
            {
                Shadowed = titleMaterial; // shared with the game, never changed
                Plugin.Log.LogInfo($"Font: {found.name}, material {titleMaterial.name} from the game");
                return;
            }
            Shadowed = new Material(found.material) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                Shadowed.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                Shadowed.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.7f));
                Shadowed.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.6f);
                Shadowed.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
            }
            catch (Exception e)
            {
                Plugin.LogOnce("font2", "Font shadow: " + e.Message);
            }
            Plugin.Log.LogInfo($"Font: {found.name} (from the game: {FontFromGame})");
        }

        private static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    }
}
