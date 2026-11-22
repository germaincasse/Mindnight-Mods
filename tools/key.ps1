param([int]$Vk = 0x77, [int]$HoldMs = 150, [switch]$Ctrl)
# Envoie une touche (code virtuel, F8 = 0x77) au jeu, avec scancode et appui maintenu.
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class K {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
"@
$p = Get-Process MINDNIGHT -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { "game not running"; exit 1 }
[K]::ShowWindow($p.MainWindowHandle, 9) | Out-Null
[K]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 250
$ctrlScan = [byte][K]::MapVirtualKey(0x11, 0)
if ($Ctrl) { [K]::keybd_event(0x11, $ctrlScan, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
$scan = [byte][K]::MapVirtualKey([uint32]$Vk, 0)
[K]::keybd_event([byte]$Vk, $scan, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds $HoldMs
[K]::keybd_event([byte]$Vk, $scan, 2, [UIntPtr]::Zero)
if ($Ctrl) { Start-Sleep -Milliseconds 50; [K]::keybd_event(0x11, $ctrlScan, 2, [UIntPtr]::Zero) }
"sent vk=$Vk ctrl=$Ctrl to $($p.Id)"
