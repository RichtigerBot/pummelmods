#!/bin/sh
# Avatar Skins - Converter (window). Needs Python 3 with tkinter and Blender.
cd "$(dirname "$0")" && exec python3 tools/convert.py "$@"
