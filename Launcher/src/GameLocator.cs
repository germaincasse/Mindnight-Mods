using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MindnightLauncher
{
    /// <summary>Trouve le dossier d'installation de MINDNIGHT via les bibliotheques Steam.</summary>
    internal static class GameLocator
    {
        public static bool IsGameDir(string dir) =>
            !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, Info.GameExe));

        public static string Find()
        {
            string saved = LauncherSettings.Get("GameDir");
            if (IsGameDir(saved)) return saved;

            foreach (var lib in SteamLibraries())
            {
                string manifest = Path.Combine(lib, "steamapps", "appmanifest_" + Info.SteamAppId + ".acf");
                string installDir = "MINDNIGHT";
                if (File.Exists(manifest))
                {
                    var m = Regex.Match(File.ReadAllText(manifest), "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success) installDir = m.Groups[1].Value;
                }
                string dir = Path.Combine(lib, "steamapps", "common", installDir);
                if (IsGameDir(dir)) return dir;
            }
            return null;
        }

        public static string SteamPath()
        {
            foreach (var (root, key, value) in new[]
            {
                (Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                (Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            })
            {
                try
                {
                    using (var k = root.OpenSubKey(key))
                    {
                        if (k?.GetValue(value) is string p && Directory.Exists(p)) return p.Replace('/', '\\');
                    }
                }
                catch { }
            }
            return null;
        }

        private static IEnumerable<string> SteamLibraries()
        {
            var seen = new HashSet<string>();
            string steam = SteamPath();
            if (steam != null)
            {
                if (seen.Add(steam.ToLowerInvariant())) yield return steam;
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(p) && seen.Add(p.ToLowerInvariant())) yield return p;
                    }
                }
            }
            string def = @"C:\Program Files (x86)\Steam";
            if (Directory.Exists(def) && seen.Add(def.ToLowerInvariant())) yield return def;
        }
    }
}
