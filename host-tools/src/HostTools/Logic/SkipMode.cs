namespace HostTools
{
    /// <summary>Scoring when a minigame is ended early.</summary>
    public enum SkipMode
    {
        /// <summary>Score the current standings (the game's regular scoring).</summary>
        Intermediate,
        /// <summary>No scoring: everyone gets the same points, everyone shares 1st place.</summary>
        NoScore
    }
}
