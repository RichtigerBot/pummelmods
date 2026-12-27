# Avatar Skins – Kurzanleitung

💬 Fragen und Austausch: **[Discord-Server](https://discord.gg/wgSkWYPK6c)**

**Du brauchst:** Pummel Party auf Steam. Sonst nichts.

**Windows, am einfachsten:** `AvatarSkins-Installieren.bat` von
**https://github.com/RichtigerBot/pummelmods/releases/latest** laden und doppelklicken. Er findet das Spiel, installiert
alles und fragt nach dem Einladungscode der Gruppe (optional). Nochmal ausführen = aktualisieren.

**Von Hand (auch Linux / Steam Deck):**

1. **Herunterladen:** Die neueste Datei `AvatarSkins-PummelParty-….zip` von
   **https://github.com/RichtigerBot/pummelmods/releases/latest** laden und entpacken.
2. **Spielordner öffnen:** In Steam Rechtsklick auf Pummel Party → *Verwalten* → *Lokale Dateien durchsuchen*.
3. **Kopieren:** Alles aus dem Ordner `Into-the-game-folder` in den Spielordner kopieren (neben `PummelParty.exe`).
4. **Nur Linux / Steam Deck:** In Steam Rechtsklick auf Pummel Party → *Eigenschaften* → *Startoptionen*:
   `WINEDLLOVERRIDES="winhttp=n,b" %command%`
5. **Spiel starten.** Fertig.

Die Avatare der anderen siehst du dann automatisch. Dein eigener wird automatisch geteilt. Avatare von Steam-Freunden gibt
der Host automatisch frei, andere neue bestätigt er mit **F6**.

**Updates:** Beim Spielstart fragt die Mod, wenn es eine neue Version gibt. Installiert wird sie beim nächsten Spielstart.

**Avatar im Spiel umstellen:** **F** (oder rechten Stick drücken) öffnet das Expressions-Menü deines Avatars wie in VRChat:
Kleidung und Teile an/aus, Varianten, Regler. Die anderen sehen dasselbe. Dafür den Avatar mit dem aktuellen Konverter neu
umwandeln.

**Emotes:** **G** (oder linken Stick drücken) öffnet das Emote-Rad mit Tänzen, Gesten und Spott. Dieselbe Taste oder Bewegen
beendet das Emote. Mitspieler mit der aktuellen Mod sehen es.

**Deinstallieren:** Unter Windows `AvatarSkins-Deinstallieren.bat` doppelklicken (im ZIP und auf der Release-Seite).
Sie entfernt Mod, Konverter, Config und Cache, fragt vor dem Löschen deiner eigenen Avatare und entfernt BepInEx nur, wenn
keine andere Mod es nutzt. Von Hand: siehe `ANLEITUNG.txt`, Abschnitt „Entfernen“.

**Schneller laden (optional):** Betreibt jemand aus der Gruppe den Avatar-Server, gibt er dir einen **Einladungscode**
(`AVS1-…`, im F4-Fenster *Einladungscode kopieren*). Den kopieren und im Spiel im F4-Fenster *Einladungscode einfügen*
drücken, oder beim Installer eingeben. Dann kommen die Avatare in Sekunden statt Minuten.

---

## Eigenen Avatar umwandeln: Konverter installieren und öffnen

Mit dem Skin-Konverter machst du aus deinem VRChat-Avatar (Unity-Projekt) eine Datei für die Mod.
Einmal einrichten, danach nur noch Schritt 4.

1. **Blender installieren:** https://www.blender.org/download/ → *Download Blender* → Installer ausführen,
   alles auf Standard lassen. Blender musst du nicht öffnen, der Konverter findet es selbst.
2. **Python installieren:** https://www.python.org/downloads/ → *Download Python* → Installer ausführen.
   **Wichtig:** Unten im ersten Fenster den Haken **„Add python.exe to PATH“** setzen, dann *Install Now*.
3. **Mod-Paket holen:** Die neueste `AvatarSkins-PummelParty-….zip` von
   **https://github.com/RichtigerBot/pummelmods/releases/latest** laden und entpacken
   (dasselbe Paket wie für die Mod, du brauchst den Ordner `Converter`).
4. **Konverter öffnen:** Im Ordner `Converter` auf **`Start-Converter.bat`** doppelklicken.
   - Beim ersten Start fragt er, ob er „PyYAML“ installieren soll: mit **Ja** bestätigen.
   - Danach öffnet sich das Fenster „Avatar Skins – Konverter“.
   - macOS: `Start-Converter.command` doppelklicken. Linux: `./start-converter.sh`.

**Klappt nicht?**
- „Python 3 nicht gefunden“ oder es öffnet sich der Microsoft Store: Python über den Link oben neu installieren
  und dabei den PATH-Haken setzen.
- Die anderen sehen deinen Avatar nicht? Im F4-Fenster steht dann „Zu viele Dreiecke“. Neu umwandeln; der Konverter reduziert schwere Avatare automatisch auf 280 000 Dreiecke („Dreiecke bis“).
- „Blender nicht gefunden“: Blender über den Link oben installieren, Konverter neu starten.
- Bei einem neuen Paket immer den neuen Ordner `Converter` benutzen, nicht den alten.
