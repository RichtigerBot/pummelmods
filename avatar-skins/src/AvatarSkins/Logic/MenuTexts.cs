using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>
    /// How the config entries look in the mod menu (own mod, read from the tags of the config description): name and
    /// description in both languages, sorted into sections that follow the use instead of the config file.
    /// The config file itself keeps its English names and texts.
    /// </summary>
    public static class MenuTexts
    {
        private sealed class Entry
        {
            public string Section, De, En, DetailDe;
        }

        private static readonly Dictionary<string, (string De, string En)> Sections = new Dictionary<string, (string, string)>
        {
            ["own"] = ("Dein Avatar", "Your avatar"),
            ["look"] = ("Darstellung", "Display"),
            ["radial"] = ("Radialmenü und Emotes", "Radial menu and emotes"),
            ["share"] = ("Teilen", "Sharing"),
            ["host"] = ("Als Host", "As host"),
            ["keys"] = ("Tasten", "Keys"),
            ["update"] = ("Updates", "Updates"),
            ["debug"] = ("Debug", "Debug"),
        };

        /// <summary>Internal values that nobody edits by hand.</summary>
        private static readonly HashSet<string> Hidden = new HashSet<string> { "Avatars/RadialFavourites", "Sync/Shared", "Update/Skip" };

        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>
        {
            ["Avatars/Enabled"] = E("look", "Avatare anzeigen", "Show avatars", "Eigene Avatare statt der Spielfiguren zeigen."),
            ["Avatars/Folder"] = E("own", "Avatar-Ordner", "Avatar folder", ""),
            ["Avatars/Assignment"] = E("own", "Zuordnung Spieler und Datei", "Player to file", ""),
            ["Avatars/OwnAvatar"] = E("own", "Eigener Avatar", "Own avatar", ""),
            ["Avatars/Scale"] = E("own", "Größe", "Size", "Faktor auf die automatische Größe, gilt für alle Avatare."),
            ["Avatars/FitTo"] = E("own", "Größe ausrichten an", "Fit size to", ""),
            ["Avatars/HideHat"] = E("own", "Hut ausblenden", "Hide hat", "Hut der Spielfigur ausblenden, solange ein Avatar gezeigt wird. Sonst sitzt er auf dem Kopf des Avatars."),
            ["Avatars/HideCape"] = E("own", "Umhang ausblenden", "Hide cape", "Umhang der Spielfigur ausblenden, solange ein Avatar gezeigt wird."),
            ["Avatars/VRChatData"] = E("own", "VRChat-Datenordner", "VRChat data folder", ""),
            ["Avatars/AutoLoadout"] = E("own", "Erstes Preset in der Lobby anlegen", "Apply first loadout in the lobby", "Beim Beitritt zur Lobby das erste Preset (A) des Spiels anlegen. Ist die Farbe vergeben, bleibt deine Farbe vom Beitritt."),
            ["Avatars/HideExtras"] = E("own", "Körper-Extras ausblenden", "Hide body extras", "Körper-Extras der Spielfigur ausblenden, sie würden neben dem Avatar schweben."),
            ["Avatars/PreciseBounds"] = E("debug", "Grenzen jeden Frame berechnen (langsam)", "Recompute bounds every frame (slow)", "Kostet bei großen Avataren viel Leistung. Aus = einmal messen."),
            ["Avatars/CastShadows"] = E("look", "Schatten werfen", "Cast shadows", "Avatare werfen Schatten. Aus = schneller bei vielen Avataren."),
            ["Avatars/ExtraLights"] = E("look", "Zusatzlichter", "Extra lights", "Lampen und Effekte beleuchten den Avatar mit. Aus = nur das Hauptlicht, schneller."),
            ["Avatars/Shader"] = E("look", "Shader", "Shader", ""),
            ["Avatars/Glitter"] = E("look", "Glitzer", "Glitter", "Faktor auf die Helligkeit des Glitzers. 0 = aus."),
            ["Avatars/Outline"] = E("look", "Umriss", "Outline", "Faktor auf die Breite des Umrisses. 0 = aus, schneller."),
            ["Avatars/Brightness"] = E("look", "Helligkeit", "Brightness", "1 = volles Licht, kleiner = dunkler."),
            ["Avatars/Shading"] = E("look", "Schattierung", "Shading", "Schattierung zur Lichtrichtung: 0 = flach, 1 = volle Schattenseite."),
            ["Avatars/ToggleKey"] = E("keys", "Avatare an/aus", "Avatars on/off", "Avatare vorübergehend ein- und ausschalten, nur bei dir."),
            ["Avatars/CycleKey"] = E("keys", "Avatar wechseln", "Next avatar", "Wechselt durch alle Dateien im Ordner, danach kommt die Standardfigur."),
            ["Avatars/Language"] = E("look", "Sprache", "Language", ""),
            ["Avatars/RadialMenuKey"] = E("radial", "Radialmenü öffnen", "Open radial menu", "Öffnet das Radialmenü mit den Expressions deines Avatars (Klick wählt, Rechtsklick geht zurück)."),
            ["Avatars/RadialPad"] = E("radial", "Radialmenü am Controller", "Radial menu on the controller", "Rechten Stick drücken öffnet und schließt das Radialmenü."),
            ["Avatars/RadialShowcase"] = E("radial", "Avatar groß daneben zeigen", "Show avatar large beside it", "Zeigt deinen Avatar groß neben dem Radialmenü, mit der Maus drehbar."),
            ["Avatars/RadialShowcaseLight"] = E("radial", "Helligkeit des großen Avatars", "Brightness of the large avatar", "0,5 = etwa wie in der Lobby, 0,8 = voll."),
            ["Avatars/RadialListOpen"] = E("radial", "Avatar-Liste aufgeklappt", "Avatar list unfolded", "Die Avatar-Liste neben dem Radialmenü ist aufgeklappt."),
            ["Avatars/RadialAnimation"] = E("radial", "Animation im Radialmenü", "Radial menu animation", "Kurze Animation beim Öffnen und beim Wechsel in ein Untermenü."),
            ["Avatars/RadialTheme"] = E("radial", "Farben des Radialmenüs", "Radial menu colours", ""),
            ["Avatars/EmoteWheelKey"] = E("radial", "Emote-Rad öffnen", "Open emote wheel", "Öffnet das Emote-Rad. Läuft ein Emote, beendet dieselbe Taste es, Bewegen auch."),
            ["Avatars/EmoteWheelPad"] = E("radial", "Emote-Rad am Controller", "Emote wheel on the controller", "Linken Stick drücken öffnet das Emote-Rad und beendet ein laufendes Emote."),
            ["Sync/Enabled"] = E("share", "Avatare austauschen", "Share avatars", "Avatare mit den anderen Spielern austauschen, die diese Mod haben. Wirkt nach einem Neustart."),
            ["Sync/AlwaysShare"] = E("share", "Eigene Avatare immer teilen", "Always share own avatars", "Teilt jeden eigenen Avatar ohne Rückfrage. Damit bestätigst du, dass du ihn verteilen darfst."),
            ["Sync/MaxMB"] = E("share", "Größte Datei (MB)", "Largest file (MB)", "Größere VRM-Dateien werden weder geteilt noch geladen."),
            ["Sync/MaxTriangles"] = E("share", "Höchstens Dreiecke", "Maximum triangles", "Avatare anderer Spieler mit mehr Dreiecken werden nicht gezeigt."),
            ["Sync/ServerHint"] = E("share", "Hinweis ohne Gruppenserver", "Hint without a group server", "Hinweis in der Lobby, wenn kein Gruppenserver eingerichtet ist oder das Token abgelehnt wurde."),
            ["Sync/SourceUrl"] = E("share", "Adresse des Gruppenservers", "Group server address", ""),
            ["Sync/SourceToken"] = E("share", "Token des Gruppenservers", "Group server token", ""),
            ["Sync/AllowChangesInMatch"] = E("host", "Änderungen während der Partie", "Changes during the match", "Avatar-Einstellungen dürfen sich während der Partie ändern. Aus = nur in der Lobby."),
            ["Sync/EmotesInMinigames"] = E("host", "Emotes in Minigames", "Emotes in minigames", "Emotes während der Minigames erlauben. Gilt ab dem nächsten Partiestart."),
            ["Sync/PreviewBeforeApproval"] = E("host", "Vorschau vor der Freigabe", "Preview before approval", "Neue Avatare siehst du schon vor deiner Freigabe."),
            ["Sync/ApproveFriends"] = E("host", "Steam-Freunde automatisch freigeben", "Approve Steam friends automatically", "Avatare deiner Steam-Freunde brauchen keine Freigabe."),
            ["Sync/TrustedSteamIDs"] = E("host", "Vertraute Steam-IDs", "Trusted Steam IDs", ""),
            ["Sync/ApproveKey"] = E("keys", "Teilen bestätigen, Avatar annehmen", "Confirm sharing, accept avatar", "Bestätigt das Teilen deines Avatars. Als Host: nimmt einen neuen Avatar an."),
            ["Sync/RejectKey"] = E("keys", "Avatar ablehnen", "Reject avatar", "Als Host: lehnt einen neuen Avatar ab."),
            ["Sync/StatusKey"] = E("keys", "Sync-Fenster", "Sync window", "Fenster mit Spielern, Übertragungen und Freigaben."),
            ["Update/Check"] = E("update", "Beim Start nach Updates suchen", "Check for updates at game start", "Sucht auf GitHub nach einer neueren Version und fragt vor dem Herunterladen."),
            ["Debug/DevTools"] = E("debug", "Entwicklerwerkzeuge", "Developer tools", "„Stimmt nicht“ am Radialmenü und die Avatar-Prüfung im F9-Fenster."),
            ["Debug/PerfKey"] = E("debug", "Leistungsanzeige", "Performance window", "Fenster mit FPS, Avataren, Dreiecken und Benchmark."),
            ["Debug/PerfLogEvery"] = E("debug", "Leistungslog alle … Sekunden", "Performance log every … seconds", "Schreibt eine CSV-Zeile alle N Sekunden. 0 = aus."),
        };

        private static Entry E(string section, string de, string en, string detailDe) =>
            new Entry { Section = section, De = de, En = en, DetailDe = detailDe };

        /// <summary>Tags for one config entry; empty for entries without a text here.</summary>
        public static object[] Tags(string section, string key)
        {
            string id = section + "/" + key;
            if (Hidden.Contains(id))
                return new object[] { "ModMenu.Hide" };
            if (!Entries.TryGetValue(id, out var e))
                return new object[0];
            var s = Sections[e.Section];
            var tags = new List<object>
            {
                "ModMenu.Section.de=" + s.De, "ModMenu.Section.en=" + s.En, "ModMenu.Label.de=" + e.De, "ModMenu.Label.en=" + e.En,
            };
            if (e.DetailDe.Length > 0)
                tags.Add("ModMenu.Detail.de=" + e.DetailDe);
            return tags.ToArray();
        }

        public static IEnumerable<string> Known => Entries.Keys;
    }
}
