using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MindnightModsLauncher
{
    internal class ModEntry
    {
        public string Id;
        public string Name;
        public string Author;
        public string Version;
        public string File;
        /// <summary>Nom du fichier dans la release (versionne), si different du nom installe (File).</summary>
        public string Asset;
        public string Folder;
        public string Sha256;
        public string Description;
        public string Changes;
        /// <summary>Coche par defaut dans le launcher.</summary>
        public bool DefaultOn = true;
    }

    /// <summary>Mods geres par le launcher, affiches meme sans connexion ou avant la premiere release.</summary>
    internal static class KnownMods
    {
        public static readonly ModEntry[] All =
        {
            new ModEntry
            {
                Id = "QualityOfLife", Name = "Quality Of Life", Author = "Plimpton",
                File = "QualityOfLife.dll", Folder = "QualityOfLife",
                Description = "Notes, tags, hammer, flags, chat tools",
            },
            new ModEntry
            {
                Id = "MoreGamemodes", Name = "More Game Modes", Author = "Plimpton",
                File = "MoreGamemodes.dll", Folder = "MoreGamemodes",
                Description = "Payload and Alphas game modes (all players need it)",
            },
        };

        /// <summary>
        /// Mods renommes (ancien id -> nouveau) : l'ancien id n'est plus jamais installe (meme s'il figure dans le
        /// manifeste d'une ancienne release) et le reglage ModOff.ancien est repris sous le nouveau nom.
        /// </summary>
        public static readonly Dictionary<string, string> Renamed = new Dictionary<string, string>
        {
            ["Payload"] = "MoreGamemodes",
        };

        public static ModEntry Find(string id)
        {
            foreach (var m in All) if (m.Id == id) return m;
            return null;
        }
    }

    /// <summary>manifest.json publie avec chaque release GitHub.</summary>
    internal class Manifest
    {
        public string Tag;
        public string Date;
        public string LauncherVersion;
        public string LauncherFile;
        public string LauncherSha256;
        public string BepInExVersion;
        public string BepInExUrl;
        public string BepInExSha256;
        public List<ModEntry> Mods = new List<ModEntry>();
        /// <summary>Chemins (relatifs a BepInEx/plugins) d'anciens fichiers a supprimer, ex. un mod renomme.</summary>
        public List<string> Obsolete = new List<string>();

        public static Manifest Parse(string json)
        {
            var o = MiniJson.Read(json) as Dictionary<string, object>;
            if (o == null) throw new FormatException("invalid manifest");
            var m = new Manifest { Tag = MiniJson.Str(o, "tag"), Date = MiniJson.Str(o, "date") };
            if (o.TryGetValue("launcher", out var l) && l is Dictionary<string, object> ld)
            {
                m.LauncherVersion = MiniJson.Str(ld, "version");
                m.LauncherFile = MiniJson.Str(ld, "file");
                m.LauncherSha256 = MiniJson.Str(ld, "sha256");
            }
            if (o.TryGetValue("bepinex", out var b) && b is Dictionary<string, object> bd)
            {
                m.BepInExVersion = MiniJson.Str(bd, "version");
                m.BepInExUrl = MiniJson.Str(bd, "url");
                m.BepInExSha256 = MiniJson.Str(bd, "sha256");
            }
            foreach (var item in MiniJson.List(o, "mods"))
            {
                if (!(item is Dictionary<string, object> md)) continue;
                string id = MiniJson.Str(md, "id");
                if (id != null && KnownMods.Renamed.ContainsKey(id)) continue; // ancien mod renomme (ex. Payload)
                m.Mods.Add(new ModEntry
                {
                    Id = id,
                    Name = MiniJson.Str(md, "name"),
                    Author = MiniJson.Str(md, "author"),
                    Version = MiniJson.Str(md, "version"),
                    File = MiniJson.Str(md, "file"),
                    Asset = MiniJson.Str(md, "asset"),
                    Folder = MiniJson.Str(md, "folder"),
                    Sha256 = MiniJson.Str(md, "sha256"),
                    Description = MiniJson.Str(md, "description"),
                    Changes = MiniJson.Str(md, "changes"),
                });
            }
            foreach (var item in MiniJson.List(o, "obsolete"))
                if (item is string s && s.Length > 0) m.Obsolete.Add(s);
            return m;
        }
    }

    /// <summary>Telechargements depuis les releases GitHub, verification SHA-256, installation.</summary>
    internal static class Updater
    {
        public delegate void Progress(string text, float fraction);

        private static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

        private static WebClient Client()
        {
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "PlimpMods/" + Info.VersionText;
            return wc;
        }

        /// <summary>Delai maximal de la verification des mises a jour (connexion et lecture).</summary>
        public const int ManifestTimeoutMs = 10000;

        /// <summary>Lit le manifeste de la derniere version ; abandonne au bout de 10 secondes sans reponse.</summary>
        public static Manifest FetchManifest()
        {
            var req = WebRequest.Create(Info.ManifestUrl);
            req.Timeout = ManifestTimeoutMs;
            if (req is HttpWebRequest http)
            {
                http.UserAgent = "PlimpMods/" + Info.VersionText;
                http.ReadWriteTimeout = ManifestTimeoutMs;
            }
            using (var resp = req.GetResponse())
            using (var reader = new StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8))
                return Manifest.Parse(reader.ReadToEnd());
        }

        /// <summary>
        /// Le joueur lance avec des mods peut-etre en retard (mise a jour ratee, avertissement accepte) : Quality Of Life
        /// ne bloque pas cette partie-la (fichier date, valable quelques minutes).
        /// </summary>
        public static void AllowOutdatedLaunch(string gameDir)
        {
            try
            {
                string dir = Path.Combine(gameDir, "BepInEx", "config", "QualityOfLife");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "outdated-ok.txt"), DateTime.UtcNow.Ticks.ToString());
            }
            catch { }
        }

        public static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Telecharge url vers dest (via un fichier temporaire) et verifie l'empreinte si fournie.</summary>
        public static void Download(string url, string dest, string expectedSha, string label, Progress progress)
        {
            string tmp = dest + ".download";
            var req = WebRequest.Create(url);
            if (req is HttpWebRequest http) http.UserAgent = "PlimpMods/" + Info.VersionText;
            req.Timeout = 30000;
            using (var resp = req.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var output = File.Create(tmp))
            {
                long total = resp.ContentLength;
                long done = 0;
                var buf = new byte[81920];
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    output.Write(buf, 0, n);
                    done += n;
                    progress?.Invoke(label, total > 0 ? (float)done / total : -1f);
                }
            }
            if (!string.IsNullOrEmpty(expectedSha) && !string.Equals(Sha256(tmp), expectedSha, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(tmp);
                throw new InvalidDataException("Downloaded file is corrupted (checksum mismatch): " + Path.GetFileName(dest));
            }
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
        }

        // ------------------------------------------------------------------ launcher

        public static bool LauncherNeedsUpdate(Manifest m) =>
            !Info.JustUpdated && !string.IsNullOrEmpty(m.LauncherVersion) && Version.TryParse(m.LauncherVersion, out var v) && v > Info.Version;

        /// <summary>Telecharge le nouveau launcher, remplace l'exe en cours (renomme en .old) et le relance.</summary>
        public static void SelfUpdate(Manifest m, Progress progress)
        {
            string exe = ExePath;
            string fresh = exe + ".new";
            Download(Info.AssetUrl(m.Tag, m.LauncherFile), fresh, m.LauncherSha256, "Updating launcher to v" + m.LauncherVersion, progress);
            string old = exe + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            File.Move(fresh, exe);
            Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
        }

        /// <summary>Noms de produit du launcher : l'actuel et l'ancien (avant PlimpMods 1.6.0).</summary>
        private static readonly string[] LauncherProductNames = { "PlimpMods", "MINDNIGHT Mods Launcher" };

        /// <summary>
        /// Supprime les anciennes copies du launcher posees a cote de celui-ci (ex. "PlimpMods (1).exe" d'un ancien
        /// telechargement, ou les anciens noms MindnightModsLauncher*.exe et MindnightLauncher.exe), si elles sont plus anciennes.
        /// </summary>
        public static int RemoveOldLaunchers()
        {
            int removed = 0;
            try
            {
                string self = Path.GetFullPath(ExePath);
                string dir = Path.GetDirectoryName(self);
                foreach (var pattern in new[] { "PlimpMods*.exe", "MindnightModsLauncher*.exe", "MindnightLauncher*.exe" })
                {
                    foreach (var f in Directory.GetFiles(dir, pattern))
                    {
                        if (string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            var info = FileVersionInfo.GetVersionInfo(f);
                            if (Array.IndexOf(LauncherProductNames, info.ProductName) < 0 && !Path.GetFileName(f).StartsWith("MindnightLauncher", StringComparison.OrdinalIgnoreCase)) continue;
                            if (Version.TryParse(info.FileVersion, out var v) && v >= Info.Version) continue; // plus recente : on n'y touche pas
                            File.Delete(f);
                            removed++;
                        }
                        catch { } // en cours d'utilisation ou protegee : tant pis
                    }
                }
                foreach (var pattern in new[] { "PlimpMods*.exe.new", "MindnightModsLauncher*.exe.new" })
                    foreach (var leftover in Directory.GetFiles(dir, pattern))
                        try { File.Delete(leftover); removed++; } catch { }
            }
            catch { }
            return removed;
        }

        public static void CleanupAfterSelfUpdate()
        {
            try
            {
                string old = ExePath + ".old";
                if (!File.Exists(old)) return;
                for (int i = 0; i < 20; i++)
                {
                    try { File.Delete(old); return; }
                    catch { System.Threading.Thread.Sleep(150); }
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ BepInEx et mods

        public static bool IsGameRunning() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Info.GameExe)).Length > 0;

        public static bool BepInExInstalled(string gameDir) =>
            File.Exists(Path.Combine(gameDir, "winhttp.dll")) && File.Exists(Path.Combine(gameDir, "BepInEx", "core", "BepInEx.dll"));

        public static void InstallBepInEx(string gameDir, Manifest m, Progress progress)
        {
            string zip = Path.Combine(Path.GetTempPath(), "MindnightModsLauncher_BepInEx.zip");
            Download(m.BepInExUrl, zip, m.BepInExSha256, "Installing BepInEx " + m.BepInExVersion, progress);
            ExtractIntoGame(gameDir, zip);
            File.Delete(zip);
        }

        private static void ExtractIntoGame(string gameDir, string zip)
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                string root = Path.GetFullPath(gameDir);
                foreach (var entry in archive.Entries)
                {
                    string target = Path.GetFullPath(Path.Combine(gameDir, entry.FullName));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // pas d'ecriture hors du dossier du jeu
                    if (entry.FullName.EndsWith("/"))
                    {
                        Directory.CreateDirectory(target);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, true);
                }
            }
        }

        // ------------------------------------------------------------------ copie embarquee (sans GitHub)

        private static byte[] Resource(string name)
        {
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static readonly Dictionary<string, string> bundledVersions = new Dictionary<string, string>();

        /// <summary>Version du mod embarque dans le launcher (une par mod), ou null s'il n'y en a pas.</summary>
        public static string BundledModVersion(ModEntry mod)
        {
            if (bundledVersions.TryGetValue(mod.Id, out var known)) return known.Length == 0 ? null : known;
            string version = "";
            var dll = Resource("bundle." + mod.File);
            if (dll != null)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "MindnightModsLauncher_" + mod.File);
                try
                {
                    File.WriteAllBytes(tmp, dll);
                    version = FileVersionInfo.GetVersionInfo(tmp).FileVersion ?? "";
                }
                catch { }
                finally { try { File.Delete(tmp); } catch { } }
            }
            bundledVersions[mod.Id] = version;
            return version.Length == 0 ? null : version;
        }

        public static bool IsOlder(string installed, string other) =>
            installed == null || (Version.TryParse(installed, out var a) && Version.TryParse(other, out var b) && a < b);

        /// <summary>
        /// Sans GitHub : installe BepInEx et les mods coches depuis la copie embarquee dans le launcher
        /// (jamais de retour en arriere si une version plus recente est deja installee).
        /// </summary>
        public static int InstallBundled(string gameDir, Progress progress)
        {
            int n = 0;
            if (!BepInExInstalled(gameDir))
            {
                var zip = Resource("bundle.BepInEx.zip");
                if (zip == null) return 0;
                progress?.Invoke("Installing BepInEx", -1f);
                string tmp = Path.Combine(Path.GetTempPath(), "MindnightModsLauncher_BepInEx.zip");
                File.WriteAllBytes(tmp, zip);
                ExtractIntoGame(gameDir, tmp);
                File.Delete(tmp);
                SetModsEnabled(gameDir, true);
                n++;
            }
            foreach (var mod in KnownMods.All)
            {
                if (!ModWanted(mod)) continue;
                var dll = Resource("bundle." + mod.File);
                string version = BundledModVersion(mod);
                if (dll == null || version == null) continue;
                string dest = ModPath(gameDir, mod);
                if (File.Exists(dest) && !IsOlder(InstalledModVersion(gameDir, mod), version)) continue;
                progress?.Invoke($"Installing {mod.Name} v{version}", -1f);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, dll);
                n++;
            }
            return n;
        }

        public static string ModPath(string gameDir, ModEntry mod) =>
            Path.Combine(gameDir, "BepInEx", "plugins", string.IsNullOrEmpty(mod.Folder) ? mod.Id : mod.Folder, mod.File);

        /// <summary>Mod decoche dans le launcher : sa DLL est renommee en .disabled (BepInEx ne charge que les .dll).</summary>
        public static string DisabledPath(string gameDir, ModEntry mod) => ModPath(gameDir, mod) + ".disabled";

        public static bool ModWanted(ModEntry mod)
        {
            string v = LauncherSettings.Get("ModOff." + mod.Id);
            if (v == null) return (KnownMods.Find(mod.Id) ?? mod).DefaultOn;
            return v != "1";
        }

        // ------------------------------------------------------------------ desinstallation complete

        /// <summary>Fichiers poses par BepInEx a la racine du jeu (contenu de son archive officielle).</summary>
        private static readonly string[] BepInExRootFiles = { "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt" };

        /// <summary>
        /// Retire BepInEx et tous les mods du dossier du jeu (le jeu redevient vanilla). Les exports de parties
        /// dans Documents ne sont pas touches.
        /// </summary>
        public static void UninstallAll(string gameDir)
        {
            string bep = Path.Combine(gameDir, "BepInEx");
            if (Directory.Exists(bep)) Directory.Delete(bep, true);
            foreach (var f in BepInExRootFiles)
            {
                string p = Path.Combine(gameDir, f);
                if (File.Exists(p)) File.Delete(p);
            }
            foreach (var m in KnownMods.All) LauncherSettings.Set("ModOff." + m.Id, "1");
            LauncherSettings.Set("Uninstalled", "1");
        }

        // ------------------------------------------------------------------ reglages des mods

        /// <summary>
        /// Fichiers de reglages des mods : BepInEx/config/plimpton.mindnight.*.cfg (un par mod qui en a). Ni BepInEx.cfg,
        /// ni les donnees des mods rangees dans les sous-dossiers (BepInEx/config/QualityOfLife : notes, caches, captures).
        /// </summary>
        public static List<string> ModSettingsFiles(string gameDir)
        {
            var files = new List<string>();
            string dir = Path.Combine(gameDir, "BepInEx", "config");
            if (!Directory.Exists(dir)) return files;
            foreach (var f in Directory.GetFiles(dir, "plimpton.mindnight.*.cfg", SearchOption.TopDirectoryOnly))
                if (f.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)) files.Add(f); // "*.cfg" accepte aussi ".cfgxyz" sous Windows
            return files;
        }

        /// <summary>Supprime les reglages des mods : chaque mod les recree avec ses valeurs par defaut au prochain lancement du jeu.</summary>
        public static int ResetModSettings(string gameDir)
        {
            var files = ModSettingsFiles(gameDir);
            foreach (var f in files) File.Delete(f);
            return files.Count;
        }

        public static bool Uninstalled => LauncherSettings.Get("Uninstalled") == "1";

        public static void ClearUninstalled() => LauncherSettings.Set("Uninstalled", "0");

        /// <summary>Retient le choix du joueur et met la DLL en place, ou de cote.</summary>
        public static void ApplyModChoice(string gameDir, ModEntry mod, bool on)
        {
            LauncherSettings.Set("ModOff." + mod.Id, on ? "0" : "1");
            string dll = ModPath(gameDir, mod), off = DisabledPath(gameDir, mod);
            if (on)
            {
                if (!File.Exists(off)) return;
                if (File.Exists(dll)) File.Delete(off);
                else File.Move(off, dll);
            }
            else if (File.Exists(dll))
            {
                if (File.Exists(off)) File.Delete(off);
                File.Move(dll, off);
            }
        }

        public static bool ModUpToDate(string gameDir, ModEntry mod)
        {
            string p = ModPath(gameDir, mod);
            return File.Exists(p) && string.Equals(Sha256(p), mod.Sha256, StringComparison.OrdinalIgnoreCase);
        }

        public static void InstallMod(string gameDir, Manifest m, ModEntry mod, Progress progress)
        {
            string dest = ModPath(gameDir, mod);
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            string asset = string.IsNullOrEmpty(mod.Asset) ? mod.File : mod.Asset;
            Download(Info.AssetUrl(m.Tag, asset), dest, mod.Sha256, $"Updating {mod.Name} to v{mod.Version}", progress);
        }

        /// <summary>Supprime les anciens fichiers listes par le manifeste (et leur dossier s'il devient vide).</summary>
        /// <summary>Anciens fichiers de mods connus du launcher ("Dossier" renomme QualityOfLife, "Payload" renomme MoreGamemodes).</summary>
        public static readonly string[] KnownObsolete =
        {
            "Dossier/Dossier.dll",
            "Payload/Payload.dll", "Payload/Payload.dll.disabled", "Payload/Payload.dll.download",
        };

        /// <summary>
        /// Nettoie les restes d'anciennes versions dans BepInEx/plugins : anciens mods renommes, telechargements
        /// interrompus (.download), anciennes DLL desactivees alors que le mod est active.
        /// </summary>
        public static int CleanupOldFiles(string gameDir, Manifest m)
        {
            int removed = 0;
            string plugins = Path.GetFullPath(Path.Combine(gameDir, "BepInEx", "plugins"));
            if (!Directory.Exists(plugins)) return 0;
            var obsolete = new List<string>(KnownObsolete);
            if (m != null) obsolete.AddRange(m.Obsolete);
            foreach (var rel in obsolete)
            {
                string p = Path.GetFullPath(Path.Combine(plugins, rel));
                if (!p.StartsWith(plugins, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (File.Exists(p)) { File.Delete(p); removed++; }
                    string dir = Path.GetDirectoryName(p);
                    if (dir != plugins && Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
                }
                catch { }
            }
            try
            {
                foreach (var f in Directory.GetFiles(plugins, "*.download", SearchOption.AllDirectories))
                    try { File.Delete(f); removed++; } catch { }
            }
            catch { }
            foreach (var mod in KnownMods.All)
            {
                string dll = ModPath(gameDir, mod), off = DisabledPath(gameDir, mod);
                if (File.Exists(dll) && File.Exists(off)) try { File.Delete(off); removed++; } catch { }
            }
            return removed;
        }

        public static int RemoveObsolete(string gameDir, Manifest m)
        {
            int removed = 0;
            string plugins = Path.GetFullPath(Path.Combine(gameDir, "BepInEx", "plugins"));
            foreach (var rel in m.Obsolete)
            {
                string p = Path.GetFullPath(Path.Combine(plugins, rel));
                if (!p.StartsWith(plugins, StringComparison.OrdinalIgnoreCase) || !File.Exists(p)) continue;
                File.Delete(p);
                removed++;
                string dir = Path.GetDirectoryName(p);
                if (dir != plugins && Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
            }
            return removed;
        }

        /// <summary>Version du mod installe (version de fichier de la DLL), ou null.</summary>
        public static string InstalledModVersion(string gameDir, ModEntry mod)
        {
            string p = ModPath(gameDir, mod);
            if (!File.Exists(p)) p = DisabledPath(gameDir, mod);
            if (!File.Exists(p)) return null;
            try
            {
                string v = FileVersionInfo.GetVersionInfo(p).FileVersion;
                return string.IsNullOrEmpty(v) ? "?" : v;
            }
            catch { return "?"; }
        }

        // ------------------------------------------------------------------ activation (doorstop)

        private static string DoorstopIni(string gameDir) => Path.Combine(gameDir, "doorstop_config.ini");

        public static bool ModsEnabled(string gameDir)
        {
            string ini = DoorstopIni(gameDir);
            if (!File.Exists(ini)) return true;
            var m = Regex.Match(File.ReadAllText(ini), @"^\s*enabled\s*=\s*(\w+)", RegexOptions.Multiline);
            return !m.Success || !m.Groups[1].Value.Equals("false", StringComparison.OrdinalIgnoreCase);
        }

        public static void SetModsEnabled(string gameDir, bool enabled)
        {
            string ini = DoorstopIni(gameDir);
            if (!File.Exists(ini)) return;
            string text = File.ReadAllText(ini);
            text = Regex.Replace(text, @"^(\s*enabled\s*=\s*)\w+", "${1}" + (enabled ? "true" : "false"), RegexOptions.Multiline);
            File.WriteAllText(ini, text);
        }
    }
}
