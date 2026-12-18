using System;

namespace AvatarSkins
{
    /// <summary>Several menu entries that set the same value (task 028: hue, saturation and brightness sliders of one colour).
    /// own = what the entry sets at its default: only what differs from it is a change by the player, the rest stays as the
    /// other entries left it. own null = the entry sets nothing at its default, its value counts as a whole.</summary>
    public static class ColorMix
    {
        private const float Eps = 0.002f;

        private static bool Same(float a, float b) => Math.Abs(a - b) < Eps;

        private static bool SameHue(float a, float b)
        {
            float d = ColorSetting.Wrap(a - b);
            return d < Eps || d > 1f - Eps;
        }

        public static float Number(float current, float own, float value) => Same(value, own) ? current : value;

        public static float Hue(float current, float own, float value) => SameHue(value, own) ? current : value;

        /// <summary>The first three numbers as a colour (hue, saturation and value apart), a fourth (alpha, strength) on its own.</summary>
        public static float[] Color(float[] current, float[] own, float[] value)
        {
            var res = (float[])value.Clone();
            if (current == null || own == null || current.Length != value.Length || own.Length != value.Length)
                return res;
            if (value.Length > 3)
                res[3] = Number(current[3], own[3], value[3]);
            if (Same(current[0], own[0]) && Same(current[1], own[1]) && Same(current[2], own[2]))
                return res; // nobody else changed it
            ToHsv(current, out float ch, out float cs, out float cv);
            ToHsv(own, out float oh, out float os, out float ov);
            ToHsv(value, out float h, out float s, out float v);
            // black has no hue and no saturation, grey no hue: nothing to take from them
            bool hasS = v > Eps, hasH = hasS && s > Eps, ownH = ov > Eps && os > Eps, curH = cv > Eps && cs > Eps;
            float rh = hasH && (ownH ? !SameHue(h, oh) : !curH) ? h : curH ? ch : hasH ? h : oh;
            float rs = !hasS ? cs : ov > Eps ? Number(cs, os, s) : s;
            float rv = Number(cv, ov, v);
            FromHsv(rh, rs, rv, res);
            return res;
        }

        /// <summary>The numbers one by one (blend amounts).</summary>
        public static float[] Each(float[] current, float[] own, float[] value)
        {
            var res = (float[])value.Clone();
            if (current != null && own != null && current.Length == value.Length && own.Length == value.Length)
                for (int i = 0; i < res.Length; i++)
                    res[i] = Number(current[i], own[i], value[i]);
            return res;
        }

        private static void ToHsv(float[] c, out float h, out float s, out float v)
        {
            float max = Math.Max(c[0], Math.Max(c[1], c[2])), min = Math.Min(c[0], Math.Min(c[1], c[2])), d = max - min;
            v = max;
            s = max > 0f ? d / max : 0f;
            h = d <= 0f ? 0f
                : max == c[0] ? ColorSetting.Wrap((c[1] - c[2]) / d / 6f)
                : max == c[1] ? ((c[2] - c[0]) / d + 2f) / 6f
                : ((c[0] - c[1]) / d + 4f) / 6f;
        }

        private static void FromHsv(float h, float s, float v, float[] into)
        {
            for (int i = 0; i < 3; i++)
            {
                float k = (i == 0 ? 5f : i == 1 ? 3f : 1f) + h * 6f;
                k -= 6f * (float)Math.Floor(k / 6f);
                into[i] = v * (1f - s * Math.Max(0f, Math.Min(Math.Min(k, 4f - k), 1f)));
            }
        }
    }
}
