#!/usr/bin/env bash
# Builds the package for other players: dist/AvatarSkins-PummelParty-<version>.zip
# BepInEx is taken from an existing BepInEx 5 installation (default: your own game folder).
# Never contains avatar models (licensed content), logs or configs.
#   package/make-package.sh [BepInEx source folder]
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SRC="${1:-$HOME/.local/share/Steam/steamapps/common/Pummel Party}"
TPL="$ROOT/package/templates"
PROJ="$ROOT/src/AvatarSkins"
SHADERS="$ROOT/out/avatarskins.shaders"

VER="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJ/AvatarSkins.csproj" | head -1)"
[ -n "$VER" ] || { echo "Version not found" >&2; exit 1; }
[ -s "$SHADERS" ] || { echo "Shader bundle missing: run tools/build_shaders.sh" >&2; exit 1; }
for f in winhttp.dll doorstop_config.ini .doorstop_version changelog.txt BepInEx/core/BepInEx.dll BepInEx/core/BepInEx.Preloader.dll; do
  [ -e "$SRC/$f" ] || { echo "BepInEx file missing in '$SRC': $f" >&2; exit 1; }
done

OUT="$(mktemp -d)"; trap 'rm -rf "$OUT"' EXIT
dotnet build "$PROJ" -c Release -o "$OUT/build" -nologo -v q >/dev/null

NAME="AvatarSkins-PummelParty-$VER"
G="$OUT/$NAME/Into-the-game-folder"
mkdir -p "$G/BepInEx/core" "$G/BepInEx/plugins/AvatarSkins" "$G/BepInEx/data/avatar-skins"
cp "$SRC"/{winhttp.dll,doorstop_config.ini,.doorstop_version,changelog.txt} "$G/"
cp "$SRC"/BepInEx/core/* "$G/BepInEx/core/"
cp "$OUT/build/AvatarSkins.dll" "$SHADERS" "$G/BepInEx/plugins/AvatarSkins/"

crlf() { sed 's/\r$//; s/$/\r/' "$1" > "$2"; }
# Converter (platform independent, Python): only the tools, no hand-written configs/tests
K="$OUT/$NAME/Converter"
mkdir -p "$K/tools"
for f in convert.py converter_gui.py projects.py project_config.py avatar_spec.py blender_export.py fbx_reader.py \
         toon_params.py unity_assets.py unity_library.py vrm_patch.py i18n.py viewer.py; do cp "$ROOT/tools/$f" "$K/tools/"; done
cp -r "$ROOT/tools/viewer" "$K/tools/viewer"  # 3D preview page with three.js (MIT)
crlf "$TPL/converter/Start-Converter.bat" "$K/Start-Converter.bat"
crlf "$TPL/converter/CONVERTER.txt" "$K/CONVERTER.txt"
crlf "$TPL/converter/KONVERTER.txt" "$K/KONVERTER.txt"
cp "$TPL/converter/start-converter.sh" "$TPL/converter/Start-Converter.command" "$K/"
chmod +x "$K/start-converter.sh" "$K/Start-Converter.command"
for f in INSTRUCTIONS.txt ANLEITUNG.txt LICENSES.txt; do crlf "$TPL/$f" "$OUT/$NAME/$f"; done
crlf "$ROOT/LICENSE" "$OUT/$NAME/LICENSE.txt"
printf 'Put your .vrm files here. / Hier eigene .vrm-Dateien ablegen.\r\n' > "$G/BepInEx/data/avatar-skins/PUT-VRM-FILES-HERE.txt"
BEP="$(strings -el "$SRC/BepInEx/core/BepInEx.dll" | grep -m1 -E '^5\.[0-9]+\.[0-9]+' || echo unknown)"
[ "${BEP%%.*}" = 5 ] || { echo "Expected BepInEx 5, found: $BEP" >&2; exit 1; }
printf 'Avatar Skins (Pummel Party) %s\r\nBepInEx %s (Doorstop %s)\r\n' "$VER" "$BEP" "$(tr -d '\r\n' < "$SRC/.doorstop_version")" > "$OUT/$NAME/VERSION.txt"

# Checks: no avatars, no logs/configs/foreign plugins
if find "$OUT/$NAME" \( -iname '*.vrm' -o -iname '*.glb' -o -iname '*.fbx' -o -name '*.log' -o -name '*.cfg' -o -name '*.json' \) | grep -q .; then
  echo "Unexpected files (avatar/log/config) in the package" >&2; exit 1; fi
[ "$(ls "$G/BepInEx/plugins")" = "AvatarSkins" ] || { echo "Foreign plugins in the package" >&2; exit 1; }

mkdir -p "$ROOT/dist"
rm -f "$ROOT/dist/$NAME.zip"
(cd "$OUT" && zip -qr -X "$ROOT/dist/$NAME.zip" "$NAME")
echo "$ROOT/dist/$NAME.zip"
