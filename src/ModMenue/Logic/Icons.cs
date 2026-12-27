using System;

namespace ModMenue.Logic
{
    public enum IconKind { Crown, FastForward, Person, Chart, Camera, Gear, Star, Close, Check, Warning, Info, Play }

    /// <summary>Own icons as distance functions, angular like the game's (design 128×128, y up, negative = inside).</summary>
    public static class Icons
    {
        /// <summary>Matching icon for a plugin GUID; unknown mods get a star.</summary>
        public static IconKind ForPlugin(string guid)
        {
            switch (guid)
            {
                case "hosttools.pummelparty": return IconKind.Crown;
                case "minigameskip.pummelparty": return IconKind.FastForward;
                case "avatarskins.pummelparty": return IconKind.Person;
                case "gametracking.pummelparty": return IconKind.Chart;
                case "gametracking.mapshot": return IconKind.Camera;
                case "modmenue.pummelparty": return IconKind.Gear;
                default: return IconKind.Star;
            }
        }

        public static Func<float, float, float> Get(IconKind kind)
        {
            switch (kind)
            {
                case IconKind.Crown: return Crown;
                case IconKind.FastForward: return FastForward;
                case IconKind.Person: return Person;
                case IconKind.Chart: return Chart;
                case IconKind.Camera: return Camera;
                case IconKind.Gear: return Gear;
                case IconKind.Close: return Close;
                case IconKind.Check: return Check;
                case IconKind.Warning: return Warning;
                case IconKind.Info: return Info;
                case IconKind.Play: return Play;
                default: return Star;
            }
        }

        private static readonly (float, float)[] CrownPts =
            { (20f, 44f), (12f, 90f), (40f, 70f), (64f, 108f), (88f, 70f), (116f, 90f), (108f, 44f) };
        private static readonly (float, float)[] CrownBand = { (22f, 20f), (20f, 36f), (108f, 36f), (106f, 20f) };

        private static float Crown(float x, float y) => Math.Min(Poly(CrownPts, x, y), Poly(CrownBand, x, y));

        private static readonly (float, float)[] Tri1 = { (16f, 26f), (16f, 102f), (60f, 64f) };
        private static readonly (float, float)[] Tri2 = { (58f, 26f), (58f, 102f), (100f, 64f) };

        private static float FastForward(float x, float y) =>
            Math.Min(Math.Min(Poly(Tri1, x, y), Poly(Tri2, x, y)), Box(x, y, 107f, 64f, 6f, 38f, 0f));

        private static readonly (float, float)[] PlayPts = { (32f, 20f), (32f, 108f), (104f, 64f) };

        private static float Play(float x, float y) => Poly(PlayPts, x, y);

        private static readonly (float, float)[] Head =
            { (52f, 58f), (40f, 72f), (40f, 96f), (54f, 114f), (74f, 114f), (88f, 96f), (88f, 72f), (76f, 58f) };
        private static readonly (float, float)[] Body =
            { (16f, 14f), (26f, 44f), (48f, 52f), (64f, 38f), (80f, 52f), (102f, 44f), (112f, 14f) };

        private static float Person(float x, float y) => Math.Min(Poly(Head, x, y), Poly(Body, x, y));

        private static float Chart(float x, float y)
        {
            float d = Box(x, y, 32f, 40f, 12f, 22f, 0f);
            d = Math.Min(d, Box(x, y, 64f, 62f, 12f, 44f, 0f));
            return Math.Min(d, Box(x, y, 96f, 51f, 12f, 33f, 0f));
        }

        private static readonly (float, float)[] CameraBody =
        {
            (12f, 24f), (12f, 84f), (18f, 90f), (38f, 90f), (48f, 106f), (80f, 106f), (90f, 90f), (110f, 90f), (116f, 84f), (116f, 24f),
        };

        private static float Camera(float x, float y)
        {
            float d = Math.Max(Poly(CameraBody, x, y), -Ngon(x, y, 64f, 58f, 25f, 8)); // hole for the lens
            return Math.Min(d, Ngon(x, y, 64f, 58f, 14f, 8));
        }

        private static float Gear(float x, float y)
        {
            float d = Ngon(x, y, 64f, 64f, 37f, 16);
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4.0;
                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                float px = x - 64f, py = y - 64f;
                float lx = px * c + py * s, ly = -px * s + py * c; // rotate towards the tooth
                // teeth get narrower to the outside
                d = Math.Min(d, Math.Max(ShapeArt.BoxDistance(lx - 40f, ly, 13f, 11f, 0f), (Math.Abs(ly) + 0.35f * (lx - 30f) - 11f) * 0.94f));
            }
            return Math.Max(d, -Ngon(x, y, 64f, 64f, 17f, 8));
        }

        private static readonly (float, float)[] CheckPts =
            { (14f, 62f), (32f, 80f), (52f, 60f), (96f, 104f), (114f, 86f), (52f, 24f) };

        private static float Check(float x, float y) => Poly(CheckPts, x, y);

        private static readonly (float, float)[] WarningPts =
            { (8f, 20f), (12f, 28f), (58f, 110f), (70f, 110f), (116f, 28f), (120f, 20f), (114f, 14f), (14f, 14f) };
        private static readonly (float, float)[] WarningMark = { (59f, 46f), (55f, 82f), (73f, 82f), (69f, 46f) };

        private static float Warning(float x, float y) =>
            Math.Max(Poly(WarningPts, x, y), -Math.Min(Poly(WarningMark, x, y), Box(x, y, 64f, 32f, 7f, 7f, 0f)));

        private static float Info(float x, float y) =>
            Math.Max(Ngon(x, y, 64f, 64f, 52f, 8), -Math.Min(Box(x, y, 64f, 52f, 8f, 24f, 0f), Box(x, y, 64f, 92f, 8f, 8f, 0f)));

        private static readonly (float, float)[] StarPts = MakeStar();

        private static (float, float)[] MakeStar()
        {
            var pts = new (float, float)[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + i * Math.PI / 5;
                float r = i % 2 == 0 ? 56f : 24f;
                pts[i] = (64f + r * (float)Math.Cos(a), 60f + r * (float)Math.Sin(a));
            }
            return pts;
        }

        private static float Star(float x, float y) => Poly(StarPts, x, y);

        private static float Close(float x, float y)
        {
            const float c = 0.70710678f;
            float px = x - 64f, py = y - 64f;
            float a = ShapeArt.BoxDistance(px * c + py * c, -px * c + py * c, 50f, 12f, 0f);
            float b = ShapeArt.BoxDistance(px * c - py * c, px * c + py * c, 50f, 12f, 0f);
            return Math.Min(a, b);
        }

        private static float Poly((float, float)[] pts, float x, float y) => ShapeArt.PolygonDistance(pts, x, y);

        /// <summary>Regular polygon with a flat side at the top (distance to the nearest side).</summary>
        private static float Ngon(float x, float y, float cx, float cy, float r, int sides)
        {
            float best = float.MinValue;
            for (int i = 0; i < sides; i++)
            {
                double a = i * 2.0 * Math.PI / sides;
                best = Math.Max(best, (x - cx) * (float)Math.Sin(a) + (y - cy) * (float)Math.Cos(a) - r);
            }
            return best;
        }

        private static float Box(float x, float y, float cx, float cy, float hx, float hy, float r) =>
            ShapeArt.BoxDistance(x - cx, y - cy, hx, hy, r);
    }
}
