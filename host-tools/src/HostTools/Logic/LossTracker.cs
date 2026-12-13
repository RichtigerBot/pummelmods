using System;
using System.Collections.Generic;
using System.Linq;

namespace HostTools
{
    /// <summary>
    /// Placement statistics of the running match, per player (solo) or per team.
    /// No Unity dependency; the key is the GlobalID or TeamID.
    /// </summary>
    public sealed class LossTracker
    {
        private readonly ConsolationSettings _s;
        private readonly Dictionary<int, LinkedList<bool>> _history = new Dictionary<int, LinkedList<bool>>();
        private readonly Dictionary<int, int> _cooldown = new Dictionary<int, int>();

        public LossTracker(ConsolationSettings settings)
        {
            _s = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public void Reset()
        {
            _history.Clear();
            _cooldown.Clear();
        }

        /// <summary>
        /// A placement is bad if it is among the last <see cref="ConsolationSettings.BadPlaces"/> places.
        /// At least one place always stays "good" (with 2 participants only the last one counts).
        /// </summary>
        public bool IsBadPlacement(int placement, int participants)
        {
            int bad = Math.Min(Math.Max(_s.BadPlaces, 0), participants - 1);
            return bad > 0 && placement >= participants - bad;
        }

        /// <summary>
        /// Records a minigame result. placement is 0-based like in the game (tie = same place).
        /// Returns false and does not count if everyone is placed the same (e.g. "no scoring").
        /// </summary>
        public bool Record(IReadOnlyList<KeyValuePair<int, int>> placements)
        {
            if (placements == null || placements.Count < 2)
                return false;
            if (placements.All(p => p.Value == placements[0].Value))
                return false;

            foreach (int key in _cooldown.Keys.ToList())
                if (_cooldown[key] > 0)
                    _cooldown[key]--;

            int n = placements.Count;
            foreach (KeyValuePair<int, int> p in placements)
            {
                if (!_history.TryGetValue(p.Key, out LinkedList<bool> h))
                    _history[p.Key] = h = new LinkedList<bool>();
                h.AddLast(IsBadPlacement(p.Value, n));
                while (h.Count > Math.Max(_s.Window, 1))
                    h.RemoveFirst();
            }
            return true;
        }

        /// <summary>Bad placements in the current window.</summary>
        public int BadCount(int key) => _history.TryGetValue(key, out LinkedList<bool> h) ? h.Count(b => b) : 0;

        /// <summary>Counted minigames in the window (at most Window).</summary>
        public int Played(int key) => _history.TryGetValue(key, out LinkedList<bool> h) ? h.Count : 0;

        public int CooldownLeft(int key) => _cooldown.TryGetValue(key, out int c) ? c : 0;

        /// <summary>Is entitled to a consolation item (regardless of items from the result).</summary>
        public bool IsEligible(int key) =>
            _s.MinBadResults > 0 && BadCount(key) >= _s.MinBadResults && CooldownLeft(key) == 0;

        /// <summary>Consolation item given → cooldown starts.</summary>
        public void MarkGiven(int key) => _cooldown[key] = Math.Max(_s.Cooldown, 0);
    }
}
