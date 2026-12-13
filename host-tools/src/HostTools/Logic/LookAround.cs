using System;
using System.Collections.Generic;

namespace HostTools.Logic
{
    public enum LookAroundStep { None, Enter, Exit }

    /// <summary>
    /// Task 021: state of looking around as a spectator (local, no network).
    /// Whoever is not on turn toggles it with the look-around key. The view only returns when a
    /// player on this computer gets the turn or the board is left (minigame, end of game).
    /// </summary>
    public sealed class LookAround
    {
        /// <summary>
        /// Board states (GameBoardState) in which the board is not visible. All others are allowed, including the
        /// states between turns (e.g. RunPersistentItems, PrePlayTurns).
        /// </summary>
        public static readonly IReadOnlyCollection<string> BlockedBoardStates = new HashSet<string>(StringComparer.Ordinal)
        {
            "Loading", "Initializing", "Minigame", "ShowMinigameResults", "SelectingMinigame",
            "EndingGame", "LoadingSave", "MinigamesOnlyPlay", "PummelAwards",
        };

        public static bool IsAllowedBoardState(string state) =>
            !string.IsNullOrEmpty(state) && !((HashSet<string>)BlockedBoardStates).Contains(state);

        public bool Active { get; private set; }

        /// <summary>Why it was ended last (for the log).</summary>
        public string LastExitReason { get; private set; }

        /// <param name="enabled">Feature enabled in the config.</param>
        /// <param name="onBoard">Board loaded and state allowed (see <see cref="IsAllowedBoardState"/>).</param>
        /// <param name="localTurn">A human player on this computer is on turn (then the game's own look-around applies).</param>
        /// <param name="pressed">Look-around key pressed in this frame.</param>
        public LookAroundStep Step(bool enabled, bool onBoard, bool localTurn, bool pressed)
        {
            if (Active)
            {
                string reason = !enabled ? "disabled" : !onBoard ? "left the board" : localTurn ? "own turn" : pressed ? "key" : null;
                if (reason == null)
                    return LookAroundStep.None;
                Active = false;
                LastExitReason = reason;
                return LookAroundStep.Exit;
            }
            if (enabled && onBoard && !localTurn && pressed)
            {
                Active = true;
                return LookAroundStep.Enter;
            }
            return LookAroundStep.None;
        }

        /// <summary>Reset without camera commands (e.g. when the board is already gone).</summary>
        public void Reset() => Active = false;
    }

    /// <summary>Smooth transition over a fixed time (fading the view in and out), 0..1.</summary>
    public sealed class Blend
    {
        private readonly float _duration;
        private float _start = float.NegativeInfinity;

        public Blend(float duration) => _duration = duration;

        public void Start(float now) => _start = now;

        public float Progress(float now) =>
            _duration <= 0f ? 1f : Math.Max(0f, Math.Min(1f, (now - _start) / _duration));

        public bool Done(float now) => Progress(now) >= 1f;
    }
}
