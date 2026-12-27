<# : batch portion (Avatar Skins installer / updater for Windows, double-click to run)
@echo off
setlocal
title Avatar Skins - Installation
set "AVS_SELF=%~f0"
set "AVS_HERE=%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ([IO.File]::ReadAllText($env:AVS_SELF))"
echo.
pause
exit /b
#>
# ---------------------------------------------------------------------------------------------------------------
# PowerShell part (Windows PowerShell 5.1). Installs or updates the mod, BepInEx and the converter, and writes the
# group server from an invite code into the config. Never touches avatars or other settings.
# Test hooks: AVS_GAME_DIR (game folder), AVS_INVITE (invite code), AVS_ZIP (local release zip).
# ---------------------------------------------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch {}

$Repo = 'RichtigerBot/pummelmods'
$TagPrefix = 'avatar-skins-v'
$AssetPrefix = 'AvatarSkins-PummelParty-'
$CfgName = 'avatarskins.pummelparty.cfg'

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }
function Fail($text) { Say ''; Say "FEHLER: $text" 'Red'; exit 1 }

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

function Decode-Invite([string]$code) {
    if (-not $code) { return $null }
    $s = ($code -replace '[\s"''`]', '')
    if (-not $s.StartsWith('AVS1-', [StringComparison]::OrdinalIgnoreCase)) { return $null }
    $s = $s.Substring(5).Replace('-', '+').Replace('_', '/')
    $s += '=' * ((4 - $s.Length % 4) % 4)
    try { $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($s)) } catch { return $null }
    $nl = $text.IndexOf("`n")
    if ($nl -le 0) { return $null }
    $url = $text.Substring(0, $nl).Trim().TrimEnd('/')
    $token = $text.Substring($nl + 1).Trim()
    $u = $null
    if (-not [Uri]::TryCreate($url, [UriKind]::Absolute, [ref]$u) -or ($u.Scheme -ne 'http' -and $u.Scheme -ne 'https')) { return $null }
    if (-not $token -or $token.Contains("`n") -or $token.Contains('\') -or $token.Contains('"') -or $url.Contains('"')) { return $null }
    return @{ Url = $url; Token = $token }
}

function Get-CfgValue([string[]]$lines, [string]$section, [string]$key) {
    $cur = ''
    foreach ($l in $lines) {
        if ($l -match '^\s*\[(.+)\]\s*$') { $cur = $Matches[1]; continue }
        if ($cur -eq $section -and $l -match ('^\s*' + [regex]::Escape($key) + '\s*=\s*(.*)$')) { return $Matches[1].Trim() }
    }
    return ''
}

function Set-CfgValue([System.Collections.Generic.List[string]]$lines, [string]$section, [string]$key, [string]$value) {
    $cur = ''; $sectionEnd = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*\[(.+)\]\s*$') {
            if ($cur -eq $section) { $sectionEnd = $i }
            $cur = $Matches[1]
            if ($cur -eq $section) { $sectionEnd = $lines.Count }
            continue
        }
        if ($cur -eq $section -and $lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) {
            $lines[$i] = "$key = $value"; return
        }
    }
    if ($sectionEnd -lt 0) {
        if ($lines.Count -gt 0 -and $lines[$lines.Count - 1].Trim() -ne '') { $lines.Add('') }
        $lines.Add("[$section]"); $lines.Add(''); $lines.Add("$key = $value")
    } else {
        $at = $sectionEnd
        while ($at -gt 0 -and $lines[$at - 1].Trim() -eq '') { $at-- }
        $lines.Insert($at, "$key = $value")
    }
}

Say '=== Avatar Skins (Pummel Party): Installation / Update ===' 'Cyan'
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

# 2. game must be closed (the mod files are in use while it runs)
function Wait-GameClosed {
    while (Get-Process -Name 'PummelParty' -ErrorAction SilentlyContinue) {
        Read-Host 'Pummel Party laeuft noch. Bitte das Spiel beenden und dann Enter druecken' | Out-Null
    }
}
Wait-GameClosed

