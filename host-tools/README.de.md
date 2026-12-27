# Host Tools (Pummel Party)

🇬🇧 English: [README.md](README.md)

BepInEx-5-Mod mit Werkzeugen für den **Host** und die Spielrunde. Jede Funktion ist einzeln in der Config schaltbar. Was das Spiel verändert, ist eine offene Hausregel: Sie ist standardmäßig aus und wird im Chat angesagt, sobald sie greift. Für alle Host-Funktionen brauchen Mitspieler die Mod nicht.

> ⚠️ **Ausnahme: Umschauen als Zuschauer.** Diese Funktion läuft auf dem eigenen Rechner. **Jeder Mitspieler, der sie nutzen will, muss die Mod selbst installieren.** Für alles andere reicht die Mod beim Host.

Alle Texte im Spiel, auch die Chat-Ansagen, sind deutsch oder englisch. Sie folgen der Sprache des Mod-Menüs, ohne Menü der des Spiels (Deutsch, sonst Englisch). Die Chat-Ansagen sehen alle in der Sprache des Hosts.

## Funktionen

### Minigame beenden (nur Host; bis 0.1.1 eigene Mod „Minigame Skip“)
Der Host kann ein laufendes Minigame vorzeitig beenden, z. B. wenn es festhängt. Danach läuft das Spiel normal weiter (Ergebnisbildschirm, Belohnungen, nächste Runde). Die Mod nutzt denselben Weg wie der eingebaute „Minigame überspringen“-Knopf des Spiels. Mitspieler brauchen dafür keine Mod.
- **F3** (nur beim Host, während Countdown oder Spiel) öffnet eine kleine Auswahl (dieselben Knöpfe gibt es auch auf der Host-Tools-Seite im Mod-Menü, F4):
  - **1** – Zwischenstand werten: reguläre Wertung des Spiels zum Zeitpunkt des Abbruchs. Bei Überlebens-Minigames bekommen die noch Lebenden die Spitzenwertung.
  - **2** – Ohne Wertung: Alle teilen sich Platz 1 und bekommen die Belohnung dafür. Für Trost-Items zählt das Minigame nicht.
  - **F3** nochmal – abbrechen. Nach 15 s schließt sich die Auswahl von selbst.
- **Pausemenü**: Der Knopf „Minigame überspringen“ erscheint bei allen Minigames (sonst nur bei Workshop-Minigames). Wertung dort: Zwischenstand.
- Bei Clients zeigt F3 nur den Hinweis, dass nur der Host beenden kann.
- Wer vorher Minigame Skip hatte: Der Installer entfernt den alten Ordner `BepInEx/plugins/MinigameSkip`, Host-Tools übernimmt Taste und Pausemenü-Einstellung einmalig (eine alte Taste F9 wird zu F3). Ist der alte Ordner noch da, bleibt die Funktion in Host-Tools aus, damit nichts doppelt läuft.

### Trost-Items (Hausregel, Standard: aus)
Wer in den letzten Minigames der laufenden Partie oft hinten lag, bekommt beim Minigame-Ergebnis ein Trost-Item.
- Standardregel: In den letzten **5** Minigames mindestens **3×** auf dem letzten oder vorletzten Platz. Bei 2 Teilnehmern zählt nur der letzte Platz.
- Das Item wird zufällig aus einer festgelegten Liste gezogen. In den Spielregeln deaktivierte Items werden übersprungen.
- Wer im Ergebnis schon ein Item bekommt, erhält keins zusätzlich. Nach einem Trost-Item gibt es **3** Minigames lang keins.
- Team-Modus: Statistik und Trost-Item gelten fürs Team.
- Minigames, in denen alle gleich platziert sind (z. B. „Ohne Wertung“ beim Minigame-Beenden), zählen nicht.
- Beim ersten gewerteten Minigame einer Partie sagt der Host im Chat an, dass die Hausregel aktiv ist. Jedes Trost-Item wird ebenfalls angesagt.
- Die Statistik beginnt bei jedem Brettstart neu.

