namespace HostTools
{
    public enum SaveHint { Queued, AlreadyQueued, NotHost, NoBoard }

    /// <summary>
    /// "Save now": the key queues the request, the game saves at the start of the next turn
    /// (a safe moment). Writing to disk is forced there.
    /// </summary>
    public sealed class SaveRequest
    {
        /// <summary>Text of a hint as shown in the game.</summary>
        public static string Text(SaveHint hint, bool english)
        {
            switch (hint)
            {
                case SaveHint.Queued:
                    return english ? "The game will be saved at the start of the next turn." : "Spielstand wird zu Beginn des nächsten Zugs gespeichert.";
                case SaveHint.AlreadyQueued:
                    return english ? "Saving is already queued." : "Speichern ist schon vorgemerkt.";
                case SaveHint.NotHost:
                    return english ? "Only the host can save." : "Nur der Host kann speichern.";
                default:
                    return english ? "Saving only works during a board match." : "Speichern geht nur während einer Brett-Partie.";
            }
        }

        public bool Pending { get; private set; }

        /// <summary>Key pressed. Returns the hint for the host.</summary>
        public SaveHint Press(bool isHost, bool onBoard)
        {
            if (!isHost)
                return SaveHint.NotHost;
            if (!onBoard)
                return SaveHint.NoBoard;
            if (Pending)
                return SaveHint.AlreadyQueued;
            Pending = true;
            return SaveHint.Queued;
        }

        /// <summary>The game is saving. Returns whether it should write to disk.</summary>
        public bool OnGameSave(bool gameWantsDisk, out bool manual)
        {
            manual = Pending;
            Pending = false;
            return gameWantsDisk || manual;
        }

        public void Reset() => Pending = false;

        public static string Saved(int turnNumberZeroBased, bool manual, bool english) =>
            !manual ? null
            : english ? $"Game saved (turn {turnNumberZeroBased + 1})."
            : $"Spielstand gespeichert (Zug {turnNumberZeroBased + 1}).";
    }
}
