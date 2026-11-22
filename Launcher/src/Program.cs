using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Windows.Forms;

namespace MindnightModsLauncher
{
    internal static class Info
    {
        public const string Owner = "germaincasse";
        public const string Repo = "Mindnight-Mods";
        public const string RepoUrl = "https://github.com/" + Owner + "/" + Repo;
        public const string KofiUrl = "https://ko-fi.com/germaincasse";
        public const string SteamAppId = "667870";
        public const string GameExe = "MINDNIGHT.exe";

        public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;

        public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";

        /// <summary>Source alternative pour tester sans publier (dossier ou URL contenant manifest.json et les fichiers).</summary>
        public static readonly string Feed = Environment.GetEnvironmentVariable("MINDNIGHT_MODS_FEED");

        /// <summary>Vrai juste apres une auto-mise a jour : on ne reverifie pas la version (pas de boucle).</summary>
        public static bool JustUpdated;

        public static string ManifestUrl => string.IsNullOrEmpty(Feed)
            ? RepoUrl + "/releases/latest/download/manifest.json"
            : FeedUrl("manifest.json");

        public static string AssetUrl(string tag, string file) => string.IsNullOrEmpty(Feed)
            ? $"{RepoUrl}/releases/download/{tag}/{file}"
            : FeedUrl(file);

        private static string FeedUrl(string file) =>
            Feed.Contains("://") ? Feed.TrimEnd('/') + "/" + file : new Uri(Path.Combine(Feed, file)).AbsoluteUri;

        public static string DataDir
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string d = Path.Combine(appData, "MindnightModsLauncher");
                string legacy = Path.Combine(appData, "MindnightLauncher"); // ancien nom du launcher
                if (!Directory.Exists(d) && Directory.Exists(legacy))
                {
                    try { Directory.Move(legacy, d); } catch { }
                }
                Directory.CreateDirectory(d);
                return d;
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Info.JustUpdated = Array.IndexOf(args, "--updated") >= 0;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Updater.CleanupAfterSelfUpdate();
            Updater.RemoveOldLaunchers();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    /// <summary>Petits reglages persistants (dossier du jeu choisi a la main).</summary>
    internal static class LauncherSettings
    {
        private static string FilePath => Path.Combine(Info.DataDir, "settings.ini");

        public static string Get(string key)
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i > 0 && line.Substring(0, i).Trim() == key) return line.Substring(i + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        public static void Set(string key, string value)
        {
            try
            {
                var lines = File.Exists(FilePath) ? new System.Collections.Generic.List<string>(File.ReadAllLines(FilePath)) : new System.Collections.Generic.List<string>();
                lines.RemoveAll(l => l.StartsWith(key + "="));
                lines.Add(key + "=" + value);
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }
    }
}
