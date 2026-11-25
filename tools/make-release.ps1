# Prepare les fichiers d'une release GitHub dans dist/ :
#   PlimpMods-<version>.exe (le launcher), QualityOfLife-<version>.dll, MoreGamemodes-<version>.dll, manifest.json
#   (versions + empreintes SHA-256), PlimpMods-Windows/macOS/Linux-<tag>.zip (a partager / installer).
# Le launcher lit https://github.com/germaincasse/Mindnight-Mods/releases/latest/download/manifest.json
# puis telecharge les fichiers de la release indiquee par "tag".
#
# Usage : powershell -File tools/make-release.ps1 [-Tag v7.0]
param(
    [string]$Tag = ("v" + (Get-Date -Format "yyyy.MM.dd-HHmm")),
    # Resume court des nouveautes du mod, affiche par le launcher
    [string]$Changes = "",
    # Dossier de sortie (dist/ par defaut ; utile quand le launcher de dist/ est ouvert)
    [string]$Out = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = if ($Out) { $Out } else { Join-Path $root "dist" }
$cache = Join-Path $PSScriptRoot "cache"
New-Item -ItemType Directory -Force $dist, $cache | Out-Null
Get-ChildItem $dist -File | Remove-Item

# BepInEx installe par le launcher si absent (version figee, verifiee par empreinte)
$bepVersion = "5.4.23.6"
$bepFile = "BepInEx_win_x64_$bepVersion.zip"
$bepUrl = "https://github.com/BepInEx/BepInEx/releases/download/v$bepVersion/$bepFile"
$bepZip = Join-Path $cache $bepFile
if (-not (Test-Path $bepZip)) { Invoke-WebRequest $bepUrl -OutFile $bepZip -UseBasicParsing }

Write-Host "Building mods..."
dotnet build (Join-Path $root "QualityOfLife/QualityOfLife.csproj") -c Release -nologo -v q -p:Deploy=false
if ($LASTEXITCODE -ne 0) { throw "QualityOfLife build failed" }
dotnet build (Join-Path $root "MoreGamemodes/MoreGamemodes.csproj") -c Release -nologo -v q -p:Deploy=false
if ($LASTEXITCODE -ne 0) { throw "MoreGamemodes build failed" }
# le launcher embarque les deux mods et BepInEx : il se construit en dernier
Write-Host "Building launcher..."
dotnet build (Join-Path $root "Launcher/MindnightModsLauncher.csproj") -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "launcher build failed" }


function Sha([string]$p) { (Get-FileHash $p -Algorithm SHA256).Hash.ToLowerInvariant() }

$modVersion = [regex]::Match((Get-Content (Join-Path $root "QualityOfLife/src/Plugin.cs") -Raw), 'Version = "([^"]+)"').Groups[1].Value
$moreGamemodesVersion = [regex]::Match((Get-Content (Join-Path $root "MoreGamemodes/src/Plugin.cs") -Raw), 'Version = "([^"]+)"').Groups[1].Value
$launcherVersion = [regex]::Match((Get-Content (Join-Path $root "Launcher/MindnightModsLauncher.csproj") -Raw), '<Version>([^<]+)</Version>').Groups[1].Value

# Fichiers de build nommes avec leur version (manifest.json garde son nom : le launcher le cherche a une adresse fixe)
$launcherFile = "PlimpMods-$launcherVersion.exe"
$qolFile = "QualityOfLife-$modVersion.dll"
$moreGamemodesFile = "MoreGamemodes-$moreGamemodesVersion.dll"
Copy-Item (Join-Path $root "Launcher/bin/Release/PlimpMods.exe") (Join-Path $dist $launcherFile)
Copy-Item (Join-Path $root "QualityOfLife/bin/Release/QualityOfLife.dll") (Join-Path $dist $qolFile)
Copy-Item (Join-Path $root "MoreGamemodes/bin/Release/MoreGamemodes.dll") (Join-Path $dist $moreGamemodesFile)

