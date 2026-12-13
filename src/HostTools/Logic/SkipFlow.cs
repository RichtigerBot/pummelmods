namespace HostTools
{
    /// <summary>
    /// Control flow without Unity: hotkey → choice → result. Hint texts are shown in the game (German).
    /// Returns which scoring should be run; the caller runs it.
    /// </summary>
    public sealed class SkipFlow
    {
        public const float ChoiceTimeoutSeconds = 15f;
        public const float HintSeconds = 3f;

        public const string HintNotHost = "Minigame Skip: Nur der Host kann ein Minigame beenden.";
        public const string HintNotRunning = "Minigame Skip: Gerade läuft kein Minigame, das sich beenden lässt.";
        public const string HintCancelled = "Minigame Skip: Abgebrochen.";

        private float _openedAt;

        public bool IsChoosing { get; private set; }
        public string Hint { get; private set; }
        public float HintUntil { get; private set; }

        /// <summary>Hotkey pressed. Opens the choice or closes it again.</summary>
        public void PressHotkey(bool isHost, bool canSkip, float now)
        {
            if (IsChoosing)
            {
                Close();
                ShowHint(HintCancelled, now);
                return;
            }
            if (!isHost)
            {
                ShowHint(HintNotHost, now);
                return;
            }
            if (!canSkip)
            {
                ShowHint(HintNotRunning, now);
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
                ShowHint(HintNotHost, now);
                return null;
            }
            if (!canSkip)
            {
                ShowHint(HintNotRunning, now);
                return null;
            }
            return mode;
        }

        public void Cancel(float now)
        {
            if (!IsChoosing)
                return;
            Close();
            ShowHint(HintCancelled, now);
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

        private void ShowHint(string text, float now)
        {
            Hint = text;
            HintUntil = now + HintSeconds;
        }
    }
}
