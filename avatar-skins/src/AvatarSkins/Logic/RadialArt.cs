using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>
    /// Task 025: pixels for the radial's textures (RGBA, 4 bytes per pixel, bottom row first like Unity). The outer radius
    /// is n/2 - 1 pixels; radii in the arguments are fractions of it. Segments are centred on "up" and get rotated when drawn.
    /// </summary>
    public static class RadialArt
    {
        /// <summary>Hub radius as a fraction of the outer radius.</summary>
        public const float Hub = 0.38f;

        private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
        private static float Smooth(float a, float b, float v)
        {
            float t = Clamp01((v - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
        private static byte B(float v) => (byte)(Clamp01(v) * 255f + 0.5f);

        private static byte[] Each(int n, Func<float, float, float[]> f)
        {
            var px = new byte[n * n * 4];
            float c = (n - 1) / 2f;
            for (int y = 0, i = 0; y < n; y++)
                for (int x = 0; x < n; x++, i += 4)
                {
                    var v = f(x - c, y - c);
                    if (v == null)
                        continue;
                    px[i] = B(v[0]); px[i + 1] = B(v[1]); px[i + 2] = B(v[2]); px[i + 3] = B(v[3]);
                }
            return px;
        }

        /// <summary>The wheel: ring from the hub outwards, brighter near the hub, dark outside, with a glowing edge.</summary>
        public static byte[] Wheel(int n, RadialTheme t)
        {
            float R = n / 2f - 1f;
            var v = new float[4];
            float Ch(int rgb, int shift) => ((rgb >> shift) & 255) / 255f;
            return Each(n, (x, y) =>
            {
                float px = (float)Math.Sqrt(x * x + y * y), d = px / R;
                float a = Clamp01(R - px + 0.5f);
                if (a <= 0)
                    return null;
                bool hub = d < Hub;
                float mix = Smooth(Hub, 0.95f, d);
                float glow = hub ? 0f : 0.85f * Smooth(0.955f, 0.985f, d) + 0.16f * Smooth(0.80f, 0.97f, d)
                                        + 0.45f * (1 - Smooth(Hub, Hub + 0.03f, d));
                float edge = Clamp01((d - Hub) * R + 0.5f); // anti-aliased step from the hub to the ring
                for (int k = 0; k < 3; k++)
                {
                    int s = 16 - 8 * k;
                    float ring = Ch(t.RingInner, s) + (Ch(t.RingOuter, s) - Ch(t.RingInner, s)) * mix;
                    ring += (Ch(t.Glow, s) - ring) * Clamp01(glow);
                    v[k] = Ch(t.Hub, s) + (ring - Ch(t.Hub, s)) * edge;
                }
                v[3] = a * 0.96f;
                return v;
            });
        }

        /// <summary>White ring segment of <paramref name="degrees"/> between two radii, with a gap of constant width at
        /// its straight sides (pixels). 360 = whole ring.</summary>
        public static byte[] Segment(int n, float degrees, float r0, float r1, float gap)
        {
            float R = n / 2f - 1f, half = degrees * 0.5f * (float)Math.PI / 180f;
            var v = new[] { 1f, 1f, 1f, 0f };
            return Each(n, (x, y) =>
            {
                float d = (float)Math.Sqrt(x * x + y * y);
                float a = Math.Min(Clamp01(d - r0 * R + 0.5f), Clamp01(r1 * R - d + 0.5f));
                if (a > 0 && degrees < 360f)
                {
                    float ang = half - (float)Math.Abs(Math.Atan2(x, y)); // > 0 inside
                    float side = (float)Math.Sin(Math.Max(-Math.PI / 2, Math.Min(Math.PI / 2, ang))) * d;
                    a = Math.Min(a, Clamp01(side - gap / 2 + 0.5f));
                }
                v[3] = a;
                return v; // white also where transparent: no dark fringe when filtered
            });
        }

        /// <summary>White chevron pointing up.</summary>
        public static byte[] Chevron(int n)
        {
            var v = new[] { 1f, 1f, 1f, 0f };
            float w = n * 0.3f, h = n * 0.16f, thick = n * 0.065f, len = (float)Math.Sqrt(w * w + 4 * h * h);
            return Each(n, (x, y) =>
            {
                float ax = Math.Abs(x); // arm from (0, h) to (w, -h)
                float t = Clamp01((ax * w + (y - h) * -2 * h) / (len * len));
                float dx = ax - t * w, dy = y - (h - 2 * h * t);
                v[3] = Clamp01(thick - (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f);
                return v;
            });
        }

        /// <summary>White star with five points, filled or as an outline.</summary>
        public static byte[] Star(int n, bool filled)
        {
            var v = new[] { 1f, 1f, 1f, 0f };
            float R = n * 0.46f, r = R * 0.45f, line = n * 0.075f;
            var xs = new float[10];
            var ys = new float[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI * i / 5;
                xs[i] = (float)Math.Sin(a) * (i % 2 == 0 ? R : r);
                ys[i] = (float)Math.Cos(a) * (i % 2 == 0 ? R : r) - n * 0.03f;
            }
            return Each(n, (x, y) =>
            {
                float best = float.MaxValue;
                bool inside = false;
                for (int i = 0, j = 9; i < 10; j = i++)
                {
                    float ex = xs[j] - xs[i], ey = ys[j] - ys[i], px = x - xs[i], py = y - ys[i];
                    float t = Clamp01((px * ex + py * ey) / (ex * ex + ey * ey));
                    float dx = px - ex * t, dy = py - ey * t;
                    best = Math.Min(best, dx * dx + dy * dy);
                    if (ys[i] > y != ys[j] > y && x < ex * (y - ys[i]) / ey + xs[i])
                        inside = !inside;
                }
                float d = (float)Math.Sqrt(best) * (inside ? 1 : -1); // > 0 inside
                v[3] = filled ? Clamp01(d + 0.5f) : Math.Min(Clamp01(d + 0.5f), Clamp01(line - d + 0.5f));
                return v;
            });
        }

        /// <summary>A filled arc of value % (clockwise from the top) as few pieces of 25, 5 and 1 %: (start, size) in %.</summary>
        public static List<KeyValuePair<int, int>> ArcPieces(int value)
        {
            var res = new List<KeyValuePair<int, int>>();
            int at = 0;
            foreach (int size in ArcSizes)
                while (value - at >= size)
                {
                    res.Add(new KeyValuePair<int, int>(at, size));
                    at += size;
                }
            return res;
        }

        public static readonly int[] ArcSizes = { 25, 5, 1 };
    }
}
