# Genere la planche de drapeaux embarquee dans le mod : QualityOfLife/Resources/flags.png (+ flags.txt, un code par case).
# Drapeaux PLATS de flagcdn.com (w40 ; les URL "LxH" donnent des drapeaux ondules), ramenes au meme rectangle 4:3
# (24x18) dans une case 26x20 a contour opaque : pas de bavure entre cases voisines en filtrage point. Les drapeaux nationaux sont dans le domaine public. A relancer seulement pour mettre a jour.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$res = Join-Path (Split-Path -Parent $PSScriptRoot) "QualityOfLife/Resources"
$cache = Join-Path $PSScriptRoot "cache/flags_flat"
New-Item -ItemType Directory -Force $res, $cache | Out-Null

$codes = (Invoke-RestMethod "https://flagcdn.com/en/codes.json").PSObject.Properties.Name | Where-Object { $_ -match '^[a-z]{2}$' } | Sort-Object
$w = 26; $h = 20; $cols = 16
$rows = [Math]::Ceiling($codes.Count / $cols)
$atlas = New-Object System.Drawing.Bitmap ($cols * $w), ($rows * $h)
$g = [System.Drawing.Graphics]::FromImage($atlas)
$g.Clear([System.Drawing.Color]::Transparent)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$outline = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 20, 20, 20))
$i = 0
foreach ($c in $codes) {
    $file = Join-Path $cache "$c.png"
    if (-not (Test-Path $file)) { Invoke-WebRequest "https://flagcdn.com/w40/$c.png" -OutFile $file -UseBasicParsing }
    $img = [System.Drawing.Image]::FromFile($file)
    $x = ($i % $cols) * $w; $y = [Math]::Floor($i / $cols) * $h
    # contour opaque 1 px, drapeau 24x18 dedans (rectangle uniforme)
    $g.FillRectangle($outline, $x, $y, $w, $h)
    $g.DrawImage($img, (New-Object System.Drawing.Rectangle ($x + 1), ($y + 1), ($w - 2), ($h - 2)))
    $img.Dispose()
    $i++
}
$g.Dispose()
$atlas.Save((Join-Path $res "flags.png"), [System.Drawing.Imaging.ImageFormat]::Png)
[IO.File]::WriteAllText((Join-Path $res "flags.txt"), (($codes -join "`n") + "`n"))
"flags: $($codes.Count) -> $res\flags.png ($($atlas.Width)x$($atlas.Height))"
