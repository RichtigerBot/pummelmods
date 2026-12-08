@echo off
rem Avatar Skins - Converter (window). Needs Python 3 (python.org) and Blender (blender.org).
cd /d "%~dp0"
where py >nul 2>nul && (py -3 tools\convert.py %* & goto :end)
where python >nul 2>nul && (python tools\convert.py %* & goto :end)
echo Python 3 not found. Please install it from https://www.python.org (tick "Add python.exe to PATH").
echo Python 3 nicht gefunden. Bitte von https://www.python.org installieren ("Add python.exe to PATH" anhaken).
:end
if errorlevel 1 pause
