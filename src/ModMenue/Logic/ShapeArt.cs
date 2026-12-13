using System;

namespace ModMenue.Logic
{
    /// <summary>
    /// Graphics in the game's comic style, procedural (no files): white area with a slight gradient, thick dark
    /// outline, soft drop shadow. Unity tints the area with the element's colour; the outline stays
    /// dark. RGBA32, row 0 = bottom (like Unity textures).
    /// </summary>
    public sealed class ShapeArt
    {
        public static readonly byte[] OutlineRgb = { 0x1c, 0x17, 0x2b };
        /// <summary>Shadow offset downwards (design pixels).</summary>
        public const float ShadowOffset = 4f;

        public int Width { get; }
        public int Height { get; }
        public byte[] Rgba { get; }
        /// <summary>Border for 9-slice (left, bottom, right, top) in pixels; 0 for shapes that do not stretch.</summary>
        public float Border { get; private set; }

        private ShapeArt(int w, int h)
        {
            Width = w;
            Height = h;
            Rgba = new byte[w * h * 4];
        }

        /// <summary>
        /// Rounded rectangle for 9-slice (fields, buttons, windows). <paramref name="scale"/> renders finer
        /// (all sizes times scale); in Unity pixelsPerUnit is multiplied by scale as well, so the size stays the same.
        /// </summary>
        public static ShapeArt RoundedBox(int size = 96, float radius = 22f, float outline = 5f, bool shadow = true, int scale = 1)
        {
            // border big enough for outline and shadow to fit (otherwise the corners get cut off outside)
            float pad = outline + (shadow ? ShadowOffset + 2f : 1.5f);
            float half = size / 2f - pad;
            float r = Math.Min(radius, half);
            int n = size * scale;
            var art = new ShapeArt(n, n);
            art.Render(Scaled((x, y) => BoxDistance(x - size / 2f, y - size / 2f, half, half, r), scale), outline * scale, shadow, n, scale);
            art.Border = (float)Math.Ceiling(pad + r + 2f) * scale;
            return art;
        }

        /// <summary>Filled circle with outline (knob of a switch).</summary>
        public static ShapeArt Disc(int size = 64, float outline = 5f, int scale = 1)
        {
            float rad = size / 2f - outline - ShadowOffset - 1.5f;
            int n = size * scale;
            var art = new ShapeArt(n, n);
            art.Render(Scaled((x, y) => (float)Math.Sqrt(Sq(x - size / 2f) + Sq(y - size / 2f)) - rad, scale), outline * scale, true, n, scale);
            return art;
        }

        /// <summary>Triangle, tip to the right (arrows for ← →, selection marker).</summary>
        public static ShapeArt Triangle(int size = 48, float outline = 4f, int scale = 1)
        {
            float s = size / 48f;
            var pts = new[] { (15f * s, 11f * s), (36f * s, 24f * s), (15f * s, 37f * s) };
            int n = size * scale;
            var art = new ShapeArt(n, n);
            art.Render(Scaled((x, y) => PolygonDistance(pts, x, y) - 2.5f * s, scale), outline * scale, false, n, scale);
            return art;
        }

        /// <summary>Icon (design on 128×128, y up), white with dark outline and shadow.</summary>
        public static ShapeArt Icon(IconKind kind, int scale = 1)
        {
            const int size = 128;
            int n = size * scale;
            var art = new ShapeArt(n, n);
            art.Render(Scaled(Icons.Get(kind), scale), 7f * scale, true, n, scale);
            return art;
        }

        private static Func<float, float, float> Scaled(Func<float, float, float> sdf, int scale) =>
            scale == 1 ? sdf : (x, y) => sdf(x / scale, y / scale) * scale;

        private void Render(Func<float, float, float> sdf, float outline, bool shadow, float gradientHeight, int scale = 1)
        {
            for (int iy = 0; iy < Height; iy++)
            {
                for (int ix = 0; ix < Width; ix++)
                {
                    float x = ix + 0.5f, y = iy + 0.5f;
                    float d = sdf(x, y);
                    float fillA = Coverage(d, 0f);
                    float lineA = Coverage(d, outline) - fillA; // ring around the outside of the area
                    if (lineA < 0f) lineA = 0f;
                    float shadowA = 0f;
                    if (shadow)
                    {
                        // shadow = the same shape including the outline, only moved down: same corner radius
                        float ds = sdf(x, y + ShadowOffset * scale);
                        shadowA = 0.5f * Coverage(ds, outline);
                    }

                    // gradient: light at the top, a bit darker at the bottom
                    float t = y / gradientHeight;
                    float shade = 0.84f + 0.16f * Clamp01(t);
                    // light gloss stripe just below the top edge
                    float rim = SmoothStep(-6f * scale, -1f * scale, d) * Clamp01((t - 0.55f) * 3f);
                    shade = Math.Min(1f, shade + 0.1f * rim);

                    // layers: shadow (black) < outline (dark) < area (grey → gets tinted)
                    float r = 0f, g = 0f, b = 0f, a = shadowA;
                    Over(ref r, ref g, ref b, ref a, OutlineRgb[0] / 255f, OutlineRgb[1] / 255f, OutlineRgb[2] / 255f, lineA + fillA);
                    Over(ref r, ref g, ref b, ref a, shade, shade, shade, fillA);
                    int i = (iy * Width + ix) * 4;
                    if (a > 0f)
                    {
                        Rgba[i] = ToByte(r / a);
                        Rgba[i + 1] = ToByte(g / a);
                        Rgba[i + 2] = ToByte(b / a);
                        Rgba[i + 3] = ToByte(a);
                    }
                }
            }
        }

        // premultiplied mixing, divide by a at the end
        private static void Over(ref float r, ref float g, ref float b, ref float a, float sr, float sg, float sb, float sa)
        {
            if (sa <= 0f)
                return;
            if (sa > 1f) sa = 1f;
            r = sr * sa + r * (1f - sa);
            g = sg * sa + g * (1f - sa);
            b = sb * sa + b * (1f - sa);
            a = sa + a * (1f - sa);
        }

        public static float BoxDistance(float px, float py, float hx, float hy, float r)
        {
            float qx = Math.Abs(px) - hx + r, qy = Math.Abs(py) - hy + r;
            float ox = Math.Max(qx, 0f), oy = Math.Max(qy, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - r;
        }

        public static float PolygonDistance((float X, float Y)[] pts, float x, float y)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                var a = pts[j];
                var b = pts[i];
                float ex = b.X - a.X, ey = b.Y - a.Y, wx = x - a.X, wy = y - a.Y;
                float h = Clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
                float dx = wx - ex * h, dy = wy - ey * h;
                best = Math.Min(best, dx * dx + dy * dy);
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }
            float dist = (float)Math.Sqrt(best);
            return inside ? -dist : dist;
        }

        private static float Coverage(float d, float radius) => Clamp01(radius - d + 0.5f);
        private static float Sq(float v) => v * v;
        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static byte ToByte(float v) => (byte)Math.Round(Clamp01(v) * 255f);
    }
}
