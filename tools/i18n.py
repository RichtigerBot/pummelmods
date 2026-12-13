"""Translations for the converter's window and console prompts. English is the source text and the key;
German maps it to its translation. Missing entries fall back to English. Log output stays English.

Language: AVATAR_SKINS_LANG (en/de) or "language" in converter.json, else the system language.
"""
from __future__ import annotations

import locale
import os
import sys

LANGUAGE = "en"


def system_language() -> str:
    if sys.platform.startswith("win"):
        try:
            import ctypes  # noqa: PLC0415
            if ctypes.windll.kernel32.GetUserDefaultUILanguage() & 0x3FF == 0x07:
                return "de"
            return "en"
        except (AttributeError, OSError):
            pass
    for var in ("LC_ALL", "LC_MESSAGES", "LANG", "LANGUAGE"):
        v = os.environ.get(var, "")
        if v:
            return "de" if v.lower().startswith("de") else "en"
    try:
        loc = locale.getlocale()[0] or ""
    except ValueError:
        loc = ""
    return "de" if loc.lower().startswith(("de", "german")) else "en"


def resolve(setting: str | None, system: str | None = None) -> str:
    s = (setting or "").strip().lower()
    if s in ("de", "german", "deutsch"):
        return "de"
    if s in ("en", "english"):
        return "en"
    return system if system is not None else system_language()


def set_language(setting: str | None) -> str:
    global LANGUAGE
    LANGUAGE = resolve(os.environ.get("AVATAR_SKINS_LANG") or setting)
    return LANGUAGE


def T(en: str, **kw) -> str:
    s = DE.get(en, en) if LANGUAGE == "de" else en
    return s.format(**kw) if kw else s


