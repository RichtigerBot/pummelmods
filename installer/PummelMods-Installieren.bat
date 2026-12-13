<# : batch portion (Pummel Party mods: installer / updater for Windows, double-click to run)
@echo off
setlocal
title Pummel Party Mods - Installation
set "PM_SELF=%~f0"
set "PM_HERE=%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ([IO.File]::ReadAllText($env:PM_SELF))"
echo.
pause
exit /b
#>
# ---------------------------------------------------------------------------------------------------------------
# PowerShell part (Windows PowerShell 5.1). Installs or updates the chosen mods and BepInEx. Configs and avatars
# stay untouched. Packages come from the unpacked bundle next to this file, or else as the newest release from
# GitHub (checked by sha256). Running it again = update.
# Test hooks: PM_GAME_DIR (game folder), PM_SELECT (e.g. "1,3" or "alle"), PM_INVITE (invite code, "-" = skip),
#             PM_OFFLINE=1 (never ask GitHub), PM_NO_WAIT=1 (do not wait for the game to close).
# ---------------------------------------------------------------------------------------------------------------
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch {}

$Repo = 'RichtigerBot/pummelmods'
# Id, name, plugin folder, release tag prefix, asset prefix, description (ASCII only: the console of PS 5.1)
$Mods = @(
    @{ Id = 'mod-menue'; Name = 'Mod-Menue'; Folder = 'ModMenue'; Tag = 'mod-menue-v'; Asset = 'ModMenue-PummelParty-'
       Text = @('Ein Menue fuer alle Mods: F4 (Controller: Select/Back halten).', 'Empfohlen, sobald du mehr als eine Mod nutzt.') },
    @{ Id = 'host-tools'; Name = 'Host-Tools (mit Freedom to roam und Minigame Skip)'; Folder = 'HostTools'; Tag = 'host-tools-v'; Asset = 'HostTools-PummelParty-'
       Text = @('Enthaelt Freedom to roam: freie Kamera auf dem Brett, auch wenn ein anderer dran ist.', 'Dafuer braucht JEDER Mitspieler die Mod. Dazu Werkzeuge fuer den Host: Minigame beenden (F3), Spielstand speichern.') },
    @{ Id = 'avatar-skins'; Name = 'Avatar Skins'; Folder = 'AvatarSkins'; Tag = 'avatar-skins-v'; Asset = 'AvatarSkins-PummelParty-'
       Text = @('Spieler erscheinen als eigene VRM-Avatare (nur Optik), geteilt ueber Steam.', 'Mit Konverter fuer VRChat-Avatare.') }
)
$AvsCfg = 'avatarskins.pummelparty.cfg'

