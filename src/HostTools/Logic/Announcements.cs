namespace HostTools
{
    /// <summary>Texts of the chat announcements (no Unity, so they are testable). The texts are shown in the game (German).</summary>
    public static class Announcements
    {
        public const string Sender = "Host Tools";

        public static string Consolation(string who, string itemName, int badCount, int window) =>
            $"Trost-Item für {who}: {itemName} ({badCount}× hinten in den letzten {window} Minigames).";

        /// <summary>House rules that are active at the start of the match.</summary>
        public static string RulesActive(string rules) => $"Aktive Hausregeln: {rules}.";

        /// <summary>Rich text like normal chat messages: bold, coloured sender before the text.</summary>
        public static string Format(string text, string colorHex = "FFC83DFF") =>
            $"<b><color=#{colorHex}>{Sender}:</color></b> {Escape(text)}";

        /// <summary>Player names can contain angle brackets, which would break rich text.</summary>
        public static string Escape(string text) =>
            text?.Replace("<", "‹").Replace(">", "›");
    }
}
