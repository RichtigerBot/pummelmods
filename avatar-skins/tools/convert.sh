#!/usr/bin/env bash
# Keeps old calls working; convert.py does the work (platform independent, opens a window without arguments).
#
#   tools/convert.sh "<unity project>" out/<Name>.vrm [--avatar TEXT] [--name NAME] [--hide Wings ...] [--scale 0.9] [--set Wings=1 ...]
#   tools/convert.sh tools/avatars/<avatar>.json out/<Name>.vrm [max_texture] [decimate]   (old hand-written config)
#   tools/convert.sh "<unity project>" --list
#
# Environment: MAXTEX (1024), DECIMATE (1.0), BLENDER_EXE (empty = search; blender.exe → Wine).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
if [ $# -ge 2 ] && [ -f "$1" ] && [ "${2:-}" != "--list" ]; then
  src="$1"; out="$2"; shift 2
  exec python3 "$here/convert.py" "$src" "$out" --maxtex "${1:-${MAXTEX:-1024}}" --decimate "${2:-${DECIMATE:-1.0}}"
fi
if [ $# -ge 2 ] && [ "$2" = "--list" ]; then exec python3 "$here/convert.py" "$1" --list; fi
exec python3 "$here/convert.py" "$@"
