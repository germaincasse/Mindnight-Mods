param([int]$X1, [int]$Y1, [int]$X2, [int]$Y2, [int]$Steps = 15)
# Glisser-deposer souris (bouton gauche) en coordonnees physiques, dans la fenetre du jeu.
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class D {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@
[D]::SetProcessDPIAware() | Out-Null
$p = Get-Process MINDNIGHT -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { "game not running"; exit 1 }
[D]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 150
[D]::SetCursorPos($X1, $Y1) | Out-Null
Start-Sleep -Milliseconds 120
[D]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 120
for ($i = 1; $i -le $Steps; $i++) {
  $x = [int]($X1 + ($X2 - $X1) * $i / $Steps); $y = [int]($Y1 + ($Y2 - $Y1) * $i / $Steps)
  [D]::SetCursorPos($x, $y) | Out-Null
  Start-Sleep -Milliseconds 30
}
Start-Sleep -Milliseconds 120
[D]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
"dragged $X1,$Y1 -> $X2,$Y2"
