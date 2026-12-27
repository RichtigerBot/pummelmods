using UnityEngine;

namespace AvatarSkins
{
    /// <summary>
    /// IMGUI skin for the own windows (sync, performance) like the fields in the game's lobby: dark areas, grey borders,
    /// white under the mouse. Use inside OnGUI: <c>var old = GameSkin.Begin(); … GUI.skin = old;</c>
    /// </summary>
    internal static class GameSkin
    {
        private static readonly Color Dark = Rgb(0x12100f, 0.95f), Field = Rgb(0x0c0b0a, 0.95f), Light = Rgb(0x3a3836, 1f),
            Grey = Rgb(0x767472, 1f), Text = Rgb(0xf0efee, 1f), Dim = Rgb(0xb5b2b0, 1f), Green = Rgb(0x7ed63a, 1f);

        private static GUISkin _skin;

        /// <summary>Switches to this skin and returns the one before.</summary>
        internal static GUISkin Begin()
        {
            GUISkin old = GUI.skin;
            if (_skin == null)
                _skin = Build(old);
            GUI.skin = _skin;
            return old;
        }

        private static GUISkin Build(GUISkin from)
        {
            GUISkin s = Object.Instantiate(from);
            s.hideFlags = HideFlags.HideAndDontSave;
            Texture2D box = Frame(Dark, Grey), field = Frame(Field, Grey), hover = Frame(Light, Color.white);

            Paint(s.box, box, box, box, Text, Text);
            s.box.border = new RectOffset(4, 4, 4, 4);
            s.box.padding = new RectOffset(14, 14, 12, 12);

            Paint(s.window, box, box, box, Text, Text);
            s.window.border = new RectOffset(4, 4, 4, 4);
            s.window.padding = new RectOffset(16, 16, 34, 14);
            s.window.contentOffset = new Vector2(0f, -24f);
            s.window.overflow = new RectOffset();
            s.window.fontSize = 17;
            s.window.fontStyle = FontStyle.Bold;

            Paint(s.button, field, hover, hover, Text, Color.white);
            s.button.border = new RectOffset(4, 4, 4, 4);
            s.button.padding = new RectOffset(12, 12, 6, 6);
            s.button.overflow = new RectOffset();

            Paint(s.textField, field, hover, hover, Text, Color.white);
            s.textField.border = new RectOffset(4, 4, 4, 4);
            s.textField.padding = new RectOffset(8, 8, 5, 5);

            s.label.normal.textColor = Text;

            Texture2D off = Mark(Grey, false), offHover = Mark(Color.white, false), on = Mark(Green, true), onHover = Mark(Color.white, true);
            GUIStyle t = s.toggle;
            Set(t.normal, off, Dim);
            Set(t.hover, offHover, Color.white);
            Set(t.active, offHover, Color.white);
            Set(t.focused, off, Dim);
            Set(t.onNormal, on, Text);
            Set(t.onHover, onHover, Color.white);
            Set(t.onActive, onHover, Color.white);
            Set(t.onFocused, on, Text);
            // the square keeps its size top left, only the empty rest of the texture is stretched
            t.border = new RectOffset(MarkSize, 0, MarkSize, 0);
            t.padding = new RectOffset(MarkSize + 8, 0, 1, 1);
            t.overflow = new RectOffset();
            t.fixedHeight = 0f;
            return s;
        }

        private static void Paint(GUIStyle s, Texture2D normal, Texture2D hover, Texture2D active, Color text, Color hoverText)
        {
            Set(s.normal, normal, text);
            Set(s.hover, hover, hoverText);
            Set(s.active, active, hoverText);
            Set(s.focused, normal, text);
            Set(s.onNormal, normal, text);
            Set(s.onHover, hover, hoverText);
            Set(s.onActive, active, hoverText);
            Set(s.onFocused, normal, text);
        }

        private static void Set(GUIStyleState state, Texture2D background, Color text)
        {
            state.background = background;
            state.textColor = text;
        }

        /// <summary>Square area with a border of two pixels, stretchable.</summary>
        private static Texture2D Frame(Color fill, Color line)
        {
            const int n = 12;
            return Make(n, n, (x, y) => x < 2 || y < 2 || x >= n - 2 || y >= n - 2 ? line : fill);
        }

        private const int MarkSize = 18;

        /// <summary>Tick box: empty or with a filled square, one empty pixel to the right and below for the stretched part.</summary>
        private static Texture2D Mark(Color line, bool on)
        {
            const int n = MarkSize;
            return Make(n + 1, n + 1, (x, y) =>
            {
                y--; // row 0 = bottom, empty
                if (x >= n || y < 0)
                    return Color.clear;
                int edge = Mathf.Min(Mathf.Min(x, n - 1 - x), Mathf.Min(y, n - 1 - y));
                return edge < 2 || (on && edge >= 5) ? line : Field;
            });
        }

        private static Texture2D Make(int w, int h, System.Func<int, int, Color> pixel)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    t.SetPixel(x, y, pixel(x, y));
            t.Apply(false, true);
            return t;
        }

        private static Color Rgb(int rgb, float a) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
    }
}
