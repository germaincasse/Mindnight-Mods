param([string]$Command = "screenshot", [string]$Out = "", [int]$W = 1280, [int]$H = 800, [int]$CropX = -1, [int]$CropY = 0, [int]$CropW = 0, [int]$CropH = 0)
# Envoie une commande de test au mod (fichier command.request) ; pour "screenshot", attend et reduit l'image.
$cfg = "C:\Program Files (x86)\Steam\steamapps\common\MINDNIGHT\BepInEx\config\QualityOfLife"
$dir = Join-Path $cfg "screenshots"
New-Item -ItemType Directory -Force $dir | Out-Null
$before = @(Get-ChildItem $dir | ForEach-Object Name)
Set-Content -Path (Join-Path $cfg "command.request") -Value $Command -NoNewline
if ($Command -ne "screenshot") { "sent $Command"; exit 0 }
$f = $null
for ($i = 0; $i -lt 40 -and -not $f; $i++) { Start-Sleep -Milliseconds 250; $f = Get-ChildItem $dir | Where-Object { $before -notcontains $_.Name } | Select-Object -First 1 }
if (-not $f) { "no screenshot"; exit 1 }
Start-Sleep -Milliseconds 500
Add-Type -AssemblyName System.Drawing
$img = [System.Drawing.Image]::FromFile($f.FullName)
if ($CropX -ge 0) {
  $bmp = New-Object System.Drawing.Bitmap $CropW, $CropH
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.DrawImage($img, (New-Object System.Drawing.Rectangle 0, 0, $CropW, $CropH), (New-Object System.Drawing.Rectangle $CropX, $CropY, $CropW, $CropH), [System.Drawing.GraphicsUnit]::Pixel)
} else { $bmp = New-Object System.Drawing.Bitmap $img, $W, $H }
$bmp.Save($Out); $img.Dispose()
"$($f.Name) -> $Out"