$manifest = [ordered]@{
    tag      = $Tag
    date     = (Get-Date -Format "yyyy-MM-dd")
    launcher = [ordered]@{ version = $launcherVersion; file = $launcherFile; sha256 = (Sha (Join-Path $dist $launcherFile)) }
    bepinex  = [ordered]@{ version = $bepVersion; url = $bepUrl; sha256 = (Sha $bepZip) }
    # Anciens fichiers a supprimer chez les joueurs (mods renommes : Dossier -> QualityOfLife, Payload -> MoreGamemodes)
    obsolete = @("Dossier/Dossier.dll", "Payload/Payload.dll", "Payload/Payload.dll.disabled")
    mods     = @(
        [ordered]@{
            id = "QualityOfLife"; name = "Quality Of Life"; author = "Plimpton"; version = $modVersion
            file = "QualityOfLife.dll"; asset = $qolFile; folder = "QualityOfLife"; sha256 = (Sha (Join-Path $dist $qolFile))
            description = "Notes, tags, hammer, flags, chat tools"
            changes = $Changes
        },
        [ordered]@{
            id = "MoreGamemodes"; name = "More Game Modes"; author = "Plimpton"; version = $moreGamemodesVersion
            file = "MoreGamemodes.dll"; asset = $moreGamemodesFile; folder = "MoreGamemodes"; sha256 = (Sha (Join-Path $dist $moreGamemodesFile))
            description = "Payload and Alphas game modes (all players need it)"
            changes = ""
        }
    )
}
$json = $manifest | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $dist "manifest.json"), $json, (New-Object Text.UTF8Encoding $false))

