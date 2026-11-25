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
        /// <summary>Page de telechargement (et adresse des mises a jour).</summary>
        public const string SiteUrl = "https://plimpmods.pages.dev";
        public const string KofiUrl = "https://ko-fi.com/germaincasse";
        public const string SteamAppId = "667870";
        public const string GameExe = "MINDNIGHT.exe";

        public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;

        public static string VersionText => Version.Build > 0 ? $"{Version.Major}.{Version.Minor}.{Version.Build}" : $"{Version.Major}.{Version.Minor}";

        /// <summary>
        /// Adresse de publication des mises a jour : un dossier web contenant manifest.json et les fichiers de dist/.
        /// Vide : les releases GitHub du repo. Meme adresse que UpdateGuard.Feed dans Quality Of Life.
        /// </summary>
        public const string DefaultFeed = "https://plimpmods.pages.dev";

        /// <summary>Source des mises a jour (la variable MINDNIGHT_MODS_FEED permet de tester sans publier : dossier ou URL).</summary>
        public static readonly string Feed = Environment.GetEnvironmentVariable("MINDNIGHT_MODS_FEED") is string env && env.Length > 0 ? env : DefaultFeed;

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
            LauncherSettings.MigrateRenamedMods();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    /// <summary>
    /// Petits reglages persistants (dossier du jeu choisi a la main, ModOff.Id=0|1 par mod). Le panneau des mods de
    /// Quality Of Life ecrit aussi les ModOff.Id dans ce fichier depuis le jeu : il est relu a chaque acces, sans cache.
    /// </summary>
    internal static class LauncherSettings
    {
        private static string FilePath => Path.Combine(Info.DataDir, "settings.ini");

        private static bool IsKey(string line, string key)
        {
            int i = line.IndexOf('=');
            return i > 0 && line.Substring(0, i).Trim() == key;
        }

        public static string Get(string key)
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                foreach (var line in File.ReadAllLines(FilePath))
                    if (IsKey(line, key)) return line.Substring(line.IndexOf('=') + 1).Trim();
            }
            catch { }
            return null;
        }

        public static void Set(string key, string value)
        {
            try
            {
                var lines = File.Exists(FilePath) ? new System.Collections.Generic.List<string>(File.ReadAllLines(FilePath)) : new System.Collections.Generic.List<string>();
                lines.RemoveAll(l => IsKey(l, key));
                lines.Add(key + "=" + value);
                File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }

        public static void Remove(string key)
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var lines = new System.Collections.Generic.List<string>(File.ReadAllLines(FilePath));
                if (lines.RemoveAll(l => IsKey(l, key)) > 0) File.WriteAllLines(FilePath, lines);
            }
            catch { }
        }

        /// <summary>Mod renomme (ex. Payload -> MoreGamemodes) : son choix coche / decoche passe sous le nouveau nom.</summary>
        public static void MigrateRenamedMods()
        {
            foreach (var r in KnownMods.Renamed)
            {
                string old = Get("ModOff." + r.Key);
                if (old == null) continue;
                if (Get("ModOff." + r.Value) == null) Set("ModOff." + r.Value, old);
                Remove("ModOff." + r.Key);
            }
        }
    }
}
