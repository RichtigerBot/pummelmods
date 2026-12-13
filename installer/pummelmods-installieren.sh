#!/usr/bin/env bash
# Pummel Party mods: installer / updater for Linux (Steam with Proton). Same steps as PummelMods-Installieren.bat:
# find the game, choose mods, take the packages next to this file or the newest GitHub release (sha256 checked),
# copy them into the game folder. Configs and avatars stay untouched. Running it again = update.
# Test hooks: PM_GAME_DIR, PM_SELECT ("1,3" / "alle"), PM_INVITE ("-" = skip), PM_OFFLINE=1, PM_NO_WAIT=1.
set -euo pipefail

REPO_GH="RichtigerBot/pummelmods"
HERE="$(cd "$(dirname "$0")" && pwd)"
# Id | name | plugin folder | tag prefix | asset prefix | two lines of description
MODS=(
  "mod-menue|Mod-Menue|ModMenue|mod-menue-v|ModMenue-PummelParty-|Ein Menue fuer alle Mods: F4 (Controller: Select/Back halten).|Empfohlen, sobald du mehr als eine Mod nutzt."
  "host-tools|Host-Tools (mit Freedom to roam und Minigame Skip)|HostTools|host-tools-v|HostTools-PummelParty-|Enthaelt Freedom to roam: freie Kamera auf dem Brett, auch wenn ein anderer dran ist.|Dafuer braucht JEDER Mitspieler die Mod. Dazu Werkzeuge fuer den Host: Minigame beenden (F3), Spielstand speichern."
  "avatar-skins|Avatar Skins|AvatarSkins|avatar-skins-v|AvatarSkins-PummelParty-|Spieler erscheinen als eigene VRM-Avatare (nur Optik), geteilt ueber Steam.|Mit Konverter fuer VRChat-Avatare."
)
field() { local IFS='|'; local a=($1); echo "${a[$2]}"; }

c() { printf '\033[%sm%s\033[0m\n' "$1" "$2"; }
say() { echo "$*"; }
fail() { echo; c 31 "FEHLER: $*"; exit 1; }

