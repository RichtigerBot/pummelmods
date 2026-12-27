using System;

namespace ModMenue.Logic
{
    /// <summary>
    /// Graphics in the style of the game's menus, computed (no files): white frames with cut corners, square borders,
    /// low-poly tiles, a triangle pattern and flat icons with a drop shadow. Everything is white or grey, Unity tints it
    /// with the element's colour. RGBA32, row 0 = bottom (like Unity textures).
    /// </summary>
    public sealed class ShapeArt
    {
        public int Width { get; }
        public int Height { get; }
        public byte[] Rgba { get; }
        /// <summary>Border for 9-slice in pixels (left, bottom, right, top); all 0 for shapes that do not stretch.</summary>
        public float Left { get; private set; }
        public float Bottom { get; private set; }
        public float Right { get; private set; }
        public float Top { get; private set; }

        private ShapeArt(int w, int h)
        {
            Width = w;
            Height = h;
            Rgba = new byte[w * h * 4];
        }

        // ---------- the main menu's button frame ----------

        /// <summary>Cut corners of <see cref="Frame"/> and <see cref="Plate"/> (design pixels).</summary>
        private const float SmallCut = 5f, TileCut = 17f;

        /// <summary>
        /// White frame like the buttons of the main menu: square icon area on the left, text area on the right, large cut
        /// bottom right. <paramref name="notches"/> adds the small nicks in the edge; only for a fixed size, they would stretch.
        /// </summary>
        public static ShapeArt Frame(int w, int h, float tile, float line, float cut, bool notches, int scale)
        {
            var outer = Outline(w, h, cut, notches);
            var icon = new[]
            {
                (line, line), (line, h - line - TileCut), (line + TileCut, h - line), (tile, h - line), (tile, line),
            };
            // the diagonal of the opening runs parallel to the outer one, one line width further in
            float c = cut + line * 0.4142f - line;
            var text = new[]
            {
                (tile + line, line), (tile + line, h - line), (w - line, h - line), (w - line, line + c), (w - line - c, line),
            };
            var art = new ShapeArt(w * scale, h * scale);
            art.Fill(scale, (x, y) => Math.Max(PolygonDistance(outer, x, y),
                -Math.Min(PolygonDistance(icon, x, y), PolygonDistance(text, x, y))));
            art.SetBorder(scale, tile + line + 2f, line + cut + 2f, line + cut + 2f, line + TileCut + 2f);
            return art;
        }

        /// <summary>The area behind a <see cref="Frame"/>, slightly smaller so that nothing shows outside of it.</summary>
        public static ShapeArt Plate(int w, int h, float cut, int scale)
        {
            var outer = Outline(w, h, cut, false);
            var art = new ShapeArt(w * scale, h * scale);
            art.Fill(scale, (x, y) => PolygonDistance(outer, x, y) + 1.5f);
            art.SetBorder(scale, SmallCut + 3f, cut + 3f, cut + 3f, SmallCut + 3f);
            return art;
        }

        private static (float, float)[] Outline(float w, float h, float cut, bool notches)
        {
            const float s = SmallCut;
            if (!notches)
                return new[] { (0f, s), (0f, h - s), (s, h), (w - s, h), (w, h - s), (w, cut), (w - cut, 0f), (s, 0f) };
            float top = w * 0.5f, bottom = w - cut - 12f;
            return new[]
            {
                (0f, s), (0f, h - s), (s, h), (top - 5f, h), (top, h - 3f), (top + 4f, h), (w - s, h), (w, h - s),
                (w, h * 0.72f), (w - 2.5f, h * 0.62f), (w, h * 0.55f), (w, cut), (w - cut, 0f),
                (bottom + 4f, 0f), (bottom, 2.5f), (bottom - 6f, 0f), (s, 0f),
            };
        }

        // ---------- lobby and pause menu ----------

        /// <summary>Square, hollow border like the fields of the lobby (thin) and the buttons of the pause menu (thick).</summary>
        public static ShapeArt Border(float line, int scale)
        {
            int size = (int)Math.Ceiling(line) * 2 + 6;
            var art = new ShapeArt(size * scale, size * scale);
            float half = size / 2f;
            // half a design pixel of space, so the outer edge is smooth as well
            art.Fill(scale, (x, y) =>
            {
                float d = BoxDistance(x - half, y - half, half - 0.5f, half - 0.5f, 0f);
                return Math.Max(d, -(d + line));
            });
            art.SetBorder(scale, line + 1.5f, line + 1.5f, line + 1.5f, line + 1.5f);
            return art;
        }

