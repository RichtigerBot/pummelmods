# Avatar Skins – Kurzanleitung

💬 Fragen und Austausch: **[Discord-Server](https://discord.gg/wgSkWYPK6c)**

**Du brauchst:** Pummel Party auf Steam. Sonst nichts.

1. **Herunterladen:** Die neueste Datei `AvatarSkins-PummelParty-….zip` von
   **https://github.com/RichtigerBot/pummelmods/releases/latest** laden und entpacken.
2. **Spielordner öffnen:** In Steam Rechtsklick auf Pummel Party → *Verwalten* → *Lokale Dateien durchsuchen*.
3. **Kopieren:** Alles aus dem Ordner `Into-the-game-folder` in den Spielordner kopieren (neben `PummelParty.exe`).
4. **Nur Linux / Steam Deck:** In Steam Rechtsklick auf Pummel Party → *Eigenschaften* → *Startoptionen*:
   `WINEDLLOVERRIDES="winhttp=n,b" %command%`
5. **Spiel starten.** Fertig.

Die Avatare der anderen siehst du dann automatisch. Ist ein neuer Avatar dabei, bestätigt ihn der Host mit **F6**.

**Schneller laden (optional):** Betreibt jemand aus der Gruppe den Avatar-Server, trag in
`BepInEx/config/avatarskins.pummelparty.cfg` unter `[Sync]` die Adresse bei `SourceUrl` und das Gruppen-Token bei
`SourceToken` ein. Dann kommen die Avatare in Sekunden statt Minuten.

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
- „Blender nicht gefunden“: Blender über den Link oben installieren, Konverter neu starten.
- Bei einem neuen Paket immer den neuen Ordner `Converter` benutzen, nicht den alten.
