using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>Task 020: layout and camera numbers for the large avatar next to the radial menu (no Unity types).</summary>
    public static class ShowcaseMath
    {
        /// <summary>Preview area left of the radial (screen, y down): x, y, width, height. Width 0 = no room.
        /// The radial sits in the centre with radius reach.</summary>
        public static void Rect(float screenW, float screenH, float reach, out float x, out float y, out float w, out float h)
        {
            float margin = screenH * 0.04f;
            float free = screenW / 2f - reach - 2 * margin;
            h = screenH * 0.86f;
            w = Math.Min(free, h * 0.62f);
            if (w < 140f)
            {
                x = y = w = h = 0;
                return;
            }
            h = Math.Min(h, w / 0.62f);
            x = screenW / 2f - reach - margin - w;
            y = (screenH - h) / 2f;
        }

        /// <summary>Avatar list right of the radial (screen, y down): left edge x, top y (level with the radial's top),
        /// fixed width w (36 % of the screen height, narrower only on narrow screens) and the most height the panel may
        /// take. Width 0 = no room.</summary>
        public static void PickerRect(float screenW, float screenH, float reach, out float x, out float y, out float w, out float maxH)
        {
            float margin = screenH * 0.03f;
            float free = screenW / 2f - reach - 2 * margin;
            w = Math.Min(free, Math.Max(300f, Math.Min(520f, screenH * 0.36f)));
            if (w < 200f)
            {
                x = y = w = maxH = 0;
                return;
            }
            x = screenW / 2f + reach + margin;
            y = Math.Max(margin, screenH / 2f - reach);
            maxH = Math.Min(screenH - y - margin, 2 * reach);
        }

        /// <summary>Scroll offset kept within the list.</summary>
        public static float ClampScroll(float scroll, float content, float view) =>
            Math.Max(0f, Math.Min(scroll, Math.Max(0f, content - view)));

        /// <summary>Scroll offset that shows a row in the middle of the list.</summary>
        public static float ScrollTo(int row, float rowH, float content, float view) =>
            ClampScroll((row + 0.5f) * rowH - view / 2f, content, view);

        /// <summary>Scrollbar thumb inside a track as long as the view: offset and length. Length 0 = nothing to scroll.</summary>
        public static void Thumb(float scroll, float content, float view, out float at, out float length)
        {
            at = length = 0;
            if (view <= 0 || content <= view + 0.5f)
                return;
            length = Math.Min(view, Math.Max(28f, view * view / content));
            at = ClampScroll(scroll, content, view) / (content - view) * (view - length);
        }

        /// <summary>Scroll offset after dragging the thumb to this offset in the track.</summary>
        public static float ScrollFromThumb(float at, float content, float view)
        {
            Thumb(0, content, view, out _, out float length);
            return length <= 0 || view <= length ? 0f : ClampScroll(at / (view - length) * (content - view), content, view);
        }

        /// <summary>Own light of the preview (linear) for the config factor: ambient and direct light, together the light on
        /// the lit side, at most 1. Factor 0.5 gives 0.62, measured on screenshots: skin in the lobby is about that much
        /// darker than its texture.</summary>
        public static void Light(float factor, out float ambient, out float direct)
        {
            float full = Math.Max(0.05f, Math.Min(1f, factor * 1.24f));
            ambient = full * 0.55f;
            direct = full - ambient;
        }

        /// <summary>Preview rendered this many times larger than shown (edges of cut-out hair are only smoothed by this):
        /// 4, or 2 where that would exceed about 9 million pixels.</summary>
        public static int Supersample(float w, float h) => w * h * 16f <= 9e6f ? 4 : 2;

        /// <summary>Height of the open list: as long as its rows (plus padding), at most maxH (then it scrolls).</summary>
        public static float ListHeight(int rows, float rowH, float pad, float maxH) =>
            Math.Max(0f, Math.Min(maxH, rows * rowH + 2 * pad));

        /// <summary>Camera distance so that an object of this height (and width) fills the view with some air.</summary>
        public static float Distance(float height, float width, float fovDeg, float aspect)
        {
            double half = Math.Tan(fovDeg * Math.PI / 360.0);
            double forHeight = height * 0.55 / half;
            double forWidth = width * 0.55 / (half * Math.Max(0.1, aspect));
            return (float)Math.Max(0.5, Math.Max(forHeight, forWidth));
        }

        /// <summary>Closest view: this part of the whole frame is visible (1/8 = 8 times zoom).</summary>
        public const float MinVisible = 1f / 8f;

        /// <summary>Width to fit when the figure turns around its body (axis) instead of the middle of its bounds: twice the
        /// farthest side, but at most a quarter more than the bounds are wide, so a long tail does not make the figure tiny
        /// (its tip may then leave the picture in a side view).</summary>
        public static float TurnWidth(float minX, float maxX, float minZ, float maxZ, float axisX, float axisZ)
        {
            float size = Math.Max(maxX - minX, maxZ - minZ);
            float reach = Math.Max(Math.Max(maxX - axisX, axisX - minX), Math.Max(maxZ - axisZ, axisZ - minZ));
            return Math.Max(size, Math.Min(2f * reach, 1.25f * size));
        }

        /// <summary>Zoom by wheel notches around the pointer. visible = part of the whole frame that is seen (1 = all),
        /// pan = centre of the view and pointer = position in the view, per axis from -1 to 1 (pan in halves of the whole
        /// frame). The spot below the pointer stays there.</summary>
        public static void ZoomAt(float notches, float pointerX, float pointerY, ref float visible, ref float panX, ref float panY)
        {
            float steps = Math.Max(-3f, Math.Min(3f, notches));
            float next = Math.Max(MinVisible, Math.Min(1f, visible * (float)Math.Pow(1.2, -steps)));
            if (next > 0.97f)
                next = 1f;
            panX = ClampPan(panX + pointerX * (visible - next), next);
            panY = ClampPan(panY + pointerY * (visible - next), next);
            visible = next;
        }

        /// <summary>Keeps the view inside the whole frame.</summary>
        public static float ClampPan(float pan, float visible) => Math.Max(visible - 1f, Math.Min(1f - visible, pan));

        /// <summary>Field of view that shows this part of the whole frame (zoom without moving into the figure).</summary>
        public static float ZoomFov(float fovDeg, float visible) =>
            (float)(Math.Atan(Math.Tan(fovDeg * Math.PI / 360.0) * visible) * 360.0 / Math.PI);

        /// <summary>New view angle (degrees, 0 = from the front) after dragging dx pixels; wraps to -180..180.</summary>
        public static float Orbit(float yaw, float dxPixels, float degPerPixel = 0.4f)
        {
            float a = yaw + dxPixels * degPerPixel;
            a %= 360f;
            if (a > 180f) a -= 360f;
            if (a < -180f) a += 360f;
            return a;
        }

        /// <summary>Which parts count for framing: not those far larger than the typical part. A part whose bones are
        /// not under the moved hips stretches from the figure down to the clone (log: Accessoires size 5014 vs 3) and
        /// made the camera frame 5000 units, so the avatar was a dot.</summary>
        public static bool[] FrameParts(float[] sizes)
        {
            var res = new bool[sizes.Length];
            var sorted = new List<float>();
            foreach (var s in sizes)
                if (s > 0) sorted.Add(s);
            if (sorted.Count == 0)
                return res;
            sorted.Sort();
            float median = sorted[sorted.Count / 2];
            for (int i = 0; i < sizes.Length; i++)
                res[i] = sizes[i] > 0 && sizes[i] <= median * 4f;
            return res;
        }

        /// <summary>The own avatar changed since the preview was built (F7, avatar list, config): show it again.</summary>
        public static bool AvatarChanged(string shown, string current) =>
            !string.Equals(shown ?? "", current ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>The expressions menu changes a figure only if it is yours (or your clone) and wears the own file;
        /// another player with the same avatar keeps their look.</summary>
        public static bool OwnMenuApplies(bool own, string driverFile, string ownPath) =>
            own && ownPath != null && string.Equals(driverFile, ownPath, StringComparison.OrdinalIgnoreCase);

        public static bool Inside(float px, float py, float x, float y, float w, float h) =>
            w > 0 && px >= x && px <= x + w && py >= y && py <= y + h;
    }
}