function Say($text, $color = 'Gray') { Write-Host $text -ForegroundColor $color }
function Fail($text) { Say ''; Say "FEHLER: $text" 'Red'; exit 1 }
# Path below a folder; 'a\b' works on Windows and (for tests) on Linux.
function Sub([string]$base, [string]$rel) { $p = $base; foreach ($s in $rel.Split('\')) { $p = [IO.Path]::Combine($p, $s) }; return $p }

function Find-Game {
    if ($env:PM_GAME_DIR) { return $env:PM_GAME_DIR }
    $roots = @()
    foreach ($k in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        $p = Get-ItemProperty -Path $k -ErrorAction SilentlyContinue
        if ($p -and $p.SteamPath) { $roots += ($p.SteamPath -replace '/', '\') }
        if ($p -and $p.InstallPath) { $roots += $p.InstallPath }
    }
    $libs = @()
    foreach ($r in ($roots | Select-Object -Unique)) {
        $libs += $r
        $vdf = Sub $r 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            $text = [IO.File]::ReadAllText($vdf, [Text.Encoding]::UTF8)
            foreach ($m in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
                $libs += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $g = Sub $l 'steamapps\common\Pummel Party'
        if (Test-Path -LiteralPath (Join-Path $g 'PummelParty.exe')) { return $g }
    }
    return $null
}

function Wait-GameClosed {
    if ($env:PM_NO_WAIT) { return }
    while (Get-Process -Name 'PummelParty' -ErrorAction SilentlyContinue) {
        Read-Host 'Pummel Party laeuft noch. Bitte das Spiel beenden und dann Enter druecken' | Out-Null
    }
}

# Unpacked package next to this file: folder <Asset><version> with Into-the-game-folder and VERSION.txt
function Find-LocalPackage($mod) {
    $here = $env:PM_HERE
    if (-not $here -or -not (Test-Path -LiteralPath $here)) { return $null }
    $best = $null; $bestVer = $null
    foreach ($d in Get-ChildItem -LiteralPath $here -Directory) {
        if (-not $d.Name.StartsWith($mod.Asset)) { continue }
        if (-not (Test-Path -LiteralPath (Join-Path $d.FullName 'Into-the-game-folder'))) { continue }
        $v = $null
        if (-not [Version]::TryParse($d.Name.Substring($mod.Asset.Length), [ref]$v)) { continue }
        if (-not $bestVer -or $v -gt $bestVer) { $best = $d.FullName; $bestVer = $v }
    }
    if ($best) { return @{ Dir = $best; Version = "$bestVer" } }
    return $null
}

$script:Releases = $null
function Get-Releases {
    if ($env:PM_OFFLINE) { return @() }
    if ($null -eq $script:Releases) {
        Say 'Frage GitHub nach den neuesten Versionen ...'
        try {
            $script:Releases = @(Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=100" -UseBasicParsing -UserAgent 'PummelMods-Installer' -Headers @{ 'Accept' = 'application/vnd.github+json' })
        } catch {
            Say "GitHub nicht erreichbar ($($_.Exception.Message))." 'Yellow'
            $script:Releases = @()
        }
    }
    return $script:Releases
}

# Newest release of a mod from GitHub: download, check sha256, unpack; returns @{ Dir; Version } or $null
function Get-ReleasePackage($mod, [string]$tmp) {
    $best = $null; $bestVer = $null
    foreach ($r in (Get-Releases)) {
        if ($r.draft -or $r.prerelease -or -not $r.tag_name.StartsWith($mod.Tag)) { continue }
        $v = $null
        if (-not [Version]::TryParse($r.tag_name.Substring($mod.Tag.Length), [ref]$v)) { continue }
        $a = $r.assets | Where-Object { $_.name -eq "$($mod.Asset)$($r.tag_name.Substring($mod.Tag.Length)).zip" } | Select-Object -First 1
        if (-not $a -or -not $a.digest -or -not $a.digest.StartsWith('sha256:')) { continue }
        if (-not $bestVer -or $v -gt $bestVer) { $best = $a; $bestVer = $v }
    }
    if (-not $best) { return $null }
    Say "Lade $($mod.Name) $bestVer ($([math]::Round($best.size / 1MB, 1)) MB) ..."
    $zip = Join-Path $tmp $best.name
    try {
        Invoke-WebRequest -Uri $best.browser_download_url -OutFile $zip -UseBasicParsing -UserAgent 'PummelMods-Installer'
    } catch { Fail "Download fehlgeschlagen ($($_.Exception.Message)). Noch einmal starten." }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $best.digest.Substring(7).ToLowerInvariant()) { Fail "Download von $($mod.Name) beschaedigt (Pruefsumme stimmt nicht). Bitte noch einmal starten." }
    $x = Join-Path $tmp ($mod.Id + '-x')
    try { Expand-Archive -LiteralPath $zip -DestinationPath $x -Force }
    catch { Fail "Paket $($best.name) konnte nicht entpackt werden ($($_.Exception.Message))." }
    $dir = (Get-ChildItem -LiteralPath $x -Directory | Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Into-the-game-folder') } | Select-Object -First 1).FullName
    if (-not $dir) { Fail "Paket $($best.name) hat nicht den erwarteten Aufbau (Into-the-game-folder fehlt)." }
    return @{ Dir = $dir; Version = "$bestVer" }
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

# "1,3" / "1 3" / "alle" / "keine" -> list of indexes (0-based), or $null if invalid
function Parse-Numbers([string]$text, [int]$count) {
    $t = "$text".Trim().ToLowerInvariant()
    if ($t -in 'a', 'alle', 'all') { return @(0..($count - 1)) }
    if ($t -in 'k', 'keine', 'none') { return ,@() }
    $result = @()
    foreach ($part in ($t -split '[\s,;]+')) {
        if (-not $part) { continue }
        $n = 0
        if (-not [int]::TryParse($part, [ref]$n) -or $n -lt 1 -or $n -gt $count) { return $null }
        $result += ($n - 1)
    }
    return $result
}

Say '=== Pummel Party Mods: Installation / Update ===' 'Cyan'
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
Say ''

# 2. choose mods: all are preselected; installed ones are marked
$chosen = @()
for ($i = 0; $i -lt $Mods.Count; $i++) { $chosen += $true }
while ($true) {
    Say 'Welche Mods sollen installiert bzw. aktualisiert werden?' 'Cyan'
    for ($i = 0; $i -lt $Mods.Count; $i++) {
        $m = $Mods[$i]
        $mark = if ($chosen[$i]) { '[x]' } else { '[ ]' }
        $have = if (Test-Path -LiteralPath (Sub $game "BepInEx\plugins\$($m.Folder)")) { '  (schon installiert)' } else { '' }
        Say ("  {0} {1}. {2}{3}" -f $mark, ($i + 1), $m.Name, $have) $(if ($chosen[$i]) { 'White' } else { 'DarkGray' })
        foreach ($line in $m.Text) { Say "          $line" }
    }
    Say ''
    if ($env:PM_SELECT) {
        $sel = Parse-Numbers $env:PM_SELECT $Mods.Count
        if ($null -eq $sel) { Fail "Ungueltige Testauswahl: $($env:PM_SELECT)" }
        for ($i = 0; $i -lt $Mods.Count; $i++) { $chosen[$i] = $sel -contains $i }
        break
    }
    $a = Read-Host 'Enter = so installieren. Oder Nummern zum An-/Abwaehlen eingeben (z. B. 2 4)'
    if (-not "$a".Trim()) { break }
    $sel = Parse-Numbers $a $Mods.Count
    if ($null -eq $sel) { Say "Bitte Nummern von 1 bis $($Mods.Count) eingeben." 'Yellow'; Say ''; continue }
    if ("$a".Trim().ToLowerInvariant() -in 'a', 'alle', 'all', 'k', 'keine', 'none') {
        for ($i = 0; $i -lt $Mods.Count; $i++) { $chosen[$i] = $sel -contains $i }
    } else {
        foreach ($i in $sel) { $chosen[$i] = -not $chosen[$i] }
    }
    Say ''
}
$selected = @()
for ($i = 0; $i -lt $Mods.Count; $i++) { if ($chosen[$i]) { $selected += $Mods[$i] } }
if ($selected.Count -eq 0) { Say 'Nichts ausgewaehlt, nichts geaendert.'; exit 0 }

Wait-GameClosed

# 3. install each chosen mod (its package brings BepInEx along)
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('pummelmods-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
$done = @(); $missing = @()
try {
    foreach ($m in $selected) {
        Say ''
        $pkg = Find-LocalPackage $m
        if ($pkg) { Say "$($m.Name) $($pkg.Version) aus dem Paket neben dem Installer" }
        else { $pkg = Get-ReleasePackage $m $tmp }
        if (-not $pkg) {
            Say "$($m.Name): keine Version gefunden (weder im Paket noch auf GitHub). Uebersprungen." 'Yellow'
            $missing += $m.Name
            continue
        }
        Wait-GameClosed
        try {
            Get-ChildItem -LiteralPath (Join-Path $pkg.Dir 'Into-the-game-folder') -Force | Copy-Item -Destination $game -Recurse -Force
        } catch {
            Fail "Kopieren fehlgeschlagen ($($_.Exception.Message)). Spiel und Steam-Downloads beenden und noch einmal starten."
        }
        $dll = Sub $game "BepInEx\plugins\$($m.Folder)\$($m.Folder).dll"
        if (-not (Test-Path -LiteralPath $dll)) { Fail "Nach dem Kopieren fehlt $dll." }
        if ($m.Id -eq 'host-tools') {
            # Minigame Skip is part of Host Tools since 0.4.0: remove the old separate mod (Host Tools takes over its settings)
            $old = Sub $game 'BepInEx\plugins\MinigameSkip'
            if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force; Say 'Alte Einzel-Mod Minigame Skip entfernt (jetzt in Host-Tools).' }
        }

        if ($m.Id -eq 'avatar-skins') {
            # a pending in-game update is obsolete now; converter and instructions go next to the game
            $staging = Sub $game 'BepInEx\AvatarSkins-update'
            if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
            $conv = Join-Path $pkg.Dir 'Converter'
            if (Test-Path -LiteralPath $conv) {
                $convDst = Join-Path $game 'AvatarSkins-Converter'
                New-Item -ItemType Directory -Path $convDst -Force | Out-Null
                $oldTools = Join-Path $convDst 'tools'
                if (Test-Path -LiteralPath $oldTools) { Remove-Item -LiteralPath $oldTools -Recurse -Force -ErrorAction SilentlyContinue }
                Get-ChildItem -LiteralPath $conv -Force | Copy-Item -Destination $convDst -Recurse -Force
            }
            foreach ($f in 'ANLEITUNG.txt', 'INSTRUCTIONS.txt') {
                $p = Join-Path $pkg.Dir $f
                if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $game "AvatarSkins-$f") -Force }
            }
        }
        Say "Installiert: $($m.Name) $($pkg.Version)" 'Green'
        $done += $m
    }
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

# 4. Avatar Skins: group server from the invite code (only if it was chosen)
if ($done | Where-Object { $_.Id -eq 'avatar-skins' }) {
    $cfgDir = Sub $game 'BepInEx\config'
    $cfg = Join-Path $cfgDir $AvsCfg
    New-Item -ItemType Directory -Path $cfgDir -Force | Out-Null
    $lines = New-Object 'System.Collections.Generic.List[string]'
    if (Test-Path -LiteralPath $cfg) { foreach ($l in [IO.File]::ReadAllLines($cfg)) { $lines.Add($l) } }
    $haveUrl = Get-CfgValue $lines 'Sync' 'SourceUrl'
    $haveToken = Get-CfgValue $lines 'Sync' 'SourceToken'
    Say ''
    if ($haveUrl -and $haveToken) {
        Say "Avatar Skins: Gruppenserver ist schon eingerichtet: $haveUrl"
        $prompt = 'Neuen Einladungscode einfuegen (Rechtsklick) oder Enter zum Behalten'
    } else {
        Say 'Avatar Skins: Mit dem Einladungscode (von dem, der den Server betreibt) laden Avatare viel schneller.'
        $prompt = 'Einladungscode einfuegen (Rechtsklick) oder Enter zum Ueberspringen'
    }
    while ($true) {
        $code = if ($env:PM_INVITE) { $env:PM_INVITE.TrimStart('-') } else { Read-Host $prompt }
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
        if ($env:PM_INVITE) { exit 1 }
    }
}

Say ''
if ($done.Count -gt 0) {
    Say ('Fertig: ' + (($done | ForEach-Object { $_.Name }) -join ', ')) 'Cyan'
    if ($done | Where-Object { $_.Id -eq 'mod-menue' }) { Say 'Im Spiel oeffnet F4 das Mod-Menue mit allen Einstellungen.' }
    if ($done | Where-Object { $_.Id -eq 'host-tools' }) { Say 'Freedom to roam funktioniert nur, wenn alle Mitspieler Host-Tools installiert haben.' 'Yellow' }
}
if ($missing.Count -gt 0) { Say ('Nicht installiert: ' + ($missing -join ', ')) 'Yellow'; exit 2 }
