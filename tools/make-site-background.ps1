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

# Image d'apercu des liens (Discord, reseaux : balises og:image de la page) : 1200x630, le meme fond avec du grain,
# assombri a gauche, et le titre dans la police du launcher.
$preview = Join-Path (Split-Path $Out) "site-preview.jpg"
$img = [System.Drawing.Image]::FromFile($src)
$pw = 1200; $ph = 630
# soleil (centre du fond d'ecran) a droite, vers x = 860 : image agrandie pour couvrir toute la carte
$iw = 1720.0; $ih = $img.Height * $iw / $img.Width
$ox = 860 - $iw / 2; $oy = 320 - $ih * 0.46
$card = New-Object System.Drawing.Bitmap $pw, $ph, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($card)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.DrawImage($img, [float]$ox, [float]$oy, [float]$iw, [float]$ih)
$img.Dispose(); $g.Dispose()
[Grain]::Apply($card, 14, 667870)
$g = [System.Drawing.Graphics]::FromImage($card)
$shade = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 0, 0, 780, $ph), ([System.Drawing.Color]::FromArgb(215, 8, 8, 10)), ([System.Drawing.Color]::FromArgb(0, 8, 8, 10)), ([System.Drawing.Drawing2D.LinearGradientMode]::Horizontal)
$g.FillRectangle($shade, 0, 0, 779, $ph); $shade.Dispose()
$fonts = New-Object System.Drawing.Text.PrivateFontCollection
$fonts.AddFontFile((Join-Path $root "Launcher/Resources/MUNRO.ttf"))
$family = $fonts.Families[0]
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
function Text-At($text, $size, $color, $x, $y) {
    $f = New-Object System.Drawing.Font $family, $size, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $b = New-Object System.Drawing.SolidBrush $color
    $g.DrawString($text, $f, $b, [float]$x, [float]$y)
    $b.Dispose(); $f.Dispose()
}
# titre avec decalage rouge / cyan, comme le logo du jeu et le launcher
Text-At "PLIMPMODS" 150 ([System.Drawing.Color]::FromArgb(210, 237, 28, 37)) 62 118
Text-At "PLIMPMODS" 150 ([System.Drawing.Color]::FromArgb(210, 0, 190, 230)) 74 118
Text-At "PLIMPMODS" 150 ([System.Drawing.Color]::White) 68 118
Text-At "MINDNIGHT MODS LAUNCHER" 46 ([System.Drawing.Color]::FromArgb(200, 200, 200)) 76 285
Text-At "Quality Of Life  +  More Game Modes" 40 ([System.Drawing.Color]::FromArgb(255, 216, 74)) 76 372
Text-At "Windows  /  macOS  /  Linux  /  Steam Deck" 32 ([System.Drawing.Color]::FromArgb(170, 170, 170)) 76 430
Text-At "community mods by Plimpton" 30 ([System.Drawing.Color]::FromArgb(130, 130, 130)) 76 520
$g.Dispose(); $fonts.Dispose()
$params.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 90L
$card.Save($preview, $codec, $params)
$card.Dispose()
Write-Host ("Site preview: {0} ({1} KB)" -f $preview, [int]((Get-Item $preview).Length / 1024))
