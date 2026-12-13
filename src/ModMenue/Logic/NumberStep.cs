using System;

namespace ModMenue.Logic
{
    /// <summary>Change numbers with ← →: a sensible step, within the limits.</summary>
    public static class NumberStep
    {
        /// <summary>Step: with a range one twentieth (rounded to 1-2-5), otherwise 1 or 0.1.</summary>
        public static double Size(double value, double? min, double? max, bool isInteger)
        {
            double step;
            if (min.HasValue && max.HasValue && max.Value > min.Value)
                step = Nice((max.Value - min.Value) / 20.0);
            else if (isInteger)
                step = 1.0;
            else
                step = Math.Abs(value) >= 10.0 ? 1.0 : 0.1;
            if (isInteger)
                step = Math.Max(1.0, Math.Round(step));
            return step;
        }

        /// <summary>Change the value by dir steps, round to the step grid and clamp.</summary>
        public static double Apply(double value, int dir, double? min, double? max, bool isInteger)
        {
            double step = Size(value, min, max, isInteger);
            double v = value + dir * step;
            double origin = min ?? 0.0;
            v = origin + Math.Round((v - origin) / step) * step;
            if (min.HasValue && v < min.Value)
                v = min.Value;
            if (max.HasValue && v > max.Value)
                v = max.Value;
            if (isInteger)
                v = Math.Round(v);
            return Math.Round(v, 6);
        }

        /// <summary>Share 0..1 within the range, for a bar; null without a range.</summary>
        public static float? Fraction(double value, double? min, double? max)
        {
            if (!min.HasValue || !max.HasValue || max.Value <= min.Value)
                return null;
            double f = (value - min.Value) / (max.Value - min.Value);
            return (float)(f < 0 ? 0 : f > 1 ? 1 : f);
        }

        private static double Nice(double raw)
        {
            if (raw <= 0)
                return 1;
            double mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double n = raw / mag;
            double nice = n < 1.5 ? 1 : n < 3.5 ? 2 : n < 7.5 ? 5 : 10;
            return nice * mag;
        }
    }
}
