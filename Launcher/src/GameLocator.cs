using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MindnightModsLauncher
{
    /// <summary>
    /// Trouve le dossier d'installation de MINDNIGHT. Dans l'ordre : dossier choisi a la main,
    /// bibliotheques Steam (registre + libraryfolders.vdf, ancien et nouveau format), cle de
    /// desinstallation Steam du jeu, jeu en cours d'execution, emplacements Steam courants sur chaque disque.
    /// </summary>
    internal static class GameLocator
    {
        public static bool IsGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, Info.GameExe));

        public static string Find()
        {
            foreach (var dir in Candidates())
            {
                try
                {
                    if (IsGameDir(dir)) return Path.GetFullPath(dir);
                }
                catch { }
            }
            return null;
        }

        private static IEnumerable<string> Candidates()
        {
            yield return LauncherSettings.Get("GameDir");

            foreach (var lib in SteamLibraries())
            {
                string manifest = Path.Combine(lib, "steamapps", "appmanifest_" + Info.SteamAppId + ".acf");
                string installDir = "MINDNIGHT";
                if (File.Exists(manifest))
                {
                    var m = Regex.Match(SafeRead(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success) installDir = m.Groups[1].Value;
                }
                yield return Path.Combine(lib, "steamapps", "common", installDir);
            }

            // Cle de desinstallation creee par Steam pour chaque jeu
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                yield return RegValue(RegistryHive.LocalMachine, view, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App " + Info.SteamAppId, "InstallLocation");

            // Le jeu tourne deja : on prend son chemin
            string running = null;
            try
            {
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Info.GameExe)))
                {
                    running = Path.GetDirectoryName(p.MainModule.FileName);
                    break;
                }
            }
            catch { }
            yield return running;

            // Emplacements courants sur chaque disque
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed) continue;
                string d = drive.RootDirectory.FullName;
                foreach (var rel in new[]
                {
                    @"SteamLibrary", @"Steam", @"Program Files (x86)\Steam", @"Program Files\Steam",
                    @"Games\Steam", @"Games\SteamLibrary", @"Jeux\Steam", @"Jeux\SteamLibrary",
                })
                    yield return Path.Combine(d, rel, "steamapps", "common", "MINDNIGHT");
            }
        }

        public static string SteamPath()
        {
            string[] tries =
            {
                RegValue(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Valve\Steam", "SteamPath"),
                RegValue(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath"),
                RegValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Valve\Steam", "InstallPath"),
                RegValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            };
            foreach (var p in tries)
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p.Replace('/', '\\');
            return null;
        }

        private static IEnumerable<string> SteamLibraries()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string steam = SteamPath();
            if (steam == null) yield break;
            if (seen.Add(steam)) yield return steam;

            foreach (var vdf in new[] { Path.Combine(steam, "steamapps", "libraryfolders.vdf"), Path.Combine(steam, "config", "libraryfolders.vdf") })
            {
                if (!File.Exists(vdf)) continue;
                string text = SafeRead(vdf);
                // Format actuel : "path" "D:\\SteamLibrary" ; ancien format : "1" "D:\\SteamLibrary"
                foreach (Match m in Regex.Matches(text, "\"(?:path|\\d+)\"\\s+\"([A-Za-z]:[^\"]+)\""))
                {
                    string p = m.Groups[1].Value.Replace("\\\\", "\\");
                    if (Directory.Exists(p) && seen.Add(p)) yield return p;
                }
            }
        }

        private static string RegValue(RegistryHive hive, RegistryView view, string key, string name)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var k = root.OpenSubKey(key))
                    return k?.GetValue(name) as string;
            }
            catch
            {
                return null;
            }
        }

        private static string SafeRead(string path)
        {
            try { return File.ReadAllText(path); } catch { return ""; }
        }
    }
}
