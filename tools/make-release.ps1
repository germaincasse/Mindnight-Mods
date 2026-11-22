# Prepare les fichiers d'une release GitHub dans dist/ :
#   MindnightModsLauncher.exe, QualityOfLife.dll, manifest.json (versions + empreintes SHA-256).
# Le launcher lit https://github.com/germaincasse/Mindnight-Mods/releases/latest/download/manifest.json
# puis telecharge les fichiers de la release indiquee par "tag".
#
# Usage : powershell -File tools/make-release.ps1 [-Tag v2026.11.22]
param(
    [string]$Tag = ("v" + (Get-Date -Format "yyyy.MM.dd-HHmm")),
    # Resume court des nouveautes du mod, affiche par le launcher
    [string]$Changes = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
$cache = Join-Path $PSScriptRoot "cache"
New-Item -ItemType Directory -Force $dist, $cache | Out-Null
Get-ChildItem $dist -File | Remove-Item

# BepInEx installe par le launcher si absent (version figee, verifiee par empreinte)
$bepVersion = "5.4.23.6"
$bepFile = "BepInEx_win_x64_$bepVersion.zip"
$bepUrl = "https://github.com/BepInEx/BepInEx/releases/download/v$bepVersion/$bepFile"
$bepZip = Join-Path $cache $bepFile
if (-not (Test-Path $bepZip)) { Invoke-WebRequest $bepUrl -OutFile $bepZip -UseBasicParsing }

Write-Host "Building mod..."
dotnet build (Join-Path $root "QualityOfLife/QualityOfLife.csproj") -c Release -nologo -v q -p:Deploy=false
if ($LASTEXITCODE -ne 0) { throw "mod build failed" }
Write-Host "Building launcher..."
dotnet build (Join-Path $root "Launcher/MindnightModsLauncher.csproj") -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "launcher build failed" }

Copy-Item (Join-Path $root "QualityOfLife/bin/Release/QualityOfLife.dll") $dist
Copy-Item (Join-Path $root "Launcher/bin/Release/MindnightModsLauncher.exe") $dist

function Sha([string]$p) { (Get-FileHash $p -Algorithm SHA256).Hash.ToLowerInvariant() }

$modVersion = [regex]::Match((Get-Content (Join-Path $root "QualityOfLife/src/Plugin.cs") -Raw), 'Version = "([^"]+)"').Groups[1].Value
$launcherVersion = [regex]::Match((Get-Content (Join-Path $root "Launcher/MindnightModsLauncher.csproj") -Raw), '<Version>([^<]+)</Version>').Groups[1].Value

$manifest = [ordered]@{
    tag      = $Tag
    date     = (Get-Date -Format "yyyy-MM-dd")
    launcher = [ordered]@{ version = $launcherVersion; file = "MindnightModsLauncher.exe"; sha256 = (Sha (Join-Path $dist "MindnightModsLauncher.exe")) }
    bepinex  = [ordered]@{ version = $bepVersion; url = $bepUrl; sha256 = (Sha $bepZip) }
    # Anciens fichiers a supprimer chez les joueurs (le mod s'appelait "Dossier")
    obsolete = @("Dossier/Dossier.dll")
    mods     = @(
        [ordered]@{
            id = "QualityOfLife"; name = "QualityOfLife"; author = "Plimpton"; version = $modVersion
            file = "QualityOfLife.dll"; folder = "QualityOfLife"; sha256 = (Sha (Join-Path $dist "QualityOfLife.dll"))
            description = "Notes, tags, hammer, chat tools, node pips, game timer"
            changes = $Changes
        }
    )
}
$json = $manifest | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $dist "manifest.json"), $json, (New-Object Text.UTF8Encoding $false))

Write-Host ""
Write-Host "Release $Tag ready in dist/ (launcher $launcherVersion, QualityOfLife $modVersion):"
Get-ChildItem $dist | ForEach-Object { "  {0,-24} {1,8} bytes" -f $_.Name, $_.Length }
Write-Host ""
Write-Host "Publish: create a GitHub release with tag '$Tag' and upload the 3 files of dist/."
