# Genere Launcher/Resources/launcher.ico (coeur QualityOfLife en pixel art, 16/32/48/64/128/256 px).
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$rows = @(
    "................",
    "................",
    "...kkk...kkk..y.",
    "..krrrk.krrrkyyy",
    ".krhhrrrrrrrrky.",
    ".krhrrrwrrrrrk..",
    ".krrrrrwrrrrrk..",
    ".krrrwwwwwrrrk..",
    "..krrrrwrrrrk...",
    "...krrrwrrrk....",
    "....krrrrrk.....",
    ".....krrrk......",
    "......krk.......",
    ".......k........",
    "................",
    "................"
)
$pal = @{
    'k' = [System.Drawing.Color]::FromArgb(30, 30, 30)
    'r' = [System.Drawing.Color]::FromArgb(237, 28, 37)
    'h' = [System.Drawing.Color]::FromArgb(255, 138, 138)
    'w' = [System.Drawing.Color]::White
    'y' = [System.Drawing.Color]::FromArgb(255, 214, 35)
}
$sizes = 16, 32, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $px = $s / 16
    for ($y = 0; $y -lt 16; $y++) {
        for ($x = 0; $x -lt 16; $x++) {
            $c = [string]$rows[$y][$x]
            if ($pal.ContainsKey($c)) {
                for ($dy = 0; $dy -lt $px; $dy++) { for ($dx = 0; $dx -lt $px; $dx++) { $bmp.SetPixel([int]($x * $px + $dx), [int]($y * $px + $dy), $pal[$c]) } }
            }
        }
    }
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
}
$out = Join-Path (Split-Path -Parent $PSScriptRoot) "Launcher/Resources/launcher.ico"
$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
"icon -> $out"
