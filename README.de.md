# Mod-Menü (Pummel Party)

🇬🇧 English: [README.md](README.md)

Ein Menü für alle Mods der Runde. **F4** öffnet und schließt es, am Controller **Select/Back lange halten**.
Links steht eine Seite pro Mod, rechts deren Einstellungen und Aktionen, unten die Beschreibung des gewählten Eintrags.
Das Menü selbst ändert nichts am Spiel. Solange es offen ist, bekommt das Spiel keine Eingaben (wie beim Chat).

## Bedienung

| | Tastatur / Maus | Controller |
|---|---|---|
| Auswählen | ↑ ↓, Maus, Mausrad | Steuerkreuz / linker Stick |
| Wert ändern | ← →, Klick auf die Pfeile | ← → |
| Ausführen / umschalten | Enter, Leertaste, Klick | A |
| Seite wechseln | Q / E, Tab, Bild ↑/↓, Klick links | LB / RB |
| Schließen | Esc, F4 | B, Select/Back halten |

Tasten anderer Mods lassen sich direkt im Menü neu belegen (Enter, dann die neue Taste; Entf = keine Taste).
Doppelt belegte Tasten werden rot markiert.

## Einstellungen (`BepInEx/config/modmenue.pummelparty.cfg`)

| Abschnitt | Eintrag | Standard | |
|---|---|---|---|
| Menu | Key | F4 | Öffnet/schließt das Menü |
| Menu | Language | Auto | Auto = wie das Spiel (Deutsch, sonst Englisch), Deutsch, English |
| Menu | ControllerHoldBack | true | Select/Back halten öffnet das Menü |
| Menu | HoldSeconds | 0.6 | Wie lange halten |
| Menu | Scale | 1.0 | Größe des Menüs (0,7–1,3) |

Bis 0.1.0 hießen Abschnitt und Einträge deutsch (`[Menü]`, `Taste`, `Sprache` …); sie werden beim ersten Start einmalig umbenannt, die Werte bleiben.

## Für Mod-Entwickler: Schnittstelle

Keine gemeinsame DLL, alles über Reflection. Jede Mod läuft auch ohne das Menü.

**Einstellungen** erscheinen automatisch: alle Einträge der BepInEx-Config jedes Plugins, nach Abschnitten.
Schalter, Zahlen (mit `AcceptableValueRange` als Balken), Aufzählungen, `AcceptableValueList`, Tasten.
Texte lassen sich nur in der Config-Datei ändern; das Menü nennt am Seitenende ihre Namen, nie die Werte (es könnte ein Token sein). Tags in `ConfigDescription`:

- `"ModMenu.Label=Anzeigename"`: Name im Menü statt des Config-Schlüssels; sprachabhängig `"ModMenu.Label.de=…"`, `"ModMenu.Label.en=…"`.
- `"ModMenu.Detail.en=…"` / `"ModMenu.Detail.de=…"`: Beschreibung je Sprache (sonst der Config-Text).
- `"ModMenu.Section.de=…"` / `"ModMenu.Section.en=…"`: Name des Abschnitts. Einträge ohne Tag bleiben im Abschnitt des vorigen Eintrags; gleiche Namen werden zu einem Abschnitt.
- `"ModMenu.Hide"`: Eintrag nicht zeigen.

**Aktionen und Anzeigen**: öffentliche Methode `IEnumerable ModMenuItems()` in der Plugin-Klasse (Instanz oder statisch).
Jedes Element ist ein `IDictionary<string, object>`:

| Schlüssel | Typ | |
|---|---|---|
| `Kind` | `"Header"`, `"Info"`, `"Button"`, `"Toggle"`, `"Choice"` | Standard `Button` |
| `Label` | `string` oder `Func<string>` | Pflicht; `Func` wird jeden Frame gelesen |
| `Section` | `string` | Überschrift, neue bei jedem Wechsel |
| `Detail` | `string` | Beschreibung unten |
| `Key` | `string` | Tastenhinweis, z. B. `"F3"` |
| `Blocked` | `Func<string>` | `null` = verfügbar, sonst Grund (ausgegraut) |
| `Run` | `Action` | bei `Button` |
| `Get` / `Set` | `Func<bool>` / `Action<bool>` | bei `Toggle` |
| `Get` / `Set` / `Options` | `Func<int>` / `Action<int>` / `string[]` | bei `Choice` |

`ModMenuItems()` wird bei jedem Öffnen neu abgefragt.

**Rückweg** (statisch, `ModMenue.Api` in der Assembly `ModMenue`):

```csharp
Type api = Type.GetType("ModMenue.Api, ModMenue");          // null, wenn das Menü fehlt
api?.GetMethod("Open").Invoke(null, new object[] { "meine.guid" }); // Menü auf meiner Seite öffnen
api?.GetMethod("Toast").Invoke(null, new object[] { "Text", 3f }); // Hinweis oben im Bild
// mit Name, Farbe und Symbol der Mod; Art "ok", "warn" oder null (ab 0.2.0):
api?.GetMethod("Notify")?.Invoke(null, new object[] { "meine.guid", "Text", "ok", 3f });
// Karte mit Knöpfen ("+" = grün, "-" = rot), jeden Frame aufrufen, solange sie sichtbar sein soll (ab 0.2.0):
api?.GetMethod("Card")?.Invoke(null, new object[] { "id", "meine.guid", "Titel", "Text", null, new[] { "+Ja", "-Nein" }, (Action<int>)(i => { }) });
// außerdem: Close(), IsOpen, Language ("de"/"en")
```

## Bauen

- `dotnet build`, `dotnet test`
- Installieren ins Spiel: `dotnet build src/ModMenue -t:InstallPlugin`. Für Spieler: der gemeinsame Installer aus dem [pummelmods-Release](https://github.com/RichtigerBot/pummelmods/releases).
