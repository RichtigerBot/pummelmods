namespace HostTools
{
    /// <summary>Texts of the chat announcements (no Unity, so they are testable). Shown to everyone in the game, in the language of the host.</summary>
    public static class Announcements
    {
        public const string Sender = "Host Tools";

        public static string Consolation(string who, string itemName, int badCount, int window, bool english) =>
            english ? $"Consolation item for {who}: {itemName} ({badCount}× near the bottom in the last {window} minigames)."
            : $"Trost-Item für {who}: {itemName} ({badCount}× hinten in den letzten {window} Minigames).";

        /// <summary>House rules that are active at the start of the match.</summary>
        public static string RulesActive(string rules, bool english) =>
            english ? $"Active house rules: {rules}." : $"Aktive Hausregeln: {rules}.";

        /// <summary>The rule "consolation items" in <see cref="RulesActive"/>.</summary>
        public static string ConsolationRule(int window, int minBad, bool english) =>
            english ? $"consolation items (for whoever was near the bottom {minBad}× in the last {window} minigames)"
            : $"Trost-Items (wer in den letzten {window} Minigames {minBad}× hinten lag, bekommt eins)";

        /// <summary>Rich text like normal chat messages: bold, coloured sender before the text.</summary>
        public static string Format(string text, string colorHex = "FFC83DFF") =>
            $"<b><color=#{colorHex}>{Sender}:</color></b> {Escape(text)}";

        /// <summary>Player names can contain angle brackets, which would break rich text.</summary>
        public static string Escape(string text) =>
            text?.Replace("<", "‹").Replace(">", "›");
    }
}
