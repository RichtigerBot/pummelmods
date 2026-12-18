using System.Collections.Generic;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>Task 025: drawing helpers (IMGUI) for the radial, the avatar list and the preview: flat rounded shapes in the
    /// chosen colour theme, ring segments from generated textures. Pixels: Logic/RadialArt.cs, colours: Logic/RadialTheme.cs.</summary>
    internal static class RadialView
    {
        private const int WheelSize = 768, MaskSize = 512;

        internal static readonly Color On = Hex(0x4be08a);

        private static RadialTheme _theme = RadialTheme.All[0];
        private static RadialTheme _wheelTheme;
        private static Texture2D _wheel, _disc, _chevron, _rim, _star, _starLine;
        private static readonly Dictionary<int, Texture2D> _segments = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<int, Texture2D> _edges = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<int, Texture2D> _arcs = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();

        /// <summary>Opacity of everything drawn here (animations); set it back to 1.</summary>
        internal static float Alpha = 1f;

        private static Color Faded(Color c) => new Color(c.r, c.g, c.b, c.a * Alpha);

        internal static RadialTheme Theme => _theme;
        internal static void UseTheme(string name) => _theme = RadialTheme.Find(name);

        internal static Color Hex(int rgb, float a = 1f) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);

        private static Texture2D Make(int n, byte[] px)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true)
                { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixelData(px, 0);
            t.Apply(true, true);
            return t;
        }

        private static Texture2D Cached(Dictionary<int, Texture2D> cache, int key, float degrees, float r0, float r1, float gap)
        {
            if (!cache.TryGetValue(key, out var t) || t == null)
                cache[key] = t = Make(MaskSize, RadialArt.Segment(MaskSize, degrees, r0, r1, gap));
            return t;
        }

        /// <summary>A generated round texture: its outer radius on screen, turned clockwise by deg.</summary>
        private static void Round(Texture2D t, Vector2 c, float radius, float deg, Color color)
        {
            var matrix = GUI.matrix;
            var old = GUI.color;
            if (deg != 0f)
                GUIUtility.RotateAroundPivot(deg, c);
            float h = radius * t.width / (t.width - 2f);
            GUI.color = Faded(color);
            GUI.DrawTexture(new Rect(c.x - h, c.y - h, 2 * h, 2 * h), t);
            GUI.color = old;
            GUI.matrix = matrix;
        }

        internal static void Wheel(Vector2 c, float outer)
        {
            if (_wheel == null || _wheelTheme != _theme)
            {
                if (_wheel != null)
                    Object.Destroy(_wheel);
                _wheel = Make(WheelSize, RadialArt.Wheel(WheelSize, _theme));
                _wheelTheme = _theme;
            }
            Round(_wheel, c, outer, 0, Color.white);
        }

        /// <summary>Fill of segment i of count.</summary>
        internal static void Segment(Vector2 c, float outer, int i, int count, Color color) =>
            Round(Cached(_segments, count, 360f / count, RadialArt.Hub + 0.012f, 0.945f, 4f), c, outer, RadialMenu.AngleOf(i, count), color);

        /// <summary>Bar along the outer edge of segment i of count (state, pointed at).</summary>
        internal static void Edge(Vector2 c, float outer, int i, int count, Color color) =>
            Round(Cached(_edges, count, 360f / count, 0.952f, 0.99f, 9f), c, outer, RadialMenu.AngleOf(i, count), color);

        /// <summary>Filled arc from the top, clockwise, value in %.</summary>
        internal static void Arc(Vector2 c, float outer, int value, Color color)
        {
            foreach (var p in RadialArt.ArcPieces(value))
            {
                float deg = p.Value * 3.6f;
                Round(Cached(_arcs, p.Value, deg + 0.6f, 0.60f, 0.80f, 0f), c, outer, p.Key * 3.6f + deg / 2f, color);
            }
        }

        internal static void Disc(Vector2 c, float radius, Color color) =>
            Round(_disc != null ? _disc : _disc = Make(128, RadialArt.Segment(128, 360, -1f, 1f, 0)), c, radius, 0, color);

        /// <summary>Thin circle.</summary>
        internal static void Rim(Vector2 c, float radius, Color color) =>
            Round(_rim != null ? _rim : _rim = Make(MaskSize, RadialArt.Segment(MaskSize, 360, 0.972f, 1f, 0)), c, radius, 0, color);

        /// <summary>Chevron; deg 0 = up, 90 = right, 180 = down, 270 = left.</summary>
        internal static void Chevron(Vector2 c, float size, float deg, Color color) =>
            Round(_chevron != null ? _chevron : _chevron = Make(64, RadialArt.Chevron(64)), c, size / 2f, deg, color);

        /// <summary>Star of a favourite: filled or outline.</summary>
        internal static void Star(Vector2 c, float size, bool filled, Color color)
        {
            if (_star == null)
            {
                _star = Make(64, RadialArt.Star(64, true));
                _starLine = Make(64, RadialArt.Star(64, false));
            }
            Round(filled ? _star : _starLine, c, size / 2f, 0, color);
        }

        internal static void Icon(Rect r, Texture icon)
        {
            var old = GUI.color;
            GUI.color = Faded(Color.white);
            GUI.DrawTexture(r, icon, ScaleMode.ScaleToFit, true);
            GUI.color = old;
        }

        /// <summary>Line between two segments, from the hub outwards.</summary>
        internal static void Divider(Vector2 c, float outer, float deg, Color color)
        {
            var matrix = GUI.matrix;
            var old = GUI.color;
            GUIUtility.RotateAroundPivot(deg, c);
            GUI.color = Faded(color);
            float w = Mathf.Max(1.5f, outer * 0.005f);
            GUI.DrawTexture(new Rect(c.x - w / 2, c.y - outer * 0.95f, w, outer * (0.95f - RadialArt.Hub)), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.matrix = matrix;
        }

        internal static void Panel(Rect r, Color color, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Faded(color), 0, radius);

        internal static void Frame(Rect r, Color color, float width, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Faded(color), width, radius);

        internal static GUIStyle Style(int size, TextAnchor anchor, bool bold, bool wrap)
        {
            int key = size * 64 + (int)anchor * 4 + (bold ? 2 : 0) + (wrap ? 1 : 0);
            if (!_styles.TryGetValue(key, out var st))
                _styles[key] = st = new GUIStyle(GUI.skin.label)
                {
                    fontSize = size, alignment = anchor, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap,
                    clipping = wrap ? TextClipping.Overflow : TextClipping.Clip, padding = new RectOffset(), margin = new RectOffset(),
                };
            return st;
        }

        internal static void Label(Rect r, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false)
        {
            var st = Style(size, anchor, bold, false);
            st.normal.textColor = Faded(color);
            GUI.Label(r, text, st);
        }

        /// <summary>Centred text with a soft shadow; long texts wrap and shrink (to 65 %) to fit.</summary>
        internal static void Text(Rect r, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var content = new GUIContent(text ?? "");
            int min = Mathf.Max(9, Mathf.RoundToInt(size * 0.65f));
            var st = Style(size, anchor, true, true);
            while (size > min && st.CalcHeight(content, r.width) > r.height)
                st = Style(--size, anchor, true, true);
            float o = Mathf.Max(1f, size * 0.07f);
            st.normal.textColor = new Color(0, 0, 0, 0.55f * color.a * Alpha);
            GUI.Label(new Rect(r.x, r.y + o, r.width, r.height), content, st);
            GUI.Label(new Rect(r.x + o, r.y + o, r.width, r.height), content, st);
            st.normal.textColor = Faded(color);
            GUI.Label(r, content, st);
        }
    }
}
