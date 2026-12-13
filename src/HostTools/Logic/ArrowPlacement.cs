using System;

namespace HostTools.Logic
{
    /// <summary>Where the arrow to the player on turn is (GUI coordinates: origin top left, y down).</summary>
    public struct ArrowSpot
    {
        public float X, Y;
        /// <summary>Clockwise rotation in degrees; 0 = arrow points down.</summary>
        public float Angle;
        public bool OnScreen;
    }

    /// <summary>
    /// Task 021: arrow to the player on turn in the map view. If the player is on screen, the arrow is above
    /// them and points down. Otherwise it sits at the screen edge and points in their direction.
    /// </summary>
    public static class ArrowPlacement
    {
        /// <param name="x">Screen x of the player.</param>
        /// <param name="y">Screen y of the player in GUI coordinates (top = 0).</param>
        /// <param name="behind">Player is behind the camera.</param>
        /// <param name="width">Screen width.</param>
        /// <param name="height">Screen height.</param>
        /// <param name="margin">Distance to the edge from which the arrow moves to the edge.</param>
        public static ArrowSpot Compute(float x, float y, bool behind, float width, float height, float margin)
        {
            if (behind)
            {
                // behind the camera the projection appears mirrored
                x = width - x;
                y = height - y;
            }
            bool inside = !behind && x >= margin && x <= width - margin && y >= margin && y <= height - margin;
            if (inside)
                return new ArrowSpot { X = x, Y = y, Angle = 0f, OnScreen = true };

            float cx = width / 2f, cy = height / 2f;
            float dx = x - cx, dy = y - cy;
            if (Math.Abs(dx) < 1e-4f && Math.Abs(dy) < 1e-4f)
                dy = 1f; // exactly behind the screen centre: point down
            float halfW = Math.Max(1f, cx - margin), halfH = Math.Max(1f, cy - margin);
            float s = Math.Min(Math.Abs(dx) > 1e-4f ? halfW / Math.Abs(dx) : float.MaxValue,
                               Math.Abs(dy) > 1e-4f ? halfH / Math.Abs(dy) : float.MaxValue);
            return new ArrowSpot
            {
                X = cx + dx * s,
                Y = cy + dy * s,
                Angle = (float)(Math.Atan2(-dx, dy) * 180.0 / Math.PI),
                OnScreen = false,
            };
        }
    }
}