# ---------------------------------------------------------------- paquets macOS et Linux (a double-cliquer)
$unixBep = @{ linux = "BepInEx_linux_x64_$bepVersion.zip"; macos = "BepInEx_macos_universal_$bepVersion.zip" }
foreach ($z in $unixBep.Values) {
    $p = Join-Path $cache $z
    if (-not (Test-Path $p)) { Invoke-WebRequest "https://github.com/BepInEx/BepInEx/releases/download/v$bepVersion/$z" -OutFile $p -UseBasicParsing }
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Add-ZipBytes($zip, [string]$name, [byte[]]$bytes, [int]$mode) {
    $e = $zip.CreateEntry($name)
    try { $e.ExternalAttributes = ($mode -shl 16) } catch { }  # droits Unix (0755 = executable)
    $s = $e.Open(); $s.Write($bytes, 0, $bytes.Length); $s.Close()
}
function Text-Bytes([string]$text) { [Text.Encoding]::UTF8.GetBytes($text.Replace("`r`n", "`n")) }

# Les zips faits sous Windows sont marques "crees sous DOS" : macOS et Linux ignorent alors les droits Unix
# (scripts non executables). On marque chaque entree "creee sous Unix" dans le repertoire central.
function Set-ZipMadeByUnix([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    $eocd = -1
    for ($i = $b.Length - 22; $i -ge 0; $i--) { if ($b[$i] -eq 0x50 -and $b[$i+1] -eq 0x4B -and $b[$i+2] -eq 5 -and $b[$i+3] -eq 6) { $eocd = $i; break } }
    if ($eocd -lt 0) { throw "zip: end of central directory not found" }
    $count = [BitConverter]::ToUInt16($b, $eocd + 10)
    $pos = [BitConverter]::ToUInt32($b, $eocd + 16)
    for ($n = 0; $n -lt $count; $n++) {
        if ([BitConverter]::ToUInt32($b, $pos) -ne 0x02014b50) { throw "zip: bad central directory entry" }
        $b[$pos + 4] = 20   # version 2.0
        $b[$pos + 5] = 3    # cree sous Unix
        $pos += 46 + [BitConverter]::ToUInt16($b, $pos + 28) + [BitConverter]::ToUInt16($b, $pos + 30) + [BitConverter]::ToUInt16($b, $pos + 32)
    }
    [IO.File]::WriteAllBytes($path, $b)
}

# Icone macOS (.icns) a partir de l'icone du launcher (PNG 128 et 256)
function New-Icns([string]$png256) {
    Add-Type -AssemblyName System.Drawing
    $src = [System.Drawing.Image]::FromFile($png256)
    $parts = @()
    foreach ($pair in @(@("ic07", 128), @("ic08", 256))) {
        $bmp = New-Object System.Drawing.Bitmap $pair[1], $pair[1]
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
        $g.DrawImage($src, 0, 0, $pair[1], $pair[1]); $g.Dispose()
        $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        $parts += , @($pair[0], $ms.ToArray())
    }
    $src.Dispose()
    $out = New-Object IO.MemoryStream
    function BE([uint32]$v) { $x = [BitConverter]::GetBytes($v); [Array]::Reverse($x); $x }
    $total = 8; foreach ($pt in $parts) { $total += 8 + $pt[1].Length }
    $out.Write([Text.Encoding]::ASCII.GetBytes("icns"), 0, 4); $out.Write((BE $total), 0, 4)
    foreach ($pt in $parts) {
        $out.Write([Text.Encoding]::ASCII.GetBytes($pt[0]), 0, 4); $out.Write((BE (8 + $pt[1].Length)), 0, 4); $out.Write($pt[1], 0, $pt[1].Length)
    }
    $out.ToArray()
}

$script = [IO.File]::ReadAllText((Join-Path $root "MacLinux/install.sh"))
$script = $script.Replace("__BEPINEX_VERSION__", $bepVersion).Replace("__QOL_VERSION__", $modVersion).Replace("__MOREGAMEMODES_VERSION__", $moreGamemodesVersion)
$script = $script.Replace("__TAG__", $Tag).Replace("__QOL_SHA__", (Sha (Join-Path $dist $qolFile))).Replace("__MOREGAMEMODES_SHA__", (Sha (Join-Path $dist $moreGamemodesFile)))
# Le lanceur macOS / Linux telecharge ce script a chaque ouverture : s'il est plus recent, c'est lui qui tourne.
[IO.File]::WriteAllBytes((Join-Path $dist "install.sh"), (Text-Bytes $script))
$qolBytes = [IO.File]::ReadAllBytes((Join-Path $dist $qolFile))
$moreGamemodesBytes = [IO.File]::ReadAllBytes((Join-Path $dist $moreGamemodesFile))

# macOS : une appli "PlimpMods.app" (le script s'ouvre en fenetres, sans terminal)
$macZip = Join-Path $dist "PlimpMods-macOS-$Tag.zip"
$zip = [System.IO.Compression.ZipFile]::Open($macZip, [System.IO.Compression.ZipArchiveMode]::Create)
$app = "PlimpMods.app/Contents"
$plist = @"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleName</key><string>PlimpMods</string>
    <key>CFBundleDisplayName</key><string>PlimpMods</string>
    <key>CFBundleIdentifier</key><string>io.github.germaincasse.mindnightmods</string>
    <key>CFBundleVersion</key><string>$launcherVersion</string>
    <key>CFBundleShortVersionString</key><string>$launcherVersion</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>CFBundleExecutable</key><string>launcher</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>LSMinimumSystemVersion</key><string>10.13</string>
    <key>NSHighResolutionCapable</key><true/>
</dict>
</plist>
"@
$macLauncher = "#!/bin/bash`n# PlimpMods (macOS) : ouvre l'installation en fenetres`nDIR=`"`$(cd `"`$(dirname `"`$0`")/../Resources`" && pwd)`"`nMINDNIGHT_MODS_GUI=1 exec /bin/bash `"`$DIR/install.sh`" `"`$@`"`n"
Add-ZipBytes $zip "$app/Info.plist" (Text-Bytes $plist) 0x81A4
Add-ZipBytes $zip "$app/MacOS/launcher" (Text-Bytes $macLauncher) 0x81ED
Add-ZipBytes $zip "$app/Resources/install.sh" (Text-Bytes $script) 0x81ED
Add-ZipBytes $zip "$app/Resources/AppIcon.icns" (New-Icns (Join-Path $root "Launcher/Resources/launcher.png")) 0x81A4
Add-ZipBytes $zip "$app/Resources/mods/QualityOfLife.dll" $qolBytes 0x81A4
Add-ZipBytes $zip "$app/Resources/mods/MoreGamemodes.dll" $moreGamemodesBytes 0x81A4
Add-ZipBytes $zip "$app/Resources/bepinex/$($unixBep.macos)" ([IO.File]::ReadAllBytes((Join-Path $cache $unixBep.macos))) 0x81A4
Add-ZipBytes $zip "README (macOS).txt" ([IO.File]::ReadAllBytes((Join-Path $root "MacLinux/README-macOS.txt"))) 0x81A4
$zip.Dispose()
Set-ZipMadeByUnix $macZip

# Windows : le launcher et son mode d'emploi dans un zip (pratique a envoyer : Discord, mail... bloquent souvent les .exe)
$winZip = Join-Path $dist "PlimpMods-Windows-$Tag.zip"
$zip = [System.IO.Compression.ZipFile]::Open($winZip, [System.IO.Compression.ZipArchiveMode]::Create)
$wf = "PlimpMods"
Add-ZipBytes $zip "$wf/$launcherFile" ([IO.File]::ReadAllBytes((Join-Path $dist $launcherFile))) 0x81ED
Add-ZipBytes $zip "$wf/README.txt" ([Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText((Join-Path $root "MacLinux/README-Windows.txt")).Replace("`r`n", "`n").Replace("`n", "`r`n"))) 0x81A4
$zip.Dispose()

# Linux / Steam Deck : un lanceur a double-cliquer (.sh) et un raccourci (.desktop)
$linZip = Join-Path $dist "PlimpMods-Linux-$Tag.zip"
$zip = [System.IO.Compression.ZipFile]::Open($linZip, [System.IO.Compression.ZipArchiveMode]::Create)
$lf = "PlimpMods"
$linLauncher = "#!/usr/bin/env bash`n# PlimpMods (Linux) : ouvre l'installation en fenetres (zenity / kdialog)`nDIR=`"`$(cd `"`$(dirname `"`$0`")`" && pwd)`"`nMINDNIGHT_MODS_GUI=1 exec bash `"`$DIR/files/install.sh`" `"`$@`"`n"
$desktop = "[Desktop Entry]`nType=Application`nName=PlimpMods`nComment=Install and update the MINDNIGHT mods`nExec=bash -c 'cd `"`$(dirname `"`$1`")`" && MINDNIGHT_MODS_GUI=1 bash files/install.sh' launcher %k`nIcon=applications-games`nTerminal=false`nCategories=Game;`n"
Add-ZipBytes $zip "$lf/PlimpMods.sh" (Text-Bytes $linLauncher) 0x81ED
Add-ZipBytes $zip "$lf/PlimpMods.desktop" (Text-Bytes $desktop) 0x81ED
Add-ZipBytes $zip "$lf/files/install.sh" (Text-Bytes $script) 0x81ED
Add-ZipBytes $zip "$lf/files/mods/QualityOfLife.dll" $qolBytes 0x81A4
Add-ZipBytes $zip "$lf/files/mods/MoreGamemodes.dll" $moreGamemodesBytes 0x81A4
Add-ZipBytes $zip "$lf/files/bepinex/$($unixBep.linux)" ([IO.File]::ReadAllBytes((Join-Path $cache $unixBep.linux))) 0x81A4
Add-ZipBytes $zip "$lf/README.txt" ([IO.File]::ReadAllBytes((Join-Path $root "MacLinux/README-Linux.txt"))) 0x81A4
$zip.Dispose()
Set-ZipMadeByUnix $linZip

# Page de telechargement (racine du site de mises a jour, https://plimpmods.pages.dev) : modele site/index.html rempli
# avec les fichiers et versions de cette release, plus la police du launcher, le logo Ko-fi et le fond (fond d'ecran
# officiel du jeu avec du grain, genere dans tools/cache depuis le dossier du jeu s'il manque).
$page = [IO.File]::ReadAllText((Join-Path $root "site/index.html"))
$page = $page.Replace("{{LAUNCHER_FILE}}", $launcherFile).Replace("{{LAUNCHER_VERSION}}", $launcherVersion).Replace("{{TAG}}", $Tag)
$page = $page.Replace("{{QOL_VERSION}}", $modVersion).Replace("{{MG_VERSION}}", $moreGamemodesVersion).Replace("{{DATE}}", (Get-Date -Format "yyyy-MM-dd"))
[IO.File]::WriteAllText((Join-Path $dist "index.html"), $page, (New-Object System.Text.UTF8Encoding $false))
Copy-Item (Join-Path $root "Launcher/Resources/MUNRO.ttf") (Join-Path $dist "MUNRO.ttf")
Copy-Item (Join-Path $root "Launcher/Resources/MUNRO-OFL.txt") (Join-Path $dist "MUNRO-OFL.txt")
Copy-Item (Join-Path $root "Launcher/Resources/kofi.png") (Join-Path $dist "kofi.png")
$bg = Join-Path $cache "site-background.jpg"
if (-not (Test-Path $bg)) { & (Join-Path $PSScriptRoot "make-site-background.ps1") -Out $bg }
if (Test-Path $bg) { Copy-Item $bg (Join-Path $dist "background.jpg") } else { Write-Warning "no site background (MINDNIGHT wallpaper not found)" }
$card = Join-Path $cache "site-preview.jpg"
if (-not (Test-Path $card)) { & (Join-Path $PSScriptRoot "make-site-background.ps1") -Out $bg }
if (Test-Path $card) { Copy-Item $card (Join-Path $dist "preview.jpg") }

Write-Host ""
Write-Host "Release $Tag ready in dist/ (launcher $launcherVersion, QualityOfLife $modVersion, MoreGamemodes $moreGamemodesVersion):"
Get-ChildItem $dist | ForEach-Object { "  {0,-28} {1,8} bytes" -f $_.Name, $_.Length }
Write-Host ""
Write-Host "Publish: powershell -File tools/deploy-pages.ps1 (uploads dist/ to https://plimpmods.pages.dev)."
