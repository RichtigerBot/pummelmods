<# : batch portion (Avatar Skins uninstaller for Windows, double-click to run)
@echo off
setlocal
title Avatar Skins - Deinstallation
set "AVS_SELF=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ([IO.File]::ReadAllText($env:AVS_SELF))"
echo.
pause
exit /b
#>
# ---------------------------------------------------------------------------------------------------------------
# PowerShell part (Windows PowerShell 5.1). Removes the mod, its converter, config, cache and update/perf folders.
# Asks before deleting your own avatar files, and removes BepInEx only if no other mod uses it.
# Test hooks: AVS_GAME_DIR (game folder), AVS_DELETE_AVATARS (j/n), AVS_REMOVE_BEPINEX (j/n).
# ---------------------------------------------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'
$CfgName = 'avatarskins.pummelparty.cfg'

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }
function Fail($text) { Say ''; Say "FEHLER: $text" 'Red'; exit 1 }
# Path below the game folder; 'a\b' works on Windows and (for tests) on Linux.
function P([string]$rel) { $p = $game; foreach ($s in $rel.Split('\')) { $p = [IO.Path]::Combine($p, $s) }; return $p }

function Find-Game {
    if ($env:AVS_GAME_DIR) { return $env:AVS_GAME_DIR }
    $roots = @()
    foreach ($k in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        $p = Get-ItemProperty -Path $k -ErrorAction SilentlyContinue
        if ($p -and $p.SteamPath) { $roots += ($p.SteamPath -replace '/', '\') }
        if ($p -and $p.InstallPath) { $roots += $p.InstallPath }
    }
    $libs = @()
    foreach ($r in ($roots | Select-Object -Unique)) {
        $libs += $r
        $vdf = Join-Path $r 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            $text = [IO.File]::ReadAllText($vdf, [Text.Encoding]::UTF8)
            foreach ($m in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
                $libs += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $g = Join-Path $l 'steamapps\common\Pummel Party'
        if (Test-Path -LiteralPath (Join-Path $g 'PummelParty.exe')) { return $g }
    }
    return $null
}

# Yes/no question; $hook is the test answer, $default is used for Enter.
function Ask([string]$question, [bool]$default, [string]$hook) {
    $hint = if ($default) { '[J/n]' } else { '[j/N]' }
    while ($true) {
        $a = if ($hook) { $hook } else { Read-Host "$question $hint" }
        $a = "$a".Trim().ToLowerInvariant()
        if (-not $a) { return $default }
        if ($a -in 'j', 'ja', 'y', 'yes') { return $true }
        if ($a -in 'n', 'nein', 'no') { return $false }
        if ($hook) { Fail "Ungueltige Testantwort: $hook" }
        Say 'Bitte j oder n eingeben.' 'Yellow'
    }
}

function Remove-IfThere([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return }
    try { Remove-Item -LiteralPath $path -Recurse -Force }
    catch { Fail "Konnte nicht loeschen: $path ($($_.Exception.Message)). Spiel beenden und noch einmal starten." }
    Say "  entfernt: $path"
}

# Entries in a folder other than the given names (other mods' plugins or patchers).
function Others([string]$dir, [string[]]$own) {
    if (-not (Test-Path -LiteralPath $dir)) { return @() }
    return @(Get-ChildItem -LiteralPath $dir -Force | Where-Object { $own -notcontains $_.Name } | ForEach-Object { $_.Name })
}

Say '=== Avatar Skins (Pummel Party): Deinstallation ===' 'Cyan'
Say ''

# 1. game folder
$game = Find-Game
if (-not $game) { Say 'Pummel Party wurde nicht automatisch gefunden.' 'Yellow' }
while (-not $game -or -not (Test-Path -LiteralPath (Join-Path $game 'PummelParty.exe'))) {
    if ($game) { Say "PummelParty.exe nicht gefunden in: $game" 'Yellow' }
    Say 'Steam > Rechtsklick auf Pummel Party > Verwalten > Lokale Dateien durchsuchen, dann den Pfad oben kopieren.'
    $game = (Read-Host 'Spielordner (der Ordner mit PummelParty.exe)').Trim('"', ' ')
    if ($game -like '*.exe') { $game = Split-Path -Parent $game }
}
$game = (Resolve-Path -LiteralPath $game).Path
Say "Spielordner: $game"

if (-not (Test-Path -LiteralPath (P 'BepInEx\plugins\AvatarSkins')) -and -not (Test-Path -LiteralPath (P 'AvatarSkins-Converter'))) {
    Say 'Avatar Skins ist hier nicht installiert. Es werden nur Reste gesucht.' 'Yellow'
}

# 2. game must be closed (the mod files are in use while it runs)
while (Get-Process -Name 'PummelParty' -ErrorAction SilentlyContinue) {
    Read-Host 'Pummel Party laeuft noch. Bitte das Spiel beenden und dann Enter druecken' | Out-Null
}

# 3. questions first, then delete
$avatars = P 'BepInEx\data\avatar-skins'
$own = @()
if (Test-Path -LiteralPath $avatars) {
    $own = @(Get-ChildItem -LiteralPath $avatars -Force | Where-Object { $_.Name -ne 'cache' -and $_.Name -ne 'PUT-VRM-FILES-HERE.txt' })
}
$deleteAvatars = $false
Say ''
if ($own.Count -gt 0) {
    Say "Im Avatar-Ordner liegen $($own.Count) eigene Dateien (z. B. $($own[0].Name)):"
    Say "  $avatars"
    $deleteAvatars = Ask 'Eigene Avatar-Dateien auch loeschen? Bei Nein bleiben sie dort liegen' $false $env:AVS_DELETE_AVATARS
}

$plugins = Others (P 'BepInEx\plugins') @('AvatarSkins')
$patchers = Others (P 'BepInEx\patchers') @('AvatarSkins')
$hasBepInEx = (Test-Path -LiteralPath (P 'winhttp.dll')) -or (Test-Path -LiteralPath (P 'BepInEx\core'))
$removeBepInEx = $false
if ($hasBepInEx) {
    if ($plugins.Count + $patchers.Count -gt 0) {
        Say ''
        Say "BepInEx bleibt, weil es noch von anderen Mods genutzt wird: $(($plugins + $patchers) -join ', ')"
    } else {
        Say ''
        Say 'BepInEx (der Mod-Lader) wird von keiner anderen Mod mehr genutzt.'
        $removeBepInEx = Ask 'BepInEx auch entfernen?' $true $env:AVS_REMOVE_BEPINEX
    }
}

# 4. the mod and everything it created
Say ''
Say 'Entferne Avatar Skins ...'
foreach ($rel in 'BepInEx\plugins\AvatarSkins', 'BepInEx\patchers\AvatarSkins', 'BepInEx\AvatarSkins-update', 'BepInEx\AvatarSkins-perf',
                 "BepInEx\config\$CfgName", 'BepInEx\data\avatar-skins\cache', 'BepInEx\data\avatar-skins\PUT-VRM-FILES-HERE.txt',
                 'AvatarSkins-Converter', 'AvatarSkins-ANLEITUNG.txt', 'AvatarSkins-INSTRUCTIONS.txt') {
    Remove-IfThere (P $rel)
}
if ($deleteAvatars) { Remove-IfThere $avatars }
elseif ((Test-Path -LiteralPath $avatars) -and -not (Get-ChildItem -LiteralPath $avatars -Force)) { Remove-IfThere $avatars }
$data = P 'BepInEx\data'
if ((Test-Path -LiteralPath $data) -and -not (Get-ChildItem -LiteralPath $data -Force)) { Remove-IfThere $data }

# 5. BepInEx: loader files in the game folder and the BepInEx folder (kept avatars stay in BepInEx\data\avatar-skins)
if ($removeBepInEx) {
    Say 'Entferne BepInEx ...'
    foreach ($rel in 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt') { Remove-IfThere (P $rel) }
    $bep = P 'BepInEx'
    if (Test-Path -LiteralPath $bep) {
        foreach ($e in Get-ChildItem -LiteralPath $bep -Force) {
            if ($e.Name -eq 'data' -and (Test-Path -LiteralPath $avatars)) { continue }
            Remove-IfThere $e.FullName
        }
        if (-not (Get-ChildItem -LiteralPath $bep -Force)) { Remove-IfThere $bep }
    }
}

Say ''
Say 'Fertig. Avatar Skins ist entfernt.' 'Green'
if (Test-Path -LiteralPath $avatars) { Say "Deine Avatar-Dateien liegen weiter in: $avatars" }
if ($removeBepInEx) { Say 'Pummel Party startet jetzt wieder ohne Mods.' }
Say 'Neu installieren: AvatarSkins-Installieren.bat starten.'
