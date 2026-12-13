namespace HostTools
{
    /// <summary>
    /// Public interface for other plugins (e.g. the tracker), readable via reflection:
    /// type <c>HostTools.ForcedEnd, HostTools</c> (up to minigame-skip 0.1.1: <c>MinigameSkip.ForcedEnd, MinigameSkip</c>), static members only.
    /// Set as soon as a minigame is ended early (hotkey, pause menu button
    /// or – for clients with the mod – the host's message), and reset when the next
    /// minigame starts. So it applies to the result of the current/last minigame.
    /// </summary>
    public static class ForcedEnd
    {
        public const string ModeIntermediate = "intermediate";
        public const string ModeNoScore = "noScore";
        /// <summary>Client: the host ended it, the chosen scoring is not known here.</summary>
        public const string ModeUnknown = "unknown";

        public const string SourceHotkey = "hotkey";
        public const string SourcePauseMenu = "pauseMenu";
        public const string SourceHost = "host";

        /// <summary>Was the current/last minigame ended early?</summary>
        public static bool Active { get; private set; }
        /// <summary><see cref="ModeIntermediate"/>, <see cref="ModeNoScore"/> or <see cref="ModeUnknown"/>; null if not active.</summary>
        public static string Mode { get; private set; }
        /// <summary><see cref="SourceHotkey"/>, <see cref="SourcePauseMenu"/> or <see cref="SourceHost"/>; null if not active.</summary>
        public static string Source { get; private set; }
        /// <summary><c>MinigameDefinition.minigameName</c> of the ended minigame.</summary>
        public static string MinigameName { get; private set; }
        /// <summary>Counter, goes up by 1 on every early end (to detect new cases).</summary>
        public static int Count { get; private set; }

        private static SkipMode? _requested;
        private static bool _noScorePending;

        /// <summary>The host chose via the hotkey; the end follows right after.</summary>
        internal static void Request(SkipMode mode) => _requested = mode;

        /// <summary>The game is ending a minigame with forceEnd.</summary>
        internal static void Begin(bool isHost, string minigameName)
        {
            if (Active)
                return; // already recorded (e.g. called twice)
            Active = true;
            MinigameName = minigameName;
            Count++;
            if (_requested.HasValue)
            {
                Source = SourceHotkey;
                Mode = _requested.Value == SkipMode.NoScore ? ModeNoScore : ModeIntermediate;
                _noScorePending = _requested.Value == SkipMode.NoScore;
            }
            else if (isHost)
            {
                Source = SourcePauseMenu;
                Mode = ModeIntermediate;
            }
            else
            {
                Source = SourceHost;
                Mode = ModeUnknown;
            }
            _requested = null;
        }

        /// <summary>True once if "no scoring" should be applied to the result.</summary>
        internal static bool TakeNoScore()
        {
            bool pending = _noScorePending;
            _noScorePending = false;
            return pending;
        }

        /// <summary>A new minigame starts.</summary>
        internal static void Reset()
        {
            Active = false;
            Mode = null;
            Source = null;
            MinigameName = null;
            _requested = null;
            _noScorePending = false;
        }
    }
}
