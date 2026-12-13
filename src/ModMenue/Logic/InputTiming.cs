namespace ModMenue.Logic
{
    /// <summary>Held direction (stick, arrow key): one step right away, after a short pause repeat quickly.</summary>
    public sealed class Repeater
    {
        public const float FirstDelay = 0.35f;
        public const float Interval = 0.09f;

        private int _dir;
        private float _next;

        /// <summary>Current direction (-1, 0, +1) → step in this frame (-1, 0, +1).</summary>
        public int Step(int dir, float now)
        {
            if (dir == 0)
            {
                _dir = 0;
                return 0;
            }
            if (dir != _dir)
            {
                _dir = dir;
                _next = now + FirstDelay;
                return dir;
            }
            if (now >= _next)
            {
                _next = now + Interval;
                return dir;
            }
            return 0;
        }
    }

    /// <summary>Holding a button triggers once (e.g. open the menu with Select/Back); again only after releasing.</summary>
    public sealed class HoldTrigger
    {
        private float _since = -1f;
        private bool _fired;

        public float Duration { get; set; }

        public HoldTrigger(float duration) => Duration = duration;

        /// <summary>Progress 0..1 for a display, 0 when not held.</summary>
        public float Progress { get; private set; }

        public bool Update(bool held, float now)
        {
            if (!held)
            {
                _since = -1f;
                _fired = false;
                Progress = 0f;
                return false;
            }
            if (_since < 0f)
                _since = now;
            if (_fired)
            {
                Progress = 0f;
                return false;
            }
            float t = Duration <= 0f ? 1f : (now - _since) / Duration;
            Progress = t > 1f ? 1f : t;
            if (t >= 1f)
            {
                _fired = true;
                Progress = 0f;
                return true;
            }
            return false;
        }
    }
}
