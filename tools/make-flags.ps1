# Genere la planche de drapeaux embarquee dans le mod : QualityOfLife/Resources/flags.png (+ flags.txt, un code par case).
# Drapeaux PLATS de flagcdn.com (w40 ; les URL "LxH" donnent des drapeaux ondules), ramenes au meme rectangle 4:3
# avec un fin contour. Les drapeaux nationaux sont dans le domaine public. A relancer seulement pour mettre a jour.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$res = Join-Path (Split-Path -Parent $PSScriptRoot) "QualityOfLife/Resources"
$cache = Join-Path $PSScriptRoot "cache/flags_flat"
New-Item -ItemType Directory -Force $res, $cache | Out-Null

$codes = (Invoke-RestMethod "https://flagcdn.com/en/codes.json").PSObject.Properties.Name | Where-Object { $_ -match '^[a-z]{2}$' } | Sort-Object
$w = 24; $h = 18; $cols = 16
$rows = [Math]::Ceiling($codes.Count / $cols)
$atlas = New-Object System.Drawing.Bitmap ($cols * $w), ($rows * $h)
$g = [System.Drawing.Graphics]::FromImage($atlas)
$g.Clear([System.Drawing.Color]::Transparent)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$border = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110, 0, 0, 0)), 1
$i = 0
foreach ($c in $codes) {
    $file = Join-Path $cache "$c.png"
    if (-not (Test-Path $file)) { Invoke-WebRequest "https://flagcdn.com/w40/$c.png" -OutFile $file -UseBasicParsing }
    $img = [System.Drawing.Image]::FromFile($file)
    $x = ($i % $cols) * $w; $y = [Math]::Floor($i / $cols) * $h
    # rectangle uniforme : le drapeau remplit toute la case
    $g.DrawImage($img, (New-Object System.Drawing.Rectangle $x, $y, $w, $h))
    $g.DrawRectangle($border, $x, $y, $w - 1, $h - 1)
    $img.Dispose()
    $i++
}
$g.Dispose()
$atlas.Save((Join-Path $res "flags.png"), [System.Drawing.Imaging.ImageFormat]::Png)
[IO.File]::WriteAllText((Join-Path $res "flags.txt"), (($codes -join "`n") + "`n"))
"flags: $($codes.Count) -> $res\flags.png ($($atlas.Width)x$($atlas.Height))"