### Geschenke verteilen: Items, Schlüssel, Pokale (Hausregel, Standard: aus)
Der Host kann auf dem Brett Items, Schlüssel und Pokale an Spieler und Bots verteilen, z. B. allen eine Shotgun. Mitspieler brauchen keine Mod, das Mod-Menü ist nicht nötig.
- **F2** oder im Mod-Menü (F4, Seite Host-Tools) „Geschenke verteilen öffnen“ öffnet ein eigenes Fenster. Vorher die Hausregel einschalten (Mod-Menü oder Config).
- Links die **Spieler** an- und abwählen (mehrere möglich, dazu „Alle“ und „Keine“), rechts das **Geschenk** wählen: Schlüssel, Pokale oder eines der Items, die in den Lobby-Regeln aktiv sind, mit den Icons des Spiels. Unten **Anzahl** pro Spieler (Items 1–5, Schlüssel 5–100 in 5er-Schritten, Pokale 1–3) und **Geben**. Das Fenster bleibt danach offen.
- Maus oder Tastatur: Pfeile bewegen, Tab wechselt zwischen Spielern und Geschenken, Leertaste wählt Spieler an/ab, + / - Anzahl, Enter gibt, Esc oder F2 schließt. Controller: Steuerkreuz, A Spieler an/ab, LB/RB Anzahl, X geben, B schließen.
- Solange das Fenster offen ist, bekommt das Spiel keine Eingaben. Beginnt ein Minigame, schließt es sich von selbst.
- Jede Vergabe wird in einer Zeile im Chat angesagt, z. B. „Host gibt Anna, Ben: Shotgun“ oder „Host gibt Anna: 10 Schlüssel“.
- Erreicht jemand durch einen Pokal die nötige Zahl zum Sieg, beendet das Spiel die Partie selbst: nach dem nächsten Landen auf einem Feld, spätestens am Rundenende.
- So vergebene Schlüssel zählen in der Statistik des Spiels als gesammelt, also auch für den Pokal „meiste Schlüssel“ am Partieende.
- Geht nur auf dem Brett, nicht im Minigame oder auf dem Ergebnisbildschirm.
- Team-Modus: Das Geschenk landet im gemeinsamen Vorrat, einmal pro Team, auch wenn mehrere Mitglieder gewählt sind.
- Mehr als 255 Stück pro Item, 255 Pokale oder 32767 Schlüssel kann das Spiel nicht speichern. Was nicht passt, wird nicht vergeben und dem Host gemeldet.
- Die Icons liest die Mod nur aus dem laufenden Spiel. Sie enthält keine Spielbilder und speichert keine.

### Spielstand speichern und sichern (Standard: an)
Ändert nichts am Spielverlauf, nur an der Sicherung. Nur beim Host.
- **Spielstand speichern** im Mod-Menü (F4, Seite Host-Tools) oder eine selbst gewählte Taste merkt das Speichern vor. Zu Beginn des nächsten Zugs schreibt das Spiel den Stand sicher auf die Platte, auch dort, wo es das sonst nicht täte (erster Zug, direkt nach dem Laden). Danach steht „Spielstand gespeichert (Zug N)“ im Chat.
- Pro Partie bleiben **20** Zug-Stände statt 4 erhalten. Sie erscheinen im normalen Lade-Dialog des Spiels.
- Nach jedem Speichern legt die Mod eine Kopie von `BoardSaves.pps` in `BepInEx/data/host-tools/saves/` ab, z. B. `BoardSaves_20261128-213005_Zug07.pps`. Sie behält höchstens 50 Kopien und keine älter als 30 Tage, die neueste bleibt immer.

**Kopie zurückspielen** (Spiel vorher beenden):
1. Die aktuelle `BoardSaves.pps` zur Sicherheit wegkopieren. Unter Proton liegt sie in `~/.local/share/Steam/steamapps/compatdata/880940/pfx/drive_c/users/steamuser/AppData/LocalLow/Rebuilt Games/Pummel Party/`.
2. Die gewünschte Kopie aus `BepInEx/data/host-tools/saves/` dorthin kopieren und in `BoardSaves.pps` umbenennen.
3. Spiel starten, im Lade-Dialog den Zug-Stand wählen.

### Truhen-Diagnose (Standard: an)
Nur lesend, nur beim Host. Erscheint eine neue Truhe (oder ein Waffenfeld), rechnet die Mod die Feldwahl des Spiels nach und schreibt sie nach `BepInEx/data/host-tools/chest-log/Chests_<Datum>.txt` (Bericht auf Englisch), eine Datei pro Partie.
Das Spiel gibt jedem freien Feld als Wert den kleinsten Abstand: Laufweg jedes Spielers vorwärts, Abstand zu und von jeder anderen Truhe, Abstand von jedem Waffenfeld. Aus den 15 Feldern mit dem höchsten Wert lost es eines aus. Findet es keinen Weg, zählt der Abstand als 1000.
Der Bericht zeigt Spieler- und Truhenpositionen, das gewählte Feld mit Platz, Wert und dem begrenzenden Abstand, die Grenze der 15er-Auswahl, Gleichstände an der Grenze und Felder mit Abstand 1000. Bei Gleichstand ist die Reihenfolge im Spiel zufällig, die Rangliste im Bericht sortiert dann nach Feldnummer.