# 3. release: local package next to this file, a given zip, or the newest one from GitHub
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('avatarskins-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $pkg = $null
    $local = $false
    $here = $env:AVS_HERE
    if ($here -and (Test-Path -LiteralPath (Join-Path $here 'Into-the-game-folder')) -and (Test-Path -LiteralPath (Join-Path $here 'VERSION.txt'))) {
        $pkg = $here.TrimEnd('\')
        $local = $true
        Say "Installiere aus dem entpackten Paket: $pkg"
    } else {
        $zip = $env:AVS_ZIP
        if (-not $zip) {
            Say 'Suche die neueste Version auf GitHub ...'
            try {
                $rels = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=100" -UseBasicParsing -UserAgent 'AvatarSkins-Installer' -Headers @{ 'Accept' = 'application/vnd.github+json' }
            } catch { Fail "GitHub nicht erreichbar ($($_.Exception.Message)). Internetverbindung pruefen und noch einmal starten." }
            $best = $null; $bestVer = $null
            foreach ($r in $rels) {
                if ($r.draft -or $r.prerelease -or -not $r.tag_name.StartsWith($TagPrefix)) { continue }
                $v = $r.tag_name.Substring($TagPrefix.Length)
                $parsed = $null
                if (-not [Version]::TryParse($v, [ref]$parsed)) { continue }
                $a = $r.assets | Where-Object { $_.name -eq "$AssetPrefix$v.zip" } | Select-Object -First 1
                if (-not $a -or -not $a.digest -or -not $a.digest.StartsWith('sha256:')) { continue }
                if (-not $bestVer -or $parsed -gt $bestVer) { $best = $a; $bestVer = $parsed }
            }
            if (-not $best) { Fail 'Keine passende Version auf GitHub gefunden.' }
            Say "Lade Avatar Skins $bestVer ($([math]::Round($best.size / 1MB, 1)) MB) ..."
            $zip = Join-Path $tmp $best.name
            try {
                Invoke-WebRequest -Uri $best.browser_download_url -OutFile $zip -UseBasicParsing -UserAgent 'AvatarSkins-Installer'
            } catch { Fail "Download fehlgeschlagen ($($_.Exception.Message)). Noch einmal starten." }
            $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($hash -ne $best.digest.Substring(7).ToLowerInvariant()) { Fail 'Download beschaedigt (Pruefsumme stimmt nicht). Bitte noch einmal starten.' }
        }
        try { Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $tmp 'x') -Force }
        catch { Fail "Paket konnte nicht entpackt werden ($($_.Exception.Message))." }
        $pkg = (Get-ChildItem -LiteralPath (Join-Path $tmp 'x') -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Into-the-game-folder') } | Select-Object -First 1).FullName
        if (-not $pkg) { Fail 'Das Paket hat nicht den erwarteten Aufbau (Into-the-game-folder fehlt).' }
    }
    $version = ''
    $vf = Join-Path $pkg 'VERSION.txt'
    if (Test-Path -LiteralPath $vf) { $version = (Get-Content -LiteralPath $vf -TotalCount 1).Trim() }

    # 4. copy: mod + BepInEx into the game folder, converter next to it; a pending in-game update is obsolete now
    if ($local) { Say "Version im Paket: $version" }
    Wait-GameClosed
    Say 'Kopiere Dateien ...'
    try {
        Get-ChildItem -LiteralPath (Join-Path $pkg 'Into-the-game-folder') -Force | Copy-Item -Destination $game -Recurse -Force
    } catch {
        Fail "Kopieren fehlgeschlagen ($($_.Exception.Message)). Spiel und Steam-Downloads beenden und noch einmal starten."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $game 'BepInEx\plugins\AvatarSkins\AvatarSkins.dll'))) {
        Fail 'Nach dem Kopieren fehlt BepInEx\plugins\AvatarSkins\AvatarSkins.dll im Spielordner.'
    }
    $staging = Join-Path $game 'BepInEx\AvatarSkins-update'
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    $conv = Join-Path $pkg 'Converter'
    if (Test-Path -LiteralPath $conv) {
        $convDst = Join-Path $game 'AvatarSkins-Converter'
        New-Item -ItemType Directory -Path $convDst -Force | Out-Null
        $oldTools = Join-Path $convDst 'tools'
        if (Test-Path -LiteralPath $oldTools) { Remove-Item -LiteralPath $oldTools -Recurse -Force -ErrorAction SilentlyContinue }
        Get-ChildItem -LiteralPath $conv -Force | Copy-Item -Destination $convDst -Recurse -Force
    }
    foreach ($f in 'ANLEITUNG.txt', 'INSTRUCTIONS.txt') {
        $p = Join-Path $pkg $f
        if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $game "AvatarSkins-$f") -Force }
    }
    Say "Installiert: $version" 'Green'
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

# 5. group server from the invite code
$cfgDir = Join-Path $game 'BepInEx\config'
$cfg = Join-Path $cfgDir $CfgName
New-Item -ItemType Directory -Path $cfgDir -Force | Out-Null
$lines = New-Object 'System.Collections.Generic.List[string]'
if (Test-Path -LiteralPath $cfg) { foreach ($l in [IO.File]::ReadAllLines($cfg)) { $lines.Add($l) } }
$haveUrl = Get-CfgValue $lines 'Sync' 'SourceUrl'
$haveToken = Get-CfgValue $lines 'Sync' 'SourceToken'
Say ''
if ($haveUrl -and $haveToken) {
    Say "Gruppenserver ist schon eingerichtet: $haveUrl"
    $prompt = 'Neuen Einladungscode einfuegen (Rechtsklick) oder Enter zum Behalten'
} else {
    Say 'Mit dem Einladungscode (von dem, der den Server betreibt) laden Avatare viel schneller.'
    $prompt = 'Einladungscode einfuegen (Rechtsklick) oder Enter zum Ueberspringen'
}
while ($true) {
    $code = if ($env:AVS_INVITE) { $env:AVS_INVITE } else { Read-Host $prompt }
    if (-not $code -or -not $code.Trim()) { Say 'Gruppenserver unveraendert.'; break }
    $inv = Decode-Invite $code
    if ($inv) {
        Set-CfgValue $lines 'Sync' 'SourceUrl' $inv.Url
        Set-CfgValue $lines 'Sync' 'SourceToken' $inv.Token
        [IO.File]::WriteAllLines($cfg, $lines.ToArray(), (New-Object Text.UTF8Encoding $false))
        Say "Gruppenserver eingetragen: $($inv.Url)" 'Green'
        break
    }
    Say 'Das ist kein gueltiger Einladungscode (er beginnt mit AVS1-).' 'Yellow'
    if ($env:AVS_INVITE) { exit 1 }
}

Say ''
Say 'Fertig. Pummel Party starten: Avatar Skins ist aktiv. F4 zeigt den Status.' 'Cyan'
Say 'Updates meldet die Mod kuenftig selbst beim Spielstart.'
