param([int]$X, [int]$Y, [switch]$Right)
# Clic souris aux coordonnees physiques (ecran 1920x1200) dans la fenetre du jeu.
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class M {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@
[M]::SetProcessDPIAware() | Out-Null
$p = Get-Process MINDNIGHT -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { "game not running"; exit 1 }
[M]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 150
[M]::SetCursorPos($X, $Y) | Out-Null
Start-Sleep -Milliseconds 150
if ($Right) { $down = 0x0008; $up = 0x0010 } else { $down = 0x0002; $up = 0x0004 }
[M]::mouse_event($down, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 90
[M]::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero)
"clicked $X,$Y right=$Right"
