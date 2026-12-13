namespace HostTools
{
    /// <summary>Consolation item settings (from the config).</summary>
    public sealed class ConsolationSettings
    {
        /// <summary>How many of the latest minigames are looked at.</summary>
        public int Window = 5;
        /// <summary>How often someone must have had a bad placement within the window.</summary>
        public int MinBadResults = 3;
        /// <summary>How many of the last places count as "bad" (2 = last and second to last).</summary>
        public int BadPlaces = 2;
        /// <summary>After a consolation item, this many minigames pass before there is another one.</summary>
        public int Cooldown = 3;
    }
}
