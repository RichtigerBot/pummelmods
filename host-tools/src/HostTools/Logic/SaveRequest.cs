namespace HostTools
{
    /// <summary>
    /// "Save now": the key queues the request, the game saves at the start of the next turn
    /// (a safe moment). Writing to disk is forced there. Hint texts are shown in the game (German).
    /// </summary>
    public sealed class SaveRequest
    {
        public const string HintQueued = "Spielstand wird zu Beginn des nächsten Zugs gespeichert.";
        public const string HintAlreadyQueued = "Speichern ist schon vorgemerkt.";
        public const string HintNotHost = "Nur der Host kann speichern.";
        public const string HintNoBoard = "Speichern geht nur während einer Brett-Partie.";

        public bool Pending { get; private set; }

        /// <summary>Key pressed. Returns the hint text for the host.</summary>
        public string Press(bool isHost, bool onBoard)
        {
            if (!isHost)
                return HintNotHost;
            if (!onBoard)
                return HintNoBoard;
            if (Pending)
                return HintAlreadyQueued;
            Pending = true;
            return HintQueued;
        }

        /// <summary>The game is saving. Returns whether it should write to disk.</summary>
        public bool OnGameSave(bool gameWantsDisk, out bool manual)
        {
            manual = Pending;
            Pending = false;
            return gameWantsDisk || manual;
        }

        public void Reset() => Pending = false;

        public static string Saved(int turnNumberZeroBased, bool manual) =>
            manual ? $"Spielstand gespeichert (Zug {turnNumberZeroBased + 1})." : null;
    }
}