find_game() {
  if [ -n "${PM_GAME_DIR:-}" ]; then echo "$PM_GAME_DIR"; return; fi
  local roots=("$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root" "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam")
  local libs=() r l
  for r in "${roots[@]}"; do
    [ -d "$r" ] || continue
    libs+=("$r")
    if [ -f "$r/steamapps/libraryfolders.vdf" ]; then
      while IFS= read -r l; do libs+=("$l"); done < <(sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$r/steamapps/libraryfolders.vdf")
    fi
  done
  for l in "${libs[@]}"; do
    if [ -f "$l/steamapps/common/Pummel Party/PummelParty.exe" ]; then echo "$l/steamapps/common/Pummel Party"; return; fi
  done
}

wait_game_closed() {
  [ -n "${PM_NO_WAIT:-}" ] && return
  while pgrep -x 'PummelParty.exe' >/dev/null 2>&1; do
    read -r -p 'Pummel Party laeuft noch. Bitte das Spiel beenden und dann Enter druecken ' _ </dev/tty || true
  done
}

# newest unpacked package next to this script: prints its folder and version, separated by |
local_package() {
  local asset="$1" best="" bestver="" d v
  for d in "$HERE/$asset"*/; do
    [ -d "$d/Into-the-game-folder" ] || continue
    v="$(basename "$d")"; v="${v#"$asset"}"
    [[ "$v" =~ ^[0-9]+(\.[0-9]+)*$ ]] || continue
    if [ -z "$bestver" ] || [ "$(printf '%s\n%s\n' "$bestver" "$v" | sort -V | tail -1)" = "$v" ]; then best="${d%/}"; bestver="$v"; fi
  done
  [ -n "$best" ] && echo "$best|$bestver"
}

RELEASES=""
load_releases() {  # once, in the main shell (not in $(...), or the result is lost)
  [ -n "$RELEASES" ] && return
  RELEASES="[]"
  [ -n "${PM_OFFLINE:-}" ] && return
  command -v python3 >/dev/null || { c 33 "python3 fehlt, deshalb kein Download von GitHub."; return; }
  say "Frage GitHub nach den neuesten Versionen ..."
  RELEASES="$(curl -fsSL -A PummelMods-Installer -H 'Accept: application/vnd.github+json' "https://api.github.com/repos/$REPO_GH/releases?per_page=100")" \
    || { c 33 "GitHub nicht erreichbar."; RELEASES="[]"; }
}

# newest release of a mod: prints "url|sha256|version|size" or nothing
release_asset() {
  command -v python3 >/dev/null || return 0
  printf '%s' "$RELEASES" | python3 -c '
import json, sys, re
tag, asset = sys.argv[1], sys.argv[2]
best = None
for r in json.load(sys.stdin):
    t = r.get("tag_name", "")
    if r.get("draft") or r.get("prerelease") or not t.startswith(tag): continue
    v = t[len(tag):]
    if not re.fullmatch(r"\d+(\.\d+)*", v): continue
    for a in r.get("assets", []):
        d = a.get("digest") or ""
        if a.get("name") == asset + v + ".zip" and d.startswith("sha256:"):
            key = tuple(int(x) for x in v.split("."))
            if best is None or key > best[0]:
                best = (key, a["browser_download_url"], d[7:], v, a.get("size", 0))
if best: print("%s|%s|%s|%s" % best[1:])
' "$1" "$2" 2>/dev/null || true
}

decode_invite() {  # prints "url|token" or nothing
  local s; s="$(printf '%s' "$1" | tr -d ' \t\r\n"'"'"'')"
  [[ "${s^^}" == AVS1-* ]] || return 0
  s="${s:5}"; s="$(printf '%s' "$s" | tr -- '-_' '+/')"
  while [ $(( ${#s} % 4 )) -ne 0 ]; do s="$s="; done
  local text; text="$(printf '%s' "$s" | base64 -d 2>/dev/null)" || return 0
  local url token
  url="$(printf '%s\n' "$text" | head -1 | tr -d '\r' | sed 's:/*$::')"
  token="$(printf '%s\n' "$text" | sed -n '2,$p' | tr -d '\r' | sed '/^$/d')"
  [[ "$url" =~ ^https?://[^\"]+$ ]] || return 0
  [ -n "$token" ] && [ "$(printf '%s\n' "$token" | wc -l)" -eq 1 ] || return 0
  [[ "$token" == *'"'* || "$token" == *'\'* ]] && return 0
  echo "$url|$token"
}

cfg_get() {  # file section key
  [ -f "$1" ] || return 0
  awk -v s="$2" -v k="$3" '
    /^[[:space:]]*\[.*\][[:space:]]*$/ { cur=$0; gsub(/^[[:space:]]*\[|\][[:space:]]*$/, "", cur); next }
    cur==s { line=$0; if (match(line, "^[[:space:]]*" k "[[:space:]]*=")) { sub(/^[^=]*=[[:space:]]*/, "", line); sub(/[[:space:]\r]*$/, "", line); print line; exit } }
  ' "$1"
}

cfg_set() {  # file section key value: replace the key in its section, or add it (and the section)
  local f="$1" tmp; tmp="$(mktemp)"
  touch "$f"
  awk -v s="$2" -v k="$3" -v v="$4" '
    function flush() { if (cur==s && !done) { print k " = " v; done=1 } }
    /^[[:space:]]*\[.*\][[:space:]]*$/ { flush(); cur=$0; gsub(/^[[:space:]]*\[|\][[:space:]]*$/, "", cur); print; next }
    cur==s && match($0, "^[[:space:]]*" k "[[:space:]]*=") { if (!done) { print k " = " v; done=1 }; next }
    { print }
    END { flush(); if (!done) { print ""; print "[" s "]"; print ""; print k " = " v } }
  ' "$f" > "$tmp" && cat "$tmp" > "$f" && rm -f "$tmp"
}

c 36 "=== Pummel Party Mods: Installation / Update ==="
echo

# 1. game folder
GAME="$(find_game || true)"
[ -n "$GAME" ] || c 33 "Pummel Party wurde nicht automatisch gefunden."
while [ -z "$GAME" ] || [ ! -f "$GAME/PummelParty.exe" ]; do
  [ -n "$GAME" ] && c 33 "PummelParty.exe nicht gefunden in: $GAME"
  say "Steam > Rechtsklick auf Pummel Party > Verwalten > Lokale Dateien durchsuchen, dann den Pfad kopieren."
  read -r -p "Spielordner (der Ordner mit PummelParty.exe): " GAME </dev/tty
  GAME="${GAME%\"}"; GAME="${GAME#\"}"; GAME="${GAME%/PummelParty.exe}"
done
say "Spielordner: $GAME"
echo

# 2. choose mods (all preselected)
N=${#MODS[@]}
CHOSEN=(); for ((i=0; i<N; i++)); do CHOSEN+=(1); done
parse_numbers() {  # prints indexes, or returns 1
  local t="${1,,}" p out=()
  t="$(echo "$t" | xargs)"
  case "$t" in a|alle|all) seq 0 $((N-1)); return 0;; k|keine|none) return 0;; esac
  for p in $(echo "$t" | tr ',;' '  '); do
    [[ "$p" =~ ^[0-9]+$ ]] && [ "$p" -ge 1 ] && [ "$p" -le "$N" ] || return 1
    out+=($((p-1)))
  done
  printf '%s\n' "${out[@]}"
}
while true; do
  c 36 "Welche Mods sollen installiert bzw. aktualisiert werden?"
  for ((i=0; i<N; i++)); do
    m="${MODS[$i]}"; mark="[ ]"; [ "${CHOSEN[$i]}" = 1 ] && mark="[x]"
    have=""; [ -d "$GAME/BepInEx/plugins/$(field "$m" 2)" ] && have="  (schon installiert)"
    say "  $mark $((i+1)). $(field "$m" 1)$have"
    say "          $(field "$m" 5)"
    say "          $(field "$m" 6)"
  done
  echo
  if [ -n "${PM_SELECT:-}" ]; then
    sel="$(parse_numbers "$PM_SELECT")" || fail "Ungueltige Testauswahl: $PM_SELECT"
    for ((i=0; i<N; i++)); do CHOSEN[$i]=0; done
    for i in $sel; do CHOSEN[$i]=1; done
    break
  fi
  read -r -p "Enter = so installieren. Oder Nummern zum An-/Abwaehlen eingeben (z. B. 2 4): " a </dev/tty
  [ -z "$(echo "$a" | xargs)" ] && break
  if ! sel="$(parse_numbers "$a")"; then c 33 "Bitte Nummern von 1 bis $N eingeben."; echo; continue; fi
  case "$(echo "${a,,}" | xargs)" in
    a|alle|all|k|keine|none) for ((i=0; i<N; i++)); do CHOSEN[$i]=0; done; for i in $sel; do CHOSEN[$i]=1; done;;
    *) for i in $sel; do CHOSEN[$i]=$((1 - CHOSEN[$i])); done;;
  esac
  echo
done
any=0; for ((i=0; i<N; i++)); do [ "${CHOSEN[$i]}" = 1 ] && any=1; done
[ "$any" = 1 ] || { say "Nichts ausgewaehlt, nichts geaendert."; exit 0; }

wait_game_closed

# 3. install
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
DONE=(); MISSING=()
for ((i=0; i<N; i++)); do
  [ "${CHOSEN[$i]}" = 1 ] || continue
  m="${MODS[$i]}"; id="$(field "$m" 0)"; name="$(field "$m" 1)"; folder="$(field "$m" 2)"
  echo
  pkg=""; ver=""
  if lp="$(local_package "$(field "$m" 4)")" && [ -n "$lp" ]; then
    pkg="${lp%|*}"; ver="${lp#*|}"; say "$name $ver aus dem Paket neben dem Installer"
  else
    load_releases
    ra="$(release_asset "$(field "$m" 3)" "$(field "$m" 4)")"
    if [ -n "$ra" ]; then
      IFS='|' read -r url sum ver size <<<"$ra"
      say "Lade $name $ver ($(( size / 1048576 )) MB) ..."
      zip="$TMP/$id.zip"
      curl -fsSL -A PummelMods-Installer -o "$zip" "$url" || fail "Download fehlgeschlagen. Noch einmal starten."
      [ "$(sha256sum "$zip" | cut -d' ' -f1)" = "${sum,,}" ] || fail "Download von $name beschaedigt (Pruefsumme stimmt nicht)."
      mkdir -p "$TMP/$id-x"; unzip -q -o "$zip" -d "$TMP/$id-x" || fail "Paket konnte nicht entpackt werden."
      for d in "$TMP/$id-x"/*/; do [ -d "$d/Into-the-game-folder" ] && { pkg="${d%/}"; break; }; done
      [ -n "$pkg" ] || fail "Paket von $name hat nicht den erwarteten Aufbau."
    fi
  fi
  if [ -z "$pkg" ]; then
    c 33 "$name: keine Version gefunden (weder im Paket noch auf GitHub). Uebersprungen."
    MISSING+=("$name"); continue
  fi
  wait_game_closed
  cp -rf "$pkg/Into-the-game-folder/." "$GAME/" || fail "Kopieren fehlgeschlagen. Spiel beenden und noch einmal starten."
  [ -f "$GAME/BepInEx/plugins/$folder/$folder.dll" ] || fail "Nach dem Kopieren fehlt BepInEx/plugins/$folder/$folder.dll."
  # Minigame Skip is part of Host Tools since 0.4.0: remove the old separate mod (Host Tools takes over its settings)
  if [ "$id" = host-tools ] && [ -d "$GAME/BepInEx/plugins/MinigameSkip" ]; then
    rm -rf "$GAME/BepInEx/plugins/MinigameSkip"; echo "Alte Einzel-Mod Minigame Skip entfernt (jetzt in Host-Tools)."
  fi
  if [ "$id" = avatar-skins ]; then
    rm -rf "$GAME/BepInEx/AvatarSkins-update"
    if [ -d "$pkg/Converter" ]; then
      mkdir -p "$GAME/AvatarSkins-Converter"; rm -rf "$GAME/AvatarSkins-Converter/tools"
      cp -rf "$pkg/Converter/." "$GAME/AvatarSkins-Converter/"
    fi
    for f in ANLEITUNG.txt INSTRUCTIONS.txt; do [ -f "$pkg/$f" ] && cp -f "$pkg/$f" "$GAME/AvatarSkins-$f"; done
  fi
  c 32 "Installiert: $name $ver"
  DONE+=("$id")
done

has() { local x; for x in "${DONE[@]}"; do [ "$x" = "$1" ] && return 0; done; return 1; }

# 4. Avatar Skins: group server from the invite code
if has avatar-skins; then
  CFG="$GAME/BepInEx/config/avatarskins.pummelparty.cfg"
  mkdir -p "$GAME/BepInEx/config"
  echo
  if [ -n "$(cfg_get "$CFG" Sync SourceUrl)" ] && [ -n "$(cfg_get "$CFG" Sync SourceToken)" ]; then
    say "Avatar Skins: Gruppenserver ist schon eingerichtet: $(cfg_get "$CFG" Sync SourceUrl)"
    prompt="Neuen Einladungscode einfuegen oder Enter zum Behalten: "
  else
    say "Avatar Skins: Mit dem Einladungscode (von dem, der den Server betreibt) laden Avatare viel schneller."
    prompt="Einladungscode einfuegen oder Enter zum Ueberspringen: "
  fi
  while true; do
    if [ -n "${PM_INVITE:-}" ]; then code="${PM_INVITE#-}"; else read -r -p "$prompt" code </dev/tty; fi
    [ -z "$(echo "$code" | xargs)" ] && { say "Gruppenserver unveraendert."; break; }
    inv="$(decode_invite "$code")"
    if [ -n "$inv" ]; then
      cfg_set "$CFG" Sync SourceUrl "${inv%%|*}"
      cfg_set "$CFG" Sync SourceToken "${inv#*|}"
      c 32 "Gruppenserver eingetragen: ${inv%%|*}"; break
    fi
    c 33 "Das ist kein gueltiger Einladungscode (er beginnt mit AVS1-)."
    [ -n "${PM_INVITE:-}" ] && exit 1
  done
fi

echo
if [ ${#DONE[@]} -gt 0 ]; then
  c 36 "Fertig: ${DONE[*]}"
  has mod-menue && say "Im Spiel oeffnet F4 das Mod-Menue mit allen Einstellungen."
  has host-tools && c 33 "Freedom to roam funktioniert nur, wenn alle Mitspieler Host-Tools installiert haben."
  # BepInEx needs this Steam launch option under Proton
  if ! grep -rqs 'winhttp=n,b' "$HOME"/.steam/steam/userdata/*/config/localconfig.vdf "$HOME"/.local/share/Steam/userdata/*/config/localconfig.vdf 2>/dev/null; then
    echo
    c 33 "Wichtig unter Linux: In Steam bei Pummel Party > Eigenschaften > Startoptionen eintragen:"
    say  '    WINEDLLOVERRIDES="winhttp=n,b" %command%'
  fi
fi
if [ ${#MISSING[@]} -gt 0 ]; then c 33 "Nicht installiert: ${MISSING[*]}"; exit 2; fi
