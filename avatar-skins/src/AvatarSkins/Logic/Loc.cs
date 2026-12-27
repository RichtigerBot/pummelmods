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
            ["Avatars"] = "Avatare",
            ["Check all avatars (pictures of every menu entry)"] = "Alle Avatare prüfen (Bilder von jedem Menüeintrag)",
            [" Developer tools (Looks wrong, avatar check)"] = " Entwicklerwerkzeuge (Stimmt nicht, Avatar-Prüfung)",
            ["Stop avatar check"] = "Avatar-Prüfung anhalten",
            ["Avatar check: {0}"] = "Avatar-Prüfung: {0}",
            ["stopped"] = "angehalten",
            ["done"] = "fertig",
            ["Reset avatar"] = "Avatar zurücksetzen",
            ["Undo reset"] = "Zurücksetzen rückgängig",
            ["Everything at default"] = "Alles auf Standard",
            ["Looks wrong"] = "Stimmt nicht",
            ["Describe…"] = "Mit Begründung…",
            ["Undo note"] = "Rückgängig",
            ["About: {0}"] = "Betrifft: {0}",
            ["Noted: {0}"] = "Notiert: {0}",
            ["Note removed."] = "Notiz entfernt.",
            ["Could not be saved (see log)."] = "Konnte nicht gespeichert werden (siehe Log).",
            ["whole avatar"] = "ganzer Avatar",
            ["What looks wrong?"] = "Was stimmt nicht?",
            ["Enter saves"] = "Enter speichert",
            ["Save"] = "Speichern",
            ["Cancel"] = "Abbrechen",
            ["Search…"] = "Suchen…",
            ["No match"] = "Kein Treffer",
            ["Wheel: zoom · drag: turn · right drag: move"] = "Mausrad: Zoom · Ziehen: drehen · Rechts ziehen: schieben",
            ["Double click: whole avatar"] = "Doppelklick: ganzer Avatar",
            ["Colours"] = "Farben",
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
            // Expressions (in-game menu)
            ["No own avatar set (OwnAvatar)."] = "Kein eigener Avatar eingestellt (OwnAvatar).",
            ["Avatar not loaded yet: join a lobby or game."] = "Avatar noch nicht geladen: Lobby oder Spiel betreten.",
            ["This avatar has no menu. Convert it again with the current converter."] = "Dieser Avatar hat kein Menü. Mit dem aktuellen Konverter neu umwandeln.",
            ["Open VRM folder"] = "VRM-Ordner öffnen",
            ["VRChat file"] = "VRChat-Datei",
            ["Several VRChat uploads fit this avatar. Newest first; pick the one you wore."] = "Mehrere VRChat-Uploads passen zu diesem Avatar. Neueste zuerst; wähle den, den du getragen hast.",
            ["Import VRChat settings"] = "VRChat-Einstellungen übernehmen",
            ["Takes the values you last used for this avatar in VRChat (LocalAvatarData)."] = "Übernimmt die Werte, die du zuletzt in VRChat für diesen Avatar hattest (LocalAvatarData).",
            ["No VRChat settings found for this avatar."] = "Keine VRChat-Einstellungen für diesen Avatar gefunden.",
            ["{0} of {1} entries taken from VRChat ({2})."] = "{0} von {1} Einträgen aus VRChat übernommen ({2}).",
            ["Sync window (status, approvals)"] = "Sync-Fenster (Status, Freigaben)",
            ["Players with the mod, transfers, approvals and the settings of your avatar."] = "Mitspieler mit Mod, Übertragungen, Freigaben und die Einstellungen deines Avatars.",
            ["off"] = "aus",
            ["Back"] = "Zurück",
            ["Default"] = "Standard",
            ["More…"] = "Mehr…",
            ["on"] = "an",

            // key labels
            ["Ctrl"] = "Strg",
            ["Shift"] = "Umschalt",

            // own avatar too heavy
            ["triangles"] = "Dreiecke",
            ["\"{0}\" has {1} triangles, others only show up to {2}. Reconvert it with fewer triangles."] =
                "„{0}“ hat {1} Dreiecke, die anderen zeigen höchstens {2}. Mit weniger Dreiecken neu umwandeln.",
            ["Too many triangles: others only show avatars up to {0}. Reconvert it with fewer triangles (converter: \"Triangles up to\")."] =
                "Zu viele Dreiecke: Die anderen zeigen Avatare nur bis {0}. Mit weniger Dreiecken neu umwandeln (Konverter: „Dreiecke bis“).",
            ["Note: {0} triangles, others only show up to {1}."] = "Hinweis: {0} Dreiecke, die anderen zeigen höchstens {1}.",

            // AlwaysShare, friends
            [" Always share my avatars (I may distribute them)"] = " Meine Avatare immer teilen (ich darf sie verteilen)",
            [" Approve avatars of Steam friends automatically (host)"] = " Avatare von Steam-Freunden automatisch freigeben (Host)",

            // invite code
            ["Group server: the token was rejected.\nCopy the current invite code and paste it here."] =
                "Gruppenserver: Das Token wurde abgelehnt.\nAktuellen Einladungscode kopieren und hier einfügen.",
            ["No group server set up: avatars load slowly over Steam.\nCopy the invite code (from whoever runs the server) and paste it here."] =
                "Kein Gruppenserver eingerichtet: Avatare laden langsam über Steam.\nEinladungscode (vom Server-Betreiber) kopieren und hier einfügen.",
            ["No invite code in the clipboard (it starts with AVS1-)."] = "Kein Einladungscode in der Zwischenablage (er beginnt mit AVS1-).",
            ["Group server set up: {0}"] = "Gruppenserver eingerichtet: {0}",
            ["Invite code copied. Send it only privately: it contains the group token."] =
                "Einladungscode kopiert. Nur privat weitergeben: Er enthält das Gruppen-Token.",
            ["Paste invite code"] = "Einladungscode einfügen",
            ["Copy invite code"] = "Einladungscode kopieren",

            // updater
            ["Avatar Skins {0} is installed at the next game start."] = "Avatar Skins {0} wird beim nächsten Spielstart installiert.",
            ["Update download failed. Next try at the next game start."] = "Update-Download fehlgeschlagen. Neuer Versuch beim nächsten Spielstart.",
            ["Update download damaged (checksum). Next try at the next game start."] =
                "Update-Download beschädigt (Prüfsumme). Neuer Versuch beim nächsten Spielstart.",
            ["Avatar Skins {0} downloaded. It is installed when you restart the game."] =
                "Avatar Skins {0} heruntergeladen. Wird beim nächsten Spielstart installiert.",
            ["Update could not be saved (see log)."] = "Update konnte nicht gespeichert werden (siehe Log).",
            ["Downloading update … {0} %"] = "Lade Update … {0} %",
            ["Avatar Skins {0} is available (you have {1})."] = "Avatar Skins {0} ist verfügbar (du hast {1}).",
            ["Download now? It is installed at the next game start."] = "Jetzt herunterladen? Installiert wird beim nächsten Spielstart.",
            ["Download"] = "Herunterladen",
            ["Later"] = "Später",
            ["Skip this version"] = "Überspringen",

            // performance window
            ["Mod: {0:0.00} ms per frame"] = "Mod: {0:0.00} ms pro Frame",
            ["Bottleneck (last {0} s): {1}"] = "Engpass (letzte {0} s): {1}",
            [" Hide avatars (test)"] = " Avatare ausblenden (Test)",
            ["Benchmark (about 45 s, keep the scene still)"] = "Benchmark (ca. 45 s, Szene möglichst ruhig)",
            ["Bounds every frame is on (slow): switch off"] = "Bounds jeden Frame ist an (langsam): ausschalten",
            [" Shadows"] = " Schatten",
            ["shared {0}…"] = "geteilt {0}…",
            ["No avatar files."] = "Keine Avatar-Dateien.",
            ["Your figure is not known yet (show your avatar once)."] = "Deine Figur ist noch nicht bekannt (eigenen Avatar einmal anzeigen).",
            ["Clone failed (see log)."] = "Klon fehlgeschlagen (siehe Log).",
            ["Clones: {0}"] = "Klone: {0}",
            ["Remove"] = "Entfernen",
            [" Outline"] = " Umriss",
            [" Extra lights"] = " Zusatzlichter",
            ["Benchmark: {0} …"] = "Benchmark: {0} …",

            // ServerSource
            ["off (no [Sync] SourceUrl)"] = "aus (kein [Sync] SourceUrl)",
            ["off (no [Sync] SourceToken)"] = "aus (kein [Sync] SourceToken)",
            ["token rejected, check [Sync] SourceToken"] = "Token abgelehnt, [Sync] SourceToken prüfen",
            ["on, last error: {0}"] = "an, letzter Fehler: {0}",
            ["on"] = "an",
            ["Server: {0}"] = "Server: {0}",
            ["uploaded to the server"] = "auf dem Server",
            ["Loading avatar from the server … {0} %"] = "Lade Avatar vom Server … {0} %",

            // Emote wheel (task 030)
            ["Emotes"] = "Emotes",
            ["Dances"] = "Tänze",
            ["Gestures"] = "Gesten",
            ["Taunts"] = "Spott",
            ["not loaded yet"] = "noch nicht geladen",
            ["Swing dance"] = "Swing-Tanz",
            ["Victory dance"] = "Siegestanz",
            ["Victory pose"] = "Siegerpose",
            ["Wave"] = "Winken",
            ["Look around"] = "Umschauen",
            ["Bored"] = "Gelangweilt",
            ["Shadow boxing"] = "Schattenboxen",
            ["Disappointed"] = "Enttäuscht",
            ["Sad"] = "Traurig",
            ["Despair"] = "Verzweifelt",
            ["Dizzy"] = "Schwindlig",
            ["Agony"] = "Qualen",
            ["Ew!"] = "Igitt!",
            ["Ground slam"] = "Bodenschlag",
            ["Belly flop"] = "Bauchklatscher",
            [" Allow emotes during minigames (host)"] = " Emotes während Minigames erlauben (Host)",
            ["Emotes during minigames: {0} (set by the host)"] = "Emotes während Minigames: {0} (legt der Host fest)",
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
