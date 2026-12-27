using System;

namespace HostTools.Logic
{
    /// <summary>
    /// Square, hollow border like the fields in the game's lobby, computed (no image file). White so that Unity can tint it;
    /// RGBA32, row 0 = bottom, stretchable (9-slice).
    /// </summary>
    public sealed class BorderArt
    {
        public int Size { get; }
        /// <summary>Border that must not be stretched, in pixels.</summary>
        public float Border { get; }
        public byte[] Rgba { get; }

        /// <summary>Line width in design pixels; <paramref name="scale"/> renders finer for high resolutions.</summary>
        public BorderArt(float line, int scale)
        {
            int size = (int)Math.Ceiling(line) * 2 + 6;
            Size = size * scale;
            Border = (float)Math.Ceiling(line + 1.5f) * scale;
            Rgba = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    // distance to the outer edge, which has half a design pixel of space to be smooth
                    float edge = Math.Min(Math.Min(x, Size - 1 - x), Math.Min(y, Size - 1 - y)) + 0.5f - 0.5f * scale;
                    float a = Math.Min(Clamp01(edge + 0.5f), Clamp01(line * scale - edge + 0.5f));
                    int i = (y * Size + x) * 4;
                    Rgba[i] = Rgba[i + 1] = Rgba[i + 2] = 255;
                    Rgba[i + 3] = (byte)(a * 255f);
                }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
