# Genere l'icone du launcher : le logo MINDNIGHT (le "M" glitch, extrait de MINDNIGHT.exe), en blanc sur fond noir,
# tourne de 90 degres dans le sens anti-horaire pour former un sigma majuscule.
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

# 3. Composition 256 px : fond noir, logo du jeu tourne de 90 degres dans le sens anti-horaire (le "M" devient un sigma)
$logo.RotateFlip([System.Drawing.RotateFlipType]::Rotate270FlipNone)
$size = 256
$img = New-Object System.Drawing.Bitmap $size, $size
$g = [System.Drawing.Graphics]::FromImage($img)
$g.Clear([System.Drawing.Color]::Black)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.DrawImage($logo, 0, 0, $size, $size)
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
