using System;
using System.Collections.Generic;

namespace ModMenue.Logic
{
    public enum LanguageSetting { Auto, Deutsch, English }

    /// <summary>Language of the menu ("de" or "en") and its fixed texts.</summary>
    public static class Lang
    {
        /// <summary>Auto follows the game language: German if the game is set to German, otherwise English.</summary>
        public static string Resolve(LanguageSetting setting, string gameLanguageCode)
        {
            switch (setting)
            {
                case LanguageSetting.Deutsch: return "de";
                case LanguageSetting.English: return "en";
                default:
                    return gameLanguageCode != null && gameLanguageCode.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? "de" : "en";
            }
        }

        public static readonly Dictionary<string, (string De, string En)> Texts = new Dictionary<string, (string, string)>
        {
            ["Title"] = ("MOD-MENÜ", "MOD MENU"),
            ["On"] = ("AN", "ON"),
            ["Off"] = ("AUS", "OFF"),
            ["Footer"] = ("↑ ↓  auswählen   ·   ← →  ändern   ·   Enter / A  ausführen   ·   Esc / B  schließen",
                          "↑ ↓  select   ·   ← →  change   ·   Enter / A  confirm   ·   Esc / B  close"),
            ["PageHint"] = ("Seite wechseln\nQ / E   ·   LB / RB", "Switch page\nQ / E   ·   LB / RB"),
            ["NoMods"] = ("Keine Mods gefunden", "No mods found"),
            ["ItemsFailed"] = ("Einträge dieser Mod konnten nicht geladen werden.", "Could not load the entries of this mod."),
            ["Blocked"] = ("Gerade nicht möglich: {0}", "Not possible right now: {0}"),
            ["Conflict"] = ("Doppelt belegt mit: {0}", "Also used by: {0}"),
            ["KeyHelp"] = ("Enter / Klick: neue Taste festlegen", "Enter / click: set a new key"),
            ["Direct"] = ("Direkt: {0}", "Shortcut: {0}"),
            ["Capture"] = ("Neue Taste drücken (mit Strg/Umschalt/Alt möglich).   Entf = keine Taste,   Esc = abbrechen.",
                           "Press the new key (Ctrl/Shift/Alt allowed).   Delete = no key,   Esc = cancel."),
            ["Taken"] = ("Schon belegt von {0}. Bitte eine andere Taste drücken.", "Already used by {0}. Please press another key."),
            ["CapturePill"] = ("Taste drücken …", "Press a key …"),
            ["FileOnly"] = ("Nur in der Config-Datei änderbar.", "Can only be changed in the config file."),
            ["Empty"] = ("(leer)", "(empty)"),
            ["Error"] = ("Fehler: {0}", "Error: {0}"),
            ["Ctrl"] = ("Strg", "Ctrl"),
            ["Shift"] = ("Umschalt", "Shift"),
            ["Space"] = ("Leertaste", "Space"),
        };

        public static string T(string key, string lang)
        {
            if (!Texts.TryGetValue(key, out var t))
                return key;
            return lang == "de" ? t.De : t.En;
        }

        /// <summary>
        /// Text from config tags: first "ModMenu.&lt;what&gt;.&lt;lang&gt;=", then "ModMenu.&lt;what&gt;="; otherwise null.
        /// what = Label, Detail or Section.
        /// </summary>
        public static string FromTags(object[] tags, string what, string lang)
        {
            if (tags == null)
                return null;
            string specific = "ModMenu." + what + "." + lang + "=";
            string general = "ModMenu." + what + "=";
            string fallback = null;
            foreach (object o in tags)
            {
                if (!(o is string s))
                    continue;
                if (s.StartsWith(specific, StringComparison.OrdinalIgnoreCase))
                    return s.Substring(specific.Length);
                if (fallback == null && s.StartsWith(general, StringComparison.OrdinalIgnoreCase))
                    fallback = s.Substring(general.Length);
            }
            return fallback;
        }
    }
}