### Umschauen als Zuschauer (Standard: an) – ⚠️ jeder braucht die Mod
Auf dem Brett kann man sich mit der Umschau-Taste des Spiels („View Map“: **R**, am Controller dieselbe Taste) jederzeit frei umsehen, auch wenn ein anderer Spieler am Zug ist. Das funktioniert auch während Würfeln, Laufen, Items, Shop und Ereignissen.
- Die Steuerung ist dieselbe wie beim Umschauen am Zug: bewegen und zoomen.
- Erneut **R** beendet die Ansicht. Kommt man selbst an die Reihe oder beginnt ein Minigame, springt sie automatisch zurück.
- Für den Spieler am Zug bleibt alles wie im Spiel.
- In der Kartenansicht zeigt ein Pfeil in der Farbe des Spielers am Zug auf ihn, mit seinem Namen. Ist er nicht im Bild, steht der Pfeil am Bildrand und zeigt in seine Richtung. Der Pfeil erscheint auch beim normalen Umschauen am Zug, aber nur bei Spielern mit Mod.
- Rein lokal: Mitspieler sehen davon nichts, am Spielablauf ändert sich nichts. Kamerafahrten des Spiels, etwa zu einem Ereignis, holt die Mod nach dem Beenden nach.

## Einstellungen
`BepInEx/config/hosttools.pummelparty.cfg` (wird beim ersten Start angelegt).

Alle Einstellungen gibt es auch im Mod-Menü (F4). Die Namen in der Datei sind englisch; bis 0.4.0 waren sie deutsch und werden beim ersten Start einmalig umbenannt, die Werte bleiben.

Abschnitt `[ConsolationItems]` (Trost-Items):
`Enabled` (false), `Window` (5), `MinTimesAtBottom` (3), `BottomPlaces` (2), `Cooldown` (3), `Items` (`BoxingGlove, HealthKit, Magnet, BeeHive, Eggplant`).

Abschnitt `[GiveItems]` (Geschenke verteilen): `Enabled` (false), `Key` (F2).

Abschnitt `[Saving]` (Speichern): `Key` (leer = nur über das Mod-Menü), `TurnSaves` (20, 0 = Spiel-Standard), `Backup` (true), `BackupFolder` (leer = Standard), `BackupsKept` (50), `BackupMaxAgeDays` (30).

Abschnitt `[Diagnostics]`: `ChestLog` (true).

Abschnitt `[EndMinigame]` (Minigame beenden): `Key` (F3), `PauseMenuButtonForAll` (true).

Abschnitt `[LookAround]` (Umschauen): `Enabled` (true), `Key` (leer = nur die Spielbelegung „View Map“; sonst zusätzliche Tastatur-Taste).

Mögliche Item-Namen: BoxingGlove, Shotgun, HealthKit, BeeHive, Magnet, Eggplant, SwapItem, WreckingBall, RocketSkewer, TacticalCactus, Present, SummoningStaff, GigaLaser, NukeBarrel, Challenge.

## Installation
Am einfachsten mit dem gemeinsamen Installer aus dem [pummelmods-Release](https://github.com/RichtigerBot/pummelmods/releases).

Aus dem Quellcode (Voraussetzung: BepInEx 5 im Spielordner):
```
dotnet build src/HostTools -t:InstallPlugin
```
Das kopiert `HostTools.dll` nach `<Spielordner>/BepInEx/plugins/HostTools/`. Trost-Items sind standardmäßig aus; einschalten im Mod-Menü oder in der Config (`[ConsolationItems] Enabled = true`).

## Deinstallation
Ordner `BepInEx/plugins/HostTools/` löschen, optional auch `BepInEx/config/hosttools.pummelparty.cfg`.

## Entwicklung
- Bauen: `dotnet build`, Testen: `dotnet test` (Logik ohne Unity in `src/HostTools/Logic/`).

## Schnittstelle für andere Plugins: vorzeitiges Minigame-Ende
Statische Klasse `HostTools.ForcedEnd` in `HostTools.dll` (bis minigame-skip 0.1.1: `MinigameSkip.ForcedEnd, MinigameSkip`), per Reflection lesbar:

| Mitglied | Typ | Bedeutung |
|---|---|---|
| `Active` | bool | aktuelles/letztes Minigame wurde vorzeitig beendet |
| `Mode` | string | `intermediate`, `noScore` oder `unknown` (Client: Wertung des Hosts unbekannt) |
| `Source` | string | `hotkey`, `pauseMenu` (Host) oder `host` (Client, Ende kam vom Host) |
| `MinigameName` | string | `MinigameDefinition.minigameName` |
| `Count` | int | steigt bei jedem vorzeitigen Ende um 1 |

Gesetzt, sobald das Spiel das Ende einleitet (vor dem Ergebnisbildschirm). Zurückgesetzt, wenn das nächste Minigame geladen ist.