        /// <summary>Arrow to the right like in the lobby: light outline, dark inside.</summary>
        public static ShapeArt Arrow(int size, int scale)
        {
            float s = size / 48f;
            var pts = new[] { (7f * s, 7f * s), (7f * s, 41f * s), (43f * s, 24f * s) };
            var art = new ShapeArt(size * scale, size * scale);
            for (int iy = 0; iy < art.Height; iy++)
                for (int ix = 0; ix < art.Width; ix++)
                {
                    float d = PolygonDistance(pts, (ix + 0.5f) / scale, (iy + 0.5f) / scale) * scale;
                    float all = Coverage(d), inside = Coverage(d + 4.5f * s * scale);
                    if (all <= 0f)
                        continue;
                    float white = 1f - 0.78f * inside;
                    art.Set(ix, iy, white, all * (1f - 0.25f * inside));
                }
            return art;
        }

        // ---------- surfaces ----------

        /// <summary>Low-poly surface of the icon tiles: irregular cells in slightly different shades.</summary>
        public static ShapeArt Facets(int size, int cells, int seed)
        {
            var rnd = new Random(seed);
            var px = new float[cells];
            var py = new float[cells];
            var shade = new float[cells];
            for (int i = 0; i < cells; i++)
            {
                px[i] = (float)rnd.NextDouble() * size;
                py[i] = (float)rnd.NextDouble() * size;
                shade[i] = 0.80f + 0.16f * (float)rnd.NextDouble();
            }
            var art = new ShapeArt(size, size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d1 = float.MaxValue, d2 = float.MaxValue;
                    int c1 = 0, c2 = 0;
                    for (int i = 0; i < cells; i++)
                    {
                        float d = Sq(x + 0.5f - px[i]) + Sq(y + 0.5f - py[i]);
                        if (d < d1)
                        {
                            d2 = d1;
                            c2 = c1;
                            d1 = d;
                            c1 = i;
                        }
                        else if (d < d2)
                        {
                            d2 = d;
                            c2 = i;
                        }
                    }
                    // blend over one pixel at the edge between two cells
                    float edge = Clamp01(((float)Math.Sqrt(d2) - (float)Math.Sqrt(d1)) * 0.5f + 0.5f);
                    float light = shade[c1] * edge + shade[c2] * (1f - edge);
                    art.Set(x, y, light * (0.94f + 0.10f * y / size), 1f);
                }
            return art;
        }

        /// <summary>
        /// Repeating background pattern of the pause menu: columns of triangles pointing right, every second one moved by half.
        /// Only opacity differs; the element's colour gives the strength.
        /// </summary>
        public static ShapeArt Triangles(int column, int height)
        {
            var art = new ShapeArt(column * 2, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < column * 2; x++)
                {
                    bool second = x >= column;
                    float fx = (x % column + 0.5f) / column;
                    float fy = (y + 0.5f + (second ? height / 2f : 0f)) % height / height;
                    // tip at the right in the middle: height of the triangle shrinks to the right
                    float inside = Coverage((Math.Abs(fy - 0.5f) - 0.5f * (1f - fx)) * height * 0.8f);
                    art.Set(x, y, 1f, (second ? 0.15f : 0.35f) + (second ? 0.45f : 0.65f) * inside);
                }
            return art;
        }

        // ---------- icons ----------

        /// <summary>Icon (design on 128×128, y up): white silhouette with the game's hard shadow to the bottom right.</summary>
        public static ShapeArt Icon(IconKind kind, int scale = 1)
        {
            const int size = 128;
            Func<float, float, float> sdf = Icons.Get(kind);
            var art = new ShapeArt(size * scale, size * scale);
            for (int iy = 0; iy < art.Height; iy++)
                for (int ix = 0; ix < art.Width; ix++)
                {
                    float x = (ix + 0.5f) / scale, y = (iy + 0.5f) / scale;
                    float fill = Coverage(sdf(x, y) * scale);
                    float shadow = 0.45f * Clamp01(0.5f - sdf(x - 4f, y + 4f) * 0.6f);
                    float a = fill + shadow * (1f - fill);
                    if (a > 0f)
                        art.Set(ix, iy, fill / a, a);
                }
            return art;
        }

        // ---------- helpers ----------

        private void Fill(int scale, Func<float, float, float> sdf)
        {
            for (int iy = 0; iy < Height; iy++)
                for (int ix = 0; ix < Width; ix++)
                    // colour stays white everywhere: mipmaps then have no dark fringe
                    Set(ix, iy, 1f, Coverage(sdf((ix + 0.5f) / scale, (iy + 0.5f) / scale) * scale));
        }

        private void SetBorder(int scale, float left, float bottom, float right, float top)
        {
            Left = (float)Math.Ceiling(left) * scale;
            Bottom = (float)Math.Ceiling(bottom) * scale;
            Right = (float)Math.Ceiling(right) * scale;
            Top = (float)Math.Ceiling(top) * scale;
        }

        private void Set(int x, int y, float grey, float alpha)
        {
            int i = (y * Width + x) * 4;
            Rgba[i] = Rgba[i + 1] = Rgba[i + 2] = ToByte(grey);
            Rgba[i + 3] = ToByte(alpha);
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

        private static float Coverage(float d) => Clamp01(0.5f - d);
        private static float Sq(float v) => v * v;
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static byte ToByte(float v) => (byte)Math.Round(Clamp01(v) * 255f);
    }
}
