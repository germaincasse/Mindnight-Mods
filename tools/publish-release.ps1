# Cree une release GitHub a partir de dist/ (genere par make-release.ps1) et y depose les fichiers.
# Utilise le jeton deja enregistre par git (Git Credential Manager) : rien a configurer, rien n'est affiche.
#
# Usage : powershell -File tools/publish-release.ps1 [-Notes "texte"]
param([string]$Notes = "")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
$repo = "germaincasse/Mindnight-Mods"
$manifest = Get-Content (Join-Path $dist "manifest.json") -Raw | ConvertFrom-Json
$tag = $manifest.tag

$psi = New-Object System.Diagnostics.ProcessStartInfo "git", "credential fill"
$psi.UseShellExecute = $false
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$proc = [System.Diagnostics.Process]::Start($psi)
# Octets bruts : le StreamWriter de .NET ajouterait un BOM UTF-8 que git ne reconnait pas.
$bytes = [System.Text.Encoding]::ASCII.GetBytes("protocol=https`nhost=github.com`n`n")
$proc.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
$proc.StandardInput.Close()
$cred = $proc.StandardOutput.ReadToEnd() -split "`n"
$proc.WaitForExit()
$token = (($cred | Where-Object { $_ -like "password=*" }) -replace "^password=", "").Trim()
if (-not $token) { throw "No GitHub credential found (log in once with git push)." }
$headers = @{ Authorization = "token $token"; "User-Agent" = "mindnight-mods-release"; Accept = "application/vnd.github+json" }

if (-not $Notes) {
    $list = ($manifest.mods | ForEach-Object { "- $($_.name) $($_.version) by $($_.author): $($_.description)" }) -join "`n"
    $Notes = "**Windows: download $($manifest.launcher.file)**, run it, tick the mods you want, click PLAY. It installs BepInEx and the mods, and keeps everything up to date. macOS / Linux: download the MindnightMods zip for your system and double-click MINDNIGHT Mods Launcher inside.`n`n" +
             "- Launcher $($manifest.launcher.version)`n$list`n`n" +
             "Windows may warn you the first time (unsigned app): More info, then Run anyway."
}

$body = @{ tag_name = $tag; target_commitish = "main"; name = "MINDNIGHT Mods $tag"; body = $Notes; draft = $false; prerelease = $false } | ConvertTo-Json
$release = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$repo/releases" -Headers $headers -Body $body -ContentType "application/json"
"release created: $($release.html_url)"

foreach ($file in Get-ChildItem $dist -File) {
    $type = if ($file.Extension -eq ".json") { "application/json" } else { "application/octet-stream" }
    $url = "https://uploads.github.com/repos/$repo/releases/$($release.id)/assets?name=$($file.Name)"
    $asset = Invoke-RestMethod -Method Post -Uri $url -Headers $headers -InFile $file.FullName -ContentType $type
    "  uploaded $($asset.name) ($($asset.size) bytes)"
}
