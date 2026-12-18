using System;

namespace AvatarSkins
{
    /// <summary>Task 026: short animations of the radial (opening, entering and leaving a submenu).</summary>
    public sealed class RadialAnim
    {
        public const float OpenTime = 0.18f, LevelTime = 0.16f;

        private float _open = OpenTime, _level = LevelTime;
        private int _dir, _depth = -1;

        public void Start()
        {
            _open = 0f;
            _level = LevelTime;
            _depth = -1;
        }

        /// <summary>Call once per frame with the shown level (0 = top, -1 = no menu). A long frame (the preview is being built)
        /// counts as a short one, so the animation is not skipped.</summary>
        public void Tick(float dt, int depth, bool enabled)
        {
            dt = Math.Max(0f, Math.Min(dt, 1f / 30f));
            _open = Math.Min(OpenTime, _open + dt);
            _level = Math.Min(LevelTime, _level + dt);
            if (depth != _depth)
            {
                if (_depth >= 0 && depth >= 0)
                {
                    _dir = Math.Sign(depth - _depth);
                    _level = 0f;
                }
                _depth = depth;
            }
            if (!enabled)
            {
                _open = OpenTime;
                _level = LevelTime;
            }
        }

        private static float Ease(float t) => 1f - (1f - t) * (1f - t) * (1f - t); // fast, then settling

        public float OpenAlpha => Ease(_open / OpenTime);
        public float OpenScale => 0.9f + 0.1f * OpenAlpha;
        public float LevelAlpha => Ease(_level / LevelTime);
        /// <summary>Into a submenu the entries grow out of the hub, back they shrink from outside.</summary>
        public float LevelScale => 1f + (_dir > 0 ? -0.2f : 0.07f) * (1f - LevelAlpha);
    }
}