DE = {
    # window
    "Avatar Skins – Converter": "Avatar Skins – Konverter",
    "Converter": "Konverter",
    "1. VRChat project": "1. VRChat-Projekt",
    "Search:": "Suchen:",
    "Add folder …": "Ordner hinzufügen …",
    "Search again": "Neu suchen",
    "Project": "Projekt",
    "Modified": "Geändert",
    "Source": "Quelle",
    "Folder": "Ordner",
    "Choose a project": "Projekt wählen",
    "Preview": "Vorschau",
    "Choose an avatar": "Avatar wählen",
    "Update preview": "Vorschau aktualisieren",
    "3. Settings": "3. Einstellungen",
    "Name:": "Name:",
    "Scale:": "Größe:",
    "Textures up to:": "Texturen bis:",
    "Triangles up to:": "Dreiecke bis:",
    "Toggles from the expressions menu (checked = entry on, as in VRChat)":
        "Umschalter aus dem Expressions-Menü (Haken = Eintrag eingeschaltet, wie in VRChat)",
    "Show all parameters (also without a menu entry)": "Alle Parameter zeigen (auch ohne Menüeintrag)",
    "Hide parts (materials)": "Teile ausblenden (Materialien)",
    "4. Convert": "4. Umwandeln",
    "Save to:": "Speichern in:",
    "Also put it into the mod's avatar folder: {path}": "Auch in den Avatar-Ordner der Mod legen: {path}",
    "Mod avatar folder not found (Pummel Party with BepInEx)": "Avatar-Ordner der Mod nicht gefunden (Pummel Party mit BepInEx)",
    "empty = found: {cmd}": "leer = gefunden: {cmd}",
    "not found, please enter the path": "nicht gefunden, bitte Pfad angeben",
    "Convert": "Umwandeln",
    "Cancel": "Abbrechen",
    "Error: {msg}": "Fehler: {msg}",
    "Searching VRChat projects …": "Suche VRChat-Projekte …",
    "{n} project(s) found.": "{n} Projekt(e) gefunden.",
    " Use “Add folder …” to choose the folder with your Unity projects.":
        " Über „Ordner hinzufügen …“ den Ordner mit deinen Unity-Projekten wählen.",
    "Folder with Unity projects": "Ordner mit Unity-Projekten",
    "searching avatars …": "suche Avatare …",
    "Avatars in {name} …": "Avatare in {name} …",
    "  · uploaded": "  · hochgeladen",
    "No avatar (VRCAvatarDescriptor) found.": "Kein Avatar (VRCAvatarDescriptor) gefunden.",
    "The project is empty (no scenes or prefabs in Assets).": "Das Projekt ist leer (keine Szenen oder Prefabs in Assets).",
    "{n} avatar(s). ": "{n} Avatar(e). ",
    "Selected automatically.": "Wird direkt gewählt.",
    "Please choose.": "Bitte wählen.",
    "Reading {name} …": "Lese {name} …",
    "{name}: {menu} toggles in the menu, {params} parameters, {mats} materials.":
        "{name}: {menu} Umschalter im Menü, {params} Parameter, {mats} Materialien.",
    "Menu": "Menü",
    "(off)": "(aus)",
    "More parameters": "Weitere Parameter",
    "No toggles found in the expressions menu.": "Keine Umschalter im Expressions-Menü gefunden.",
    "no preview": "keine Vorschau",
    "Image not readable: {msg}": "Bild nicht lesbar: {msg}",
    "Rendering preview …\n(Blender, about 10–20 s)": "Vorschau wird gerendert …\n(Blender, etwa 10–20 s)",
    "Rendering preview …": "Rendere Vorschau …",
    "Choose Blender": "Blender wählen",
    "Please choose a project and an avatar first.": "Bitte zuerst Projekt und Avatar wählen.",
    "{path} already exists. Replace it?": "{path} gibt es schon. Ersetzen?",
    "Toggles: ": "Umschalter: ",
    "Hidden: ": "Ausgeblendet: ",
    "Done:\n{path}": "Fertig:\n{path}",
    "\n\nAlso placed in:\n{path}": "\n\nAuch abgelegt in:\n{path}",
    "Converting {name} (takes a few minutes) …": "Wandle {name} um (dauert ein paar Minuten) …",
    "Language (after restart):": "Sprache (nach Neustart):",
    # 3D preview
    "Image": "Bild",
    "3D (browser, live)": "3D (Browser, live)",
    "Open in browser": "Im Browser öffnen",
    "3D preview in the browser:\n{url}\n\nToggles here apply immediately.":
        "3D-Vorschau im Browser:\n{url}\n\nUmschalter hier wirken sofort.",
    "Preparing the 3D model …": "Bereite das 3D-Modell vor …",
    "Preparing the 3D model …\n(Blender, about 10–30 s, only the first time)":
        "Bereite das 3D-Modell vor …\n(Blender, etwa 10–30 s, nur beim ersten Mal)",
    "The 3D model could not be created (details in the converter window).":
        "Das 3D-Modell konnte nicht erstellt werden (Details im Konverter-Fenster).",
    "Avatar Skins – 3D preview": "Avatar Skins – 3D-Vorschau",
    "Drag: rotate · Wheel: zoom · Right drag: move": "Ziehen: drehen · Mausrad: zoomen · Rechts ziehen: verschieben",
    "Reset view": "Ansicht zurücksetzen",
    "Loading model …": "Lade Modell …",
    "Choose an avatar in the converter.": "Wähle im Konverter einen Avatar.",
    "No connection to the converter.\nIs the converter window still open?":
        "Keine Verbindung zum Konverter.\nIst das Konverter-Fenster noch offen?",
    "Model could not be loaded": "Modell konnte nicht geladen werden",
    # console and errors
    "The converter needs the Python package PyYAML.\nInstall it now (pip, only for you)?":
        "Der Konverter braucht das Python-Paket PyYAML.\nJetzt installieren (pip, nur für dich)?",
    "PyYAML is missing. Install with:  {cmd} -m pip install --user pyyaml":
        "PyYAML fehlt. Installieren mit:  {cmd} -m pip install --user pyyaml",
    "PyYAML is missing. Install it now? [y/N]: ": "PyYAML fehlt. Jetzt installieren? [j/N]: ",
    "Window not available ({msg}), choosing in the console.": "Fenster nicht verfügbar ({msg}), Auswahl in der Konsole.",
    "No VRChat avatar projects found. Give a folder: --dir <folder with Unity projects>":
        "Keine VRChat-Avatar-Projekte gefunden. Ordner angeben: --dir <Ordner mit Unity-Projekten>",
    "No avatar found in the project": "Kein Avatar im Projekt gefunden",
    "Also put it into the mod's avatar folder ({path})? [y/N]: ": "Auch in den Avatar-Ordner der Mod legen ({path})? [j/N]: ",
    "Note: no Pummel Party folder with BepInEx found, only saved to": "Hinweis: keinen Pummel-Party-Ordner mit BepInEx gefunden, nur nach",
    "Windows Blender given, but Wine is missing: ": "Windows-Blender angegeben, aber Wine fehlt: ",
    "Blender not found: ": "Blender nicht gefunden: ",
    "Blender not found. Please install Blender 4.x or newer (blender.org) or give the path (--blender or in the window).":
        "Blender nicht gefunden. Bitte Blender 4.x oder neuer installieren (blender.org) "
        "oder den Pfad angeben (--blender bzw. im Fenster).",
    "Preview could not be created (output above)": "Vorschau konnte nicht erzeugt werden (Ausgabe oben)",
    "Blender printed nothing (wrong program or it did not start).": "Blender hat nichts ausgegeben (falsches Programm oder nicht gestartet).",
    "Full Blender output: {path}": "Vollständige Blender-Ausgabe: {path}",
    "Blender export failed (output above)": "Blender-Export fehlgeschlagen (Ausgabe oben)",
    "Cancelled": "Abgebrochen",
    # .unitypackage
    "Needed to open this package in Unity:": "Benötigt, um dieses Paket in Unity zu öffnen:",
    "at least {v}": "mindestens {v}",
    "version unknown, the current one should do": "Version unbekannt, die aktuelle sollte passen",
    "materials locked with {v}": "Materialien gesperrt mit {v}",
    "nothing found": "nichts gefunden",
    "{n} script(s) of unknown packages": "{n} Skript(e) aus unbekannten Paketen",
    "{n} shader(s) not in the package": "{n} Shader nicht im Paket",
    "{n} prefab(s) not in the package": "{n} Prefab(s) nicht im Paket",
    "{n} texture(s) not in the package": "{n} Textur(en) nicht im Paket",
    "Also referenced but missing: ": "Außerdem verwendet, aber nicht enthalten: ",
    "The converter itself does not need these packages: it reads the settings straight from the files. "
    "Missing shaders or textures may change the look.":
        "Der Konverter selbst braucht diese Pakete nicht: Er liest die Einstellungen direkt aus den Dateien. "
        "Fehlende Shader oder Texturen können das Aussehen verändern.",
    "Note: changes you made in your own Unity project are not in the package.":
        "Hinweis: Änderungen aus deinem eigenen Unity-Projekt sind im Paket nicht enthalten.",
    "Step failed ({step}, code {code})": "Schritt fehlgeschlagen ({step}, Code {code})",
}

YES = ("y", "yes", "j", "ja")
