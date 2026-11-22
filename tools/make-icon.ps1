# Genere l'icone du launcher : remix du logo MINDNIGHT (le "M" glitch, extrait de MINDNIGHT.exe),
# passe en blanc sur un carre sombre, avec le coeur QualityOfLife en bas a droite.
# Sorties : Launcher/Resources/launcher.ico (16 a 256 px) et launcher.png (256 px).
param([string]$GameExe = "C:\Program Files (x86)\Steam\steamapps\common\MINDNIGHT\MINDNIGHT.exe")
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class IcoX {
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, IntPtr ids, uint n, uint flags);
  [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
}
"@
$res = Join-Path (Split-Path -Parent $PSScriptRoot) "Launcher/Resources"

# 1. Logo du jeu en 256 px
$h = New-Object IntPtr[] 1
if ([IcoX]::PrivateExtractIcons($GameExe, 0, 256, 256, $h, [IntPtr]::Zero, 1, 0) -lt 1) { throw "cannot read the MINDNIGHT icon" }
$logo = ([System.Drawing.Icon]::FromHandle($h[0])).ToBitmap()
[IcoX]::DestroyIcon($h[0]) | Out-Null

# 2. Le "M" noir devient blanc, les franges de couleur (glitch RVB) sont gardees
for ($y = 0; $y -lt $logo.Height; $y++) {
    for ($x = 0; $x -lt $logo.Width; $x++) {
        $c = $logo.GetPixel($x, $y)
        if ($c.R -gt 225 -and $c.G -gt 225 -and $c.B -gt 225) {
            # fond blanc de l'icone d'origine : transparent
            $logo.SetPixel($x, $y, [System.Drawing.Color]::Transparent)
        }
        elseif ($c.A -gt 0 -and $c.R -lt 70 -and $c.G -lt 70 -and $c.B -lt 70) {
            $logo.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($c.A, 242, 242, 242))
        }
    }
}

# 3. Composition 256 px : carre sombre a coins pixel, logo, coeur
$size = 256
$img = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($img)
$g.Clear([System.Drawing.Color]::Transparent)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 22, 22, 26))
$edge = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 70, 70, 78))
$m = 8; $c = 24  # marge et taille des coins "pixel"
$g.FillRectangle($edge, $m + $c, $m, $size - 2 * ($m + $c), $size - 2 * $m)
$g.FillRectangle($edge, $m, $m + $c, $size - 2 * $m, $size - 2 * ($m + $c))
$g.FillRectangle($edge, $m + $c / 2, $m + $c / 2, $size - 2 * $m - $c, $size - 2 * $m - $c)
$t = 8
$g.FillRectangle($dark, $m + $c, $m + $t, $size - 2 * ($m + $c), $size - 2 * ($m + $t))
$g.FillRectangle($dark, $m + $t, $m + $c, $size - 2 * ($m + $t), $size - 2 * ($m + $c))
$g.FillRectangle($dark, $m + $c / 2 + $t / 2, $m + $c / 2 + $t / 2, $size - 2 * $m - $c - $t, $size - 2 * $m - $c - $t)
$g.DrawImage($logo, 4, -6, 248, 248)

$rows = @(
    "...kkk...kkk...",
    "..krrrk.krrrk..",
    ".krhhrrrrrrrrk.",
    ".krhrrrwrrrrrk.",
    ".krrrrrwrrrrrk.",
    ".krrrwwwwwrrrk.",
    "..krrrrwrrrrk..",
    "...krrrwrrrk...",
    "....krrrrrk....",
    ".....krrrk.....",
    "......krk......",
    ".......k......."
)
$pal = @{
    'k' = [System.Drawing.Color]::FromArgb(255, 18, 18, 18)
    'r' = [System.Drawing.Color]::FromArgb(255, 237, 28, 37)
    'h' = [System.Drawing.Color]::FromArgb(255, 255, 138, 138)
    'w' = [System.Drawing.Color]::White
}
$px = 6; $hx = $size - 15 * $px - 14; $hy = $size - 12 * $px - 14
for ($y = 0; $y -lt $rows.Count; $y++) {
    for ($x = 0; $x -lt $rows[$y].Length; $x++) {
        $ch = [string]$rows[$y][$x]
        if ($pal.ContainsKey($ch)) { $g.FillRectangle((New-Object System.Drawing.SolidBrush $pal[$ch]), $hx + $x * $px, $hy + $y * $px, $px, $px) }
    }
}
$g.Dispose()
$img.Save((Join-Path $res "launcher.png"), [System.Drawing.Imaging.ImageFormat]::Png)

# 4. ICO multi-tailles (PNG dans l'ICO)
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $b = New-Object System.Drawing.Bitmap $s, $s
    $gg = [System.Drawing.Graphics]::FromImage($b)
    $gg.InterpolationMode = if ($s -ge 64) { [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor } else { [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic }
    $gg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $gg.DrawImage($img, 0, 0, $s, $s)
    $gg.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
}
$fs = [System.IO.File]::Create((Join-Path $res "launcher.ico"))
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length; $d = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$d); $bw.Write([byte]$d); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
"icon -> $res\launcher.ico (+ launcher.png)"
