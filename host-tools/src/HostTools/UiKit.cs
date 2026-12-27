using System;
using System.Collections.Generic;
using HarmonyLib;
using HostTools.Logic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HostTools
{
    /// <summary>Colours, fields and font for own windows, like the game's lobby and the mod menu. Nothing is loaded from files.</summary>
    internal static class UiKit
    {
        public static readonly Color Bar = Hex(0x141312, 0.93f), Window = Hex(0x12100f, 0.94f), Field = Hex(0x0c0b0a, 0.88f),
            FieldLight = Hex(0x3a3836, 0.95f), Line = Color.white, LineDim = Hex(0x767472), Light = Hex(0xf0efee), Dim = Hex(0xb5b2b0),
            Blocked = Hex(0x807d7b), On = Hex(0x7ed63a), Off = Hex(0xe0592f), Warn = Hex(0xf2a33c);

        private const int Fine = 4; // graphics finer than shown: sharp edges also at 1440p/4K
        private static Sprite _thin, _thick;
        private static TMP_FontAsset _font;
        private static Material _shadowed;
        private static bool _fontFromGame;

        public static void Ensure()
        {
            if (_thin == null)
            {
                _thin = MakeBorder(2.5f);
                _thick = MakeBorder(4.5f);
            }
            if (_font == null || !_fontFromGame)
                FindFont();
        }

        private static Sprite MakeBorder(float line)
        {
            var art = new BorderArt(line, Fine);
            var tex = new Texture2D(art.Size, art.Size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixelData(art.Rgba, 0);
            tex.Apply(true, true);
            var sprite = Sprite.Create(tex, new Rect(0f, 0f, art.Size, art.Size), new Vector2(0.5f, 0.5f), 100f * Fine, 0,
                SpriteMeshType.FullRect, new Vector4(art.Border, art.Border, art.Border, art.Border));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        /// <summary>Font of the game's map view title (with its drop shadow), otherwise the most common font of the loaded texts.</summary>
        private static void FindFont()
        {
            try
            {
                var mapView = Traverse.Create(GameManager.UIController).Field("map_view_ui").GetValue<UIMapView>();
                var title = mapView != null ? Traverse.Create(mapView).Field("m_viewingMapText").GetValue<TextMeshProUGUI>() : null;
                if (title != null && title.font != null)
                {
                    _font = title.font;
                    _shadowed = title.fontSharedMaterial; // shared with the game, never changed
                    _fontFromGame = true;
                    return;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Window font: " + e.Message);
            }
            var counts = new Dictionary<TMP_FontAsset, int>();
            TMP_FontAsset best = null;
            foreach (TextMeshProUGUI t in Resources.FindObjectsOfTypeAll<TextMeshProUGUI>())
            {
                if (t == null || t.font == null)
                    continue;
                counts[t.font] = counts.TryGetValue(t.font, out int n) ? n + 1 : 1;
                if (best == null || counts[t.font] > counts[best])
                    best = t.font;
            }
            _font = best != null ? best : TMP_Settings.defaultFontAsset;
        }

        /// <summary>Element centred on the parent; pos = offset of its centre.</summary>
        public static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Fill the parent; positive values move inwards, negative outwards.</summary>
        public static void Stretch(RectTransform rt, float x = 0f, float y = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(x, y);
            rt.offsetMax = new Vector2(-x, -y);
        }

        /// <summary>Border around the parent; thick and white marks the selection like in the pause menu.</summary>
        public static Image Edge(Transform parent, Color color)
        {
            Image img = Plain("Edge", parent, Vector2.zero, Vector2.zero, color);
            Stretch(img.rectTransform);
            img.type = Image.Type.Sliced;
            SetEdge(img, color, false);
            return img;
        }

        public static void SetEdge(Image edge, Color color, bool thick)
        {
            edge.sprite = thick ? _thick : _thin;
            edge.color = color;
        }

        public static Image Plain(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var img = Rect(name, parent, pos, size).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Text that shrinks down to <paramref name="min"/> before it is cut off. No rich text: names are shown as they are.</summary>
        public static TextMeshProUGUI Text(string name, Transform parent, Vector2 pos, Vector2 size, string text, float font, float min,
            Color color, TextAlignmentOptions align, bool shadowed = true)
        {
            var t = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null)
                t.font = _font;
            if (shadowed && _shadowed != null)
                t.fontSharedMaterial = _shadowed;
            t.richText = false;
            t.raycastTarget = false;
            t.text = text;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.fontSize = font;
            t.enableAutoSizing = true;
            t.fontSizeMin = min;
            t.fontSizeMax = font;
            return t;
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Is the mouse over the element? (Overlay canvas: world corners are screen pixels.)</summary>
        public static bool Hit(RectTransform rt, Vector2 mouse)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy)
                return false;
            rt.GetWorldCorners(Corners);
            return mouse.x >= Corners[0].x && mouse.x <= Corners[2].x && mouse.y >= Corners[0].y && mouse.y <= Corners[2].y;
        }

        private static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    }
}
