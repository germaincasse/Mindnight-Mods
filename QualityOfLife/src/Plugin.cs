using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// Version de fichier lue par le launcher pour afficher la version installee.
[assembly: System.Reflection.AssemblyVersion(QualityOfLife.ModInfo.Version)]
[assembly: System.Reflection.AssemblyFileVersion(QualityOfLife.ModInfo.Version)]

namespace QualityOfLife
{
    internal static class ModInfo
    {
        public const string Guid = "plimpton.mindnight.qualityoflife";
        public const string Name = "Quality Of Life"; // nom affiche (fichiers et dossiers : QualityOfLife)
        public const string Author = "Plimpton";
        public const string Version = "0.6.0";
        public const string RepoUrl = "https://github.com/germaincasse/Mindnight-Mods";
    }

    [BepInPlugin(ModInfo.Guid, "QualityOfLife", ModInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static string DataDir;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            DataDir = Path.Combine(Paths.ConfigPath, "QualityOfLife");
            MigrateFromDossier();
            Directory.CreateDirectory(DataDir);

            Settings.Bind(Config);
            Settings.Changed += Features.RefreshAll;

            new Harmony(ModInfo.Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"{ModInfo.Name} {ModInfo.Version} by {ModInfo.Author} loaded.");
        }

        private bool loggedUpdate;
        private float nextRequestCheck;

        /// <summary>Le mod s'appelait "Dossier" : on reprend ses reglages et ses donnees une seule fois.</summary>
        private void MigrateFromDossier()
        {
            try
            {
                string oldCfg = Path.Combine(Paths.ConfigPath, "plimpton.mindnight.dossier.cfg");
                if (File.Exists(oldCfg))
                {
                    if (!File.Exists(Config.ConfigFilePath))
                    {
                        File.Copy(oldCfg, Config.ConfigFilePath);
                        Config.Reload();
                        Log.LogInfo("Settings imported from the old Dossier mod.");
                    }
                    File.Delete(oldCfg);
                }
                string oldDir = Path.Combine(Paths.ConfigPath, "Dossier");
                if (Directory.Exists(oldDir) && !Directory.Exists(DataDir)) Directory.Move(oldDir, DataDir);
                MoveFolder(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments), "MINDNIGHT Dossier"), ExportFeature.Folder);
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Migration from Dossier failed: " + e.Message);
            }
        }

        /// <summary>Deplace le contenu d'un dossier vers un autre (fusion si les deux existent), puis supprime l'ancien.</summary>
        private static void MoveFolder(string from, string to)
        {
            if (!Directory.Exists(from)) return;
            if (!Directory.Exists(to))
            {
                Directory.Move(from, to);
                return;
            }
            foreach (var f in Directory.GetFiles(from))
            {
                string dest = Path.Combine(to, Path.GetFileName(f));
                if (!File.Exists(dest)) File.Move(f, dest);
            }
            if (Directory.GetFileSystemEntries(from).Length == 0) Directory.Delete(from);
        }

        /// <summary>Commande de test "sandbox 7 payload" (mode : default, blind, mainframe, payload).</summary>
        private static void StartTestGame(string args, bool quiet)
        {
            var parts = args.Trim().Split(' ');
            string m = parts.Length > 1 ? parts[1].ToLowerInvariant() : "default";
            string mode = m == "payload" ? Sandbox.ModePayload : m == "alphas" ? Sandbox.ModeAlphas : m == "mainframe" ? Sandbox.ModeMainframe
                : m == "blind" ? Sandbox.ModeBlind : Sandbox.ModeDefault;
            string role = parts.Length > 2 ? parts[2].ToUpperInvariant() : Sandbox.RoleRandom;
            Sandbox.LocalRole = Sandbox.RolesFor(mode).Contains(role) ? role : Sandbox.RoleRandom;
            Sandbox.Start(int.Parse(parts[0]), mode);
            Sandbox.Quiet = quiet && Sandbox.Active;
        }

        private void Update()
        {
            if (!loggedUpdate)
            {
                loggedUpdate = true;
                Log.LogInfo("Update loop running.");
            }

            // Capture a la demande par fichier (outils de test : pas besoin de donner le focus au jeu).
            bool fileRequest = false;
            if (Time.unscaledTime >= nextRequestCheck)
            {
                nextRequestCheck = Time.unscaledTime + 1f;
                // Commandes de test par fichier : screenshot | panel | sandbox | endgame
                string req = Path.Combine(DataDir, "command.request");
                if (File.Exists(req))
                {
                    string cmd = "";
                    try { cmd = File.ReadAllText(req).Trim().ToLowerInvariant(); File.Delete(req); } catch { }
                    Log.LogInfo("Test command: " + cmd);
                    if (cmd == "screenshot" || cmd == "") fileRequest = true;
                    else if (cmd == "panel") Features.Safe("cmd panel", SettingsPanel.Toggle);
                    else if (cmd == "sandbox") Features.Safe("cmd sandbox", SandboxDialog.Open);
                    else if (cmd.StartsWith("sandbox ")) Features.Safe("cmd sandbox n", () => StartTestGame(cmd.Substring(8), false));
                    else if (cmd.StartsWith("quietsandbox ")) Features.Safe("cmd quiet sandbox", () => StartTestGame(cmd.Substring(13), true));
                    else if (cmd == "endgame") Features.Safe("cmd endgame", Sandbox.EndGameNow);
                    else if (cmd == "mods") Features.Safe("cmd mods", ModsPanel.Open);
                    else if (cmd == "export") Features.Safe("cmd export", ExportFeature.Export);
                    else if (cmd == "nuke") Features.Safe("cmd nuke", () => Sandbox.ForceNuke = true);
                    else if (cmd == "dumpvh") Features.Safe("cmd dumpvh", VoteHistoryDump.Dump);
                    else if (cmd == "notestab") Features.Safe("cmd notestab", () => { var tg = Game.PM.ui.ChatControl.GetComponent<Mindnight.UI.Controls.ToggleGroup>(); tg.Buttons[tg.Buttons.Length - 1].Button.onClick.Invoke(); });
                    else if (cmd == "votes") Features.Safe("cmd votes", () => { var tg = Game.PM.ui.ChatControl.GetComponent<Mindnight.UI.Controls.ToggleGroup>(); tg.OnToggleButton(tg.Buttons[1]); });
                    else if (cmd.StartsWith("turn ")) Features.Safe("cmd turn", () => HarmonyLib.AccessTools.Method("MoreGamemodes.AlphasGame:DebugTurn")?.Invoke(null, new object[] { int.Parse(cmd.Substring(5)) }));
                    else if (cmd == "leaderboard") Features.Safe("cmd leaderboard", () =>
                        HarmonyLib.Traverse.Create(UnityEngine.Object.FindObjectOfType<Mindnight.UI.Screens.MainMenuScreen>())
                            .Field("btnLeaderboard").GetValue<UnityEngine.UI.Button>().onClick.Invoke());
                    else if (cmd == "playmenu") Features.Safe("cmd playmenu", () => Mindnight.Matchmaking.Instance?.OpenMatchingSelector());
                    else if (cmd.StartsWith("popup ")) Features.Safe("cmd popup", () => NotesPopup.Open(Game.PM.GuyArray[int.Parse(cmd.Substring(6))]));
                    else if (cmd.StartsWith("fails ")) Features.Safe("cmd fails", () => Game.PM.ui.pnlProposal.SetProposals(int.Parse(cmd.Substring(6))));
                    else if (cmd == "close") Features.Safe("cmd close", () => { NotesPopup.Close(); SettingsPanel.Close(); SandboxDialog.Close(); ModsPanel.Close(); });
                }
            }

            if (fileRequest || Input.GetKeyDown(Settings.ScreenshotKey.Value))
            {
                string dir = Path.Combine(DataDir, "screenshots");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, System.DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png");
                ScreenCapture.CaptureScreenshot(file);
                Log.LogInfo("Screenshot: " + file);
            }

            Features.Tick();
            Store.Tick();
            Toast.Tick();
        }

        private void OnApplicationQuit()
        {
            Store.SaveNow();
        }
    }
}
