using System;

namespace HostTools.Logic
{
    /// <summary>
    /// Task 021: graphic of the arrow to the player on turn, in the game's comic style: thick, rounded arrow with
    /// dark outline, soft drop shadow, vertical gradient and highlight. Tip at the bottom centre.
    /// Three layers as RGBA32 (row 0 = bottom, like Unity textures):
    /// <see cref="Back"/> shadow + outline (fixed), <see cref="Fill"/> fill in grey (tinted with the player
    /// colour), <see cref="Gloss"/> white highlight on top.
    /// </summary>
    public sealed class ArrowArt
    {
        public const int Size = 128;

        public byte[] Back { get; }
        public byte[] Fill { get; }
        public byte[] Gloss { get; }

        // core shape (before rounding), coordinates in pixels, y up
        private static readonly (float X, float Y)[] Core =
        {
            (64f, 22f),   // tip
            (106f, 64f),  // head right
            (80f, 64f),   // shaft right bottom
            (80f, 104f),  // shaft right top
            (48f, 104f),  // shaft left top
            (48f, 64f),   // shaft left bottom
            (22f, 64f),   // head left
        };

        private const float Round = 6f;      // rounding (area = core shape + Round)
        private const float Outline = 7f;    // outline width
        private static readonly (float X, float Y) ShadowOffset = (3f, -6f);
        private const float ShadowBlur = 5f;
        private static readonly byte[] OutlineRgb = { 0x1c, 0x17, 0x2b };

        public ArrowArt()
        {
            int n = Size * Size * 4;
            Back = new byte[n];
            Fill = new byte[n];
            Gloss = new byte[n];
            for (int iy = 0; iy < Size; iy++)
            {
                for (int ix = 0; ix < Size; ix++)
                {
                    float x = ix + 0.5f, y = iy + 0.5f;
                    float d = SignedDistance(x, y);
                    int i = (iy * Size + ix) * 4;

                    // shadow below the outline, outline on top
                    float ds = SignedDistance(x - ShadowOffset.X, y - ShadowOffset.Y);
                    float shadowA = 0.45f * SmoothStep(Round + Outline + ShadowBlur, Round + Outline - ShadowBlur, ds);
                    float outlineA = Coverage(d, Round + Outline);
                    float a = outlineA + shadowA * (1f - outlineA);
                    if (a > 0f)
                    {
                        float k = outlineA / a; // share of the outline in the mix (the shadow is black)
                        Back[i] = (byte)(OutlineRgb[0] * k);
                        Back[i + 1] = (byte)(OutlineRgb[1] * k);
                        Back[i + 2] = (byte)(OutlineRgb[2] * k);
                        Back[i + 3] = ToByte(a);
                    }

                    // fill: light at the top, a bit darker at the bottom, thin dark inner rim for depth
                    float fillA = Coverage(d, Round);
                    if (fillA > 0f)
                    {
                        float t = (y - 22f) / (104f - 22f); // 0 at the tip, 1 at the top
                        float shade = Lerp(0.74f, 1f, Clamp01(t));
                        float rim = SmoothStep(Round - 4f, Round, d); // near the outline
                        shade *= 1f - 0.18f * rim;
                        byte g = ToByte(shade);
                        Fill[i] = Fill[i + 1] = Fill[i + 2] = g;
                        Fill[i + 3] = ToByte(fillA);
                    }

                    // highlight: thin crescent inside top left (shape minus the shape shifted to the bottom right)
                    float shifted = SignedDistance(x - 4f, y + 4f);
                    float glossA = Coverage(d, Round - 4f) * (1f - Coverage(shifted, Round - 4f)) * 0.6f;
                    glossA *= SmoothStep(0.2f, 0.6f, Clamp01((y - 22f) / 82f)); // fade out towards the tip
                    if (glossA > 0f)
                    {
                        Gloss[i] = Gloss[i + 1] = Gloss[i + 2] = 255;
                        Gloss[i + 3] = ToByte(glossA);
                    }
                }
            }
        }

        /// <summary>Signed distance to the core shape: negative inside.</summary>
        public static float SignedDistance(float x, float y)
        {
            float best = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = Core.Length - 1; i < Core.Length; j = i++)
            {
                var a = Core[j];
                var b = Core[i];
                float ex = b.X - a.X, ey = b.Y - a.Y;
                float wx = x - a.X, wy = y - a.Y;
                float h = Clamp01((wx * ex + wy * ey) / (ex * ex + ey * ey));
                float dx = wx - ex * h, dy = wy - ey * h;
                best = Math.Min(best, dx * dx + dy * dy);
                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }
            float dist = (float)Math.Sqrt(best);
            return inside ? -dist : dist;
        }

        /// <summary>Coverage of a pixel for the area "distance &lt; radius", with a 1 px soft edge.</summary>
        private static float Coverage(float d, float radius) => Clamp01(radius - d + 0.5f);

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static byte ToByte(float v) => (byte)Math.Round(Clamp01(v) * 255f);
    }
}
