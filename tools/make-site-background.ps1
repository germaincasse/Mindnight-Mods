# Fond de la page de telechargement : le fond d'ecran officiel du jeu (dossier ost de MINDNIGHT), reduit en 1920x1080
# avec un leger grain, en JPEG. Ecrit dans tools/cache (non versionne : l'image du jeu ne va pas dans le repo).
param([string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\MINDNIGHT", [string]$Out)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root "tools/cache/site-background.jpg" }
$src = Join-Path $GameDir "ost/mindnight_wallpaper_4k_sunset.png"
if (-not (Test-Path $src)) { throw "wallpaper not found: $src" }

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class Grain {
    // bruit monochrome (meme decalage sur R, G et B), a peu pres gaussien
    public static void Apply(Bitmap bmp, int strength, int seed) {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
        int bytes = Math.Abs(data.Stride) * bmp.Height;
        var px = new byte[bytes];
        Marshal.Copy(data.Scan0, px, 0, bytes);
        var rng = new Random(seed);
        for (int y = 0; y < bmp.Height; y++) {
            int row = y * data.Stride;
            for (int x = 0; x < bmp.Width; x++) {
                int n = (rng.Next(-strength, strength + 1) + rng.Next(-strength, strength + 1)) / 2;
                int i = row + x * 3;
                for (int c = 0; c < 3; c++) {
                    int v = px[i + c] + n;
                    px[i + c] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
                }
            }
        }
        Marshal.Copy(px, 0, data.Scan0, bytes);
        bmp.UnlockBits(data);
    }
}
"@

$img = [System.Drawing.Image]::FromFile($src)
$w = 1920; $h = [int]($img.Height * $w / $img.Width)
$bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($img, 0, 0, $w, $h)
$g.Dispose(); $img.Dispose()
[Grain]::Apply($bmp, 14, 667870)

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
$codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
$params = New-Object System.Drawing.Imaging.EncoderParameters 1
$params.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 82L
$bmp.Save($Out, $codec, $params)
$bmp.Dispose()
Write-Host ("Site background: {0} ({1} KB)" -f $Out, [int]((Get-Item $Out).Length / 1024))
