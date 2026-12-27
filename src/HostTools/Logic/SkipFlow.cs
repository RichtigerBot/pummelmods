namespace HostTools
{
    public enum SkipHint { NotHost, NotRunning, Cancelled }

    /// <summary>
    /// Control flow without Unity: hotkey → choice → result.
    /// Returns which scoring should be run; the caller runs it.
    /// </summary>
    public sealed class SkipFlow
    {
        public const float ChoiceTimeoutSeconds = 15f;
        public const float HintSeconds = 3f;

        /// <summary>Text of a hint as shown in the game.</summary>
        public static string Text(SkipHint hint, bool english) =>
            hint == SkipHint.NotHost ? (english ? "Only the host can end a minigame." : "Nur der Host kann ein Minigame beenden.")
            : hint == SkipHint.NotRunning ? (english ? "No minigame is running that could be ended." : "Gerade läuft kein Minigame, das sich beenden lässt.")
            : english ? "Cancelled." : "Abgebrochen.";

        private float _openedAt;

        public bool IsChoosing { get; private set; }
        public SkipHint? Hint { get; private set; }
        public float HintUntil { get; private set; }

        /// <summary>Hotkey pressed. Opens the choice or closes it again.</summary>
        public void PressHotkey(bool isHost, bool canSkip, float now)
        {
            if (IsChoosing)
            {
                Close();
                ShowHint(SkipHint.Cancelled, now);
                return;
            }
            if (!isHost)
            {
                ShowHint(SkipHint.NotHost, now);
                return;
            }
            if (!canSkip)
            {
                ShowHint(SkipHint.NotRunning, now);
                return;
            }
            IsChoosing = true;
            _openedAt = now;
            Hint = null;
        }

        /// <summary>Choice made. Returns the scoring to run, or null.</summary>
        public SkipMode? Choose(SkipMode mode, bool isHost, bool canSkip, float now)
        {
            if (!IsChoosing)
                return null;
            Close();
            if (!isHost)
            {
                ShowHint(SkipHint.NotHost, now);
                return null;
            }
            if (!canSkip)
            {
                ShowHint(SkipHint.NotRunning, now);
                return null;
            }
            return mode;
        }

        public void Cancel(float now)
        {
            if (!IsChoosing)
                return;
            Close();
            ShowHint(SkipHint.Cancelled, now);
        }

        /// <summary>Every frame: close the choice when the minigame is over or the time runs out.</summary>
        public void Tick(bool isHost, bool canSkip, float now)
        {
            if (IsChoosing && (!isHost || !canSkip || now - _openedAt > ChoiceTimeoutSeconds))
                Close();
            if (Hint != null && now >= HintUntil)
                Hint = null;
        }

        private void Close() => IsChoosing = false;

        private void ShowHint(SkipHint hint, float now)
        {
            Hint = hint;
            HintUntil = now + HintSeconds;
        }
    }
}
