#!/usr/bin/env bash
# Builds the bundle with all mods and the installers:
#   dist/PummelMods-<date>.zip   (unpack, double-click PummelMods-Installieren.bat / run pummelmods-installieren.sh)
#   dist/<Mod>-PummelParty-<version>.zip  one package per mod, same layout as a GitHub release asset
# BepInEx is taken from an existing BepInEx 5 installation (default: your own game folder).
# Never contains avatar models, logs or configs.
#   installer/make-bundle.sh [BepInEx source folder]
#   PM_AVS_ZIP=../avatar-skins/dist/AvatarSkins-PummelParty-<v>.zip installer/make-bundle.sh   (use a built package)
set -euo pipefail

HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"
GT="$(cd "$REPO/.." && pwd)"          # folder that holds the mod repositories
SRC="${1:-$HOME/.local/share/Steam/steamapps/common/Pummel Party}"
DIST="$REPO/dist"

for f in winhttp.dll doorstop_config.ini .doorstop_version changelog.txt BepInEx/core/BepInEx.dll BepInEx/core/BepInEx.Preloader.dll; do
  [ -e "$SRC/$f" ] || { echo "BepInEx file missing in '$SRC': $f" >&2; exit 1; }
done
BEP="$(strings -el "$SRC/BepInEx/core/BepInEx.dll" | grep -m1 -E '^5\.[0-9]+\.[0-9]+' || echo unknown)"
[ "${BEP%%.*}" = 5 ] || { echo "Expected BepInEx 5, found: $BEP" >&2; exit 1; }
DOORSTOP="$(tr -d '\r\n' < "$SRC/.doorstop_version")"

OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
crlf() { sed 's/\r$//; s/$/\r/' "$1" > "$2"; }
version_of() { sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$1" | head -1; }

DATE="$(date +%Y-%m-%d)"
BUNDLE="PummelMods-$DATE"
B="$OUT/$BUNDLE"
mkdir -p "$B" "$DIST"

# Small mods: one DLL each. Name in VERSION.txt | repo folder | project | plugin folder/DLL name
while IFS='|' read -r title repo proj folder; do
  csproj="$GT/$repo/src/$proj/$proj.csproj"
  ver="$(version_of "$csproj")"
  [ -n "$ver" ] || { echo "Version not found: $csproj" >&2; exit 1; }
  dotnet build "$csproj" -c Release -o "$OUT/build-$proj" -nologo -v q >/dev/null
  name="$folder-PummelParty-$ver"
  P="$OUT/pkg/$name"; G="$P/Into-the-game-folder"
  mkdir -p "$G/BepInEx/core" "$G/BepInEx/plugins/$folder"
  cp "$SRC"/{winhttp.dll,doorstop_config.ini,.doorstop_version,changelog.txt} "$G/"
  cp "$SRC"/BepInEx/core/* "$G/BepInEx/core/"
  cp "$OUT/build-$proj/$folder.dll" "$G/BepInEx/plugins/$folder/"
  printf '%s (Pummel Party) %s\r\nBepInEx %s (Doorstop %s)\r\n' "$title" "$ver" "$BEP" "$DOORSTOP" > "$P/VERSION.txt"
  [ -f "$GT/$repo/LICENSE" ] && crlf "$GT/$repo/LICENSE" "$P/LICENSE.txt"
  rm -f "$DIST/$name.zip"
  (cd "$OUT/pkg" && zip -qr -X "$DIST/$name.zip" "$name")
  cp -r "$P" "$B/"
  echo "  $name"
done <<'EOF'
Mod Menu|mod-menue|ModMenue|ModMenue
Host Tools|host-tools|HostTools|HostTools
EOF

# Avatar Skins: its own package script (converter, shaders, updater ...)
# PM_AVS_ZIP=<zip> takes an already built package instead (e.g. while its package script is being worked on)
AVS_ZIP="${PM_AVS_ZIP:-$("$GT/avatar-skins/package/make-package.sh" "$SRC" | tail -1)}"
[ -f "$AVS_ZIP" ] || { echo "Avatar Skins package not built" >&2; exit 1; }
cp "$AVS_ZIP" "$DIST/"
(cd "$B" && unzip -q "$AVS_ZIP")
# its own installer/uninstaller are replaced by the shared one here (the uninstaller stays useful)
rm -f "$B"/AvatarSkins-PummelParty-*/AvatarSkins-Installieren.bat
echo "  $(basename "$AVS_ZIP" .zip)"

# Installers and readme
crlf "$HERE/PummelMods-Installieren.bat" "$B/PummelMods-Installieren.bat"
cp "$HERE/pummelmods-installieren.sh" "$B/"; chmod +x "$B/pummelmods-installieren.sh"
crlf "$HERE/LIESMICH.txt" "$B/LIESMICH.txt"
crlf "$HERE/README.txt" "$B/README.txt"
crlf "$HERE/PummelMods-Installieren.bat" "$DIST/PummelMods-Installieren.bat"
cp "$HERE/pummelmods-installieren.sh" "$DIST/"

# Checks: no avatars, logs or configs; every package has the expected layout
if find "$B" \( -iname '*.vrm' -o -iname '*.glb' -o -iname '*.fbx' -o -name '*.log' -o -name '*.cfg' \) | grep -q .; then
  echo "Unexpected files (avatar/log/config) in the bundle" >&2; exit 1; fi
for d in "$B"/*-PummelParty-*/; do
  [ -d "$d/Into-the-game-folder/BepInEx/plugins" ] && [ -f "$d/VERSION.txt" ] || { echo "Bad package: $d" >&2; exit 1; }
done

rm -f "$DIST/$BUNDLE.zip"
(cd "$OUT" && zip -qr -X "$DIST/$BUNDLE.zip" "$BUNDLE")
echo "$DIST/$BUNDLE.zip"
