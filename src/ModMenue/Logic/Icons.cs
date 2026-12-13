using System;

namespace ModMenue.Logic
{
    public enum IconKind { Crown, FastForward, Person, Chart, Camera, Gear, Star, Close }

    /// <summary>Icons as distance functions (design 128×128, y up, negative = inside).</summary>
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
                default: return Star;
            }
        }

        private static readonly (float, float)[] CrownPts =
            { (22f, 46f), (22f, 92f), (43f, 68f), (64f, 100f), (85f, 68f), (106f, 92f), (106f, 46f) };

        private static float Crown(float x, float y)
        {
            float body = ShapeArt.PolygonDistance(CrownPts, x, y) - 3f;
            float band = Box(x, y, 64f, 34f, 42f, 9f, 4f);
            float d = Math.Min(body, band);
            d = Math.Min(d, Circle(x, y, 22f, 96f, 8f));
            d = Math.Min(d, Circle(x, y, 64f, 104f, 8f));
            d = Math.Min(d, Circle(x, y, 106f, 96f, 8f));
            return d;
        }

        private static readonly (float, float)[] Tri1 = { (18f, 30f), (60f, 64f), (18f, 98f) };
        private static readonly (float, float)[] Tri2 = { (56f, 30f), (98f, 64f), (56f, 98f) };

        private static float FastForward(float x, float y)
        {
            float d = Math.Min(ShapeArt.PolygonDistance(Tri1, x, y), ShapeArt.PolygonDistance(Tri2, x, y)) - 3f;
            return Math.Min(d, Box(x, y, 106f, 64f, 6f, 34f, 3f));
        }

        private static float Person(float x, float y)
        {
            float head = Circle(x, y, 64f, 86f, 21f);
            float body = Box(x, y, 64f, 40f, 36f, 22f, 20f);
            return Math.Min(head, body);
        }

        private static float Chart(float x, float y)
        {
            float d = Box(x, y, 32f, 40f, 12f, 20f, 4f);
            d = Math.Min(d, Box(x, y, 64f, 56f, 12f, 36f, 4f));
            d = Math.Min(d, Box(x, y, 96f, 48f, 12f, 28f, 4f));
            return d;
        }

        private static float Camera(float x, float y)
        {
            float body = Box(x, y, 64f, 58f, 46f, 30f, 10f);
            float top = Box(x, y, 64f, 92f, 18f, 8f, 4f);
            float d = Math.Min(body, top);
            d = Math.Max(d, -Circle(x, y, 64f, 58f, 20f)); // hole for the lens
            return Math.Min(d, Circle(x, y, 64f, 58f, 11f));
        }

        private static float Gear(float x, float y)
        {
            float d = Circle(x, y, 64f, 64f, 33f);
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4.0;
                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                float px = x - 64f, py = y - 64f;
                float lx = px * c + py * s, ly = -px * s + py * c; // rotate towards the tooth
                d = Math.Min(d, ShapeArt.BoxDistance(lx - 38f, ly, 11f, 9f, 3f));
            }
            return Math.Max(d, -Circle(x, y, 64f, 64f, 13f));
        }

        private static readonly (float, float)[] StarPts = MakeStar();

        private static (float, float)[] MakeStar()
        {
            var pts = new (float, float)[10];
            for (int i = 0; i < 10; i++)
            {
                double a = Math.PI / 2 + i * Math.PI / 5;
                float r = i % 2 == 0 ? 50f : 22f;
                pts[i] = (64f + r * (float)Math.Cos(a), 60f + r * (float)Math.Sin(a));
            }
            return pts;
        }

        private static float Star(float x, float y) => ShapeArt.PolygonDistance(StarPts, x, y) - 3f;

        private static float Close(float x, float y)
        {
            const float c = 0.70710678f;
            float px = x - 64f, py = y - 64f;
            float a = ShapeArt.BoxDistance(px * c + py * c, -px * c + py * c, 42f, 10f, 6f);
            float b = ShapeArt.BoxDistance(px * c - py * c, px * c + py * c, 42f, 10f, 6f);
            return Math.Min(a, b);
        }

        private static float Circle(float x, float y, float cx, float cy, float r) =>
            (float)Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;

        private static float Box(float x, float y, float cx, float cy, float hx, float hy, float r) =>
            ShapeArt.BoxDistance(x - cx, y - cy, hx, hy, r);
    }
}
