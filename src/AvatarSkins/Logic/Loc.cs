using System.Collections.Generic;
using System.Globalization;

namespace AvatarSkins
{
    /// <summary>
    /// Translations for texts the player sees (prompts, status window, hints). English is the source text and
    /// the key; other languages map it to their translation. Missing entries fall back to English.
    /// Log messages stay English.
    /// </summary>
    public static class Loc
    {
        /// <summary>Active language code ("en" or "de").</summary>
        public static string Language = "en";

        /// <summary>Config value "auto", "en" or "de"; auto follows the system language.</summary>
        public static string Resolve(string setting, string systemLanguage)
        {
            string s = (setting ?? "").Trim().ToLowerInvariant();
            if (s == "de" || s == "german" || s == "deutsch")
                return "de";
            if (s == "en" || s == "english")
                return "en";
            return systemLanguage == "German" ? "de" : "en";
        }

        public static string T(string en)
        {
            if (Language == "de" && De.TryGetValue(en, out var de))
                return de;
            return en;
        }

        public static string F(string en, params object[] args) => string.Format(CultureInfo.InvariantCulture, T(en), args);

        public static IReadOnlyDictionary<string, string> German => De;

        private static readonly Dictionary<string, string> De = new Dictionary<string, string>
        {
            // Plugin
            ["Avatar: {0}"] = "Avatar: {0}",
            ["Default figure"] = "Standardfigur",
            ["Avatars on"] = "Avatare an",
            ["Avatars off"] = "Avatare aus",

            // Sync: hints
            ["Steam is not available: avatars are not shared.\nOnly you can see your avatar."] =
                "Steam ist nicht verfügbar: Avatare werden nicht geteilt.\nDeinen Avatar siehst nur du.",
            ["Sharing \"{0}\" is not confirmed ({1} in the lobby)."] = "Teilen von \"{0}\" ist nicht bestätigt ({1} in der Lobby).",
            ["\"{0}\" is larger than {1} MB and is not shared."] = "\"{0}\" ist größer als {1} MB und wird nicht geteilt.",
            ["Not yet arrived at: {0}"] = "Noch nicht angekommen bei: {0}",
            ["The host has not approved your avatar yet."] = "Der Host hat deinen Avatar noch nicht freigegeben.",
            ["{0} player(s) without this mod see the default figure."] = "{0} Mitspieler ohne diesen Mod sehen die Standardfigur.",
            ["Your avatar is not visible to everyone:"] = "Dein Avatar ist nicht bei allen sichtbar:",
            ["OK"] = "OK",
            ["Show status"] = "Status anzeigen",

            // Sync: bottom bar
            ["Share your avatar \"{0}\" with the group?\n{1}: Yes – you confirm that you may distribute it."] =
                "Deinen Avatar \"{0}\" mit der Runde teilen?\n{1}: Ja – du bestätigst, dass du ihn verteilen darfst.",
            ["Loading avatar … {0} %"] = "Lade Avatar … {0} %",

            // Sync: approval prompt
            ["New avatar – approval needed"] = "Neuer Avatar – Freigabe nötig",
            ["\"{0}\" wants to show an avatar ({1:0.0} MB)."] = "\"{0}\" möchte einen Avatar zeigen ({1:0.0} MB).",
            ["Preview on: only you see it already, the others only after your approval."] =
                "Vorschau an: nur du siehst ihn schon, die anderen erst nach deiner Freigabe.",
            ["Until you approve it, everyone (you too) sees the default figure."] =
                "Bis zu deiner Freigabe sehen ihn alle (auch du) als Standardfigur.",
            ["({0} more after this)"] = "(danach noch {0} weitere)",
            ["Accept  [{0}]"] = "Annehmen  [{0}]",
            ["Reject  [{0}]"] = "Ablehnen  [{0}]",
            ["Accept"] = "Annehmen",
            ["Reject"] = "Ablehnen",
            ["Preview"] = "Vorschau",
            ["Preview off"] = "Vorschau aus",

            // Sync: status window
            ["Steam not available, sync off."] = "Steam nicht verfügbar, Sync aus.",
            ["In the match"] = "In der Partie",
            ["In the lobby"] = "In der Lobby",
            ["No lobby"] = "Keine Lobby",
            [", you are the host"] = ", du bist Host",
            [", the host decides on approvals"] = ", Host entscheidet über Freigaben",
            [" Allow changes during the match (host)"] = " Änderungen während der Partie erlauben (Host)",
            ["Changes during the match: {0} (set by the host)"] = "Änderungen während der Partie: {0} (legt der Host fest)",
            ["allowed"] = "erlaubt",
            ["only in the lobby"] = "nur in der Lobby",
            ["Your avatar"] = "Dein Avatar",
            ["none selected (F7 or [Avatars] OwnAvatar)"] = "keiner gewählt (F7 oder [Avatars] OwnAvatar)",
            ["larger than {0} MB, not shared"] = "größer als {0} MB, wird nicht geteilt",
            ["Confirm sharing (I may distribute it)"] = "Teilen bestätigen (ich darf ihn verteilen)",
            ["shared; arrived at: {0}"] = "geteilt; angekommen bei: {0}",
            ["nobody yet"] = "noch niemandem",
            ["Players with the mod ({0})"] = "Mitspieler mit Mod ({0})",
            ["none"] = "keine",
            [" ≠ yours"] = " ≠ deine",
            ["    Settings: {0}"] = "    Einstellungen: {0}",
            [" Trust (Steam ID {0}): avatars without asking"] = " Vertrauen (Steam-ID {0}): Avatare ohne Rückfrage",
            ["Settings of your avatar (apply for everyone)"] = "Einstellungen deines Avatars (gelten bei allen)",
            ["no own avatar"] = "kein eigener Avatar",
            ["Match running: locked. \"Allow changes during the match\" above unlocks it."] =
                "Partie läuft: gesperrt. Oben „Änderungen während der Partie erlauben“ schaltet frei.",
            ["Match running: locked, the host does not allow changes during the match."] =
                "Partie läuft: gesperrt, der Host erlaubt keine Änderungen während der Partie.",
            ["Close"] = "Schließen",
            ["Scale"] = "Größe",
            ["Brightness"] = "Helligkeit",
            ["Shading"] = "Schatten",
            ["Hat size"] = "Hutgröße",
            ["Hat height"] = "Huthöhe",
            [" Hide hat"] = " Hut ausblenden",
            [" Hide cape"] = " Umhang ausblenden",
            ["saved in {0}"] = "gespeichert in {0}",
            ["Reset (config values)"] = "Zurücksetzen (Config-Werte)",

            // key labels
            ["Ctrl"] = "Strg",
            ["Shift"] = "Umschalt",

            // ServerSource
            ["off (no [Sync] SourceUrl)"] = "aus (kein [Sync] SourceUrl)",
            ["off (no [Sync] SourceToken)"] = "aus (kein [Sync] SourceToken)",
            ["token rejected, check [Sync] SourceToken"] = "Token abgelehnt, [Sync] SourceToken prüfen",
            ["on, last error: {0}"] = "an, letzter Fehler: {0}",
            ["on"] = "an",
            ["Server: {0}"] = "Server: {0}",
            ["uploaded to the server"] = "auf dem Server",
            ["Loading avatar from the server … {0} %"] = "Lade Avatar vom Server … {0} %",

            // SyncRules.Status
            ["shares no avatar"] = "teilt keinen Avatar",
            ["rejected"] = "abgelehnt",
            ["too large"] = "zu groß",
            ["loading {0} %"] = "lädt {0} %",
            ["not loaded"] = "nicht geladen",
            ["shown"] = "angezeigt",
            ["waiting for your approval"] = "wartet auf deine Freigabe",
            ["waiting for the host's approval"] = "wartet auf Freigabe des Hosts",
        };
    }
}
