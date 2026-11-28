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
        public const string Version = "8.0";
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
            Features.Safe("old session", Store.DropOld);

            Settings.Bind(Config);
            Settings.Changed += Features.RefreshAll;
            UpdateGuard.Start();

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
            Sandbox.AllowSmall = int.Parse(parts[0]) < Sandbox.MinPlayers;
            Sandbox.Start(int.Parse(parts[0]), mode);
            Sandbox.Quiet = quiet && Sandbox.Active;
        }

        /// <summary>Commande de test "click chemin" : bouton actif dont le chemin se termine par ce texte (ex. "marketscreen/buttons/redeembutton").</summary>
        /// <summary>Test : arbre du decor de la map chargee (scene du SubsceneManager), avec les composants.</summary>
        private static void DumpBackgroundScene()
        {
            var sub = Mindnight.SubsceneManager.Instance;
            if (sub == null) { Log.LogInfo("dumpbg: no background scene."); return; }
            var sb = new System.Text.StringBuilder("Background scene " + sub.gameObject.scene.name + ":\n");
            void Walk(Transform t, int depth)
            {
                if (depth > 5) return;
                sb.Append(new string(' ', depth * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)").Append(" ::");
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform) continue;
                    sb.Append(' ').Append(c.GetType().Name);
                    if (c is Canvas cv) sb.Append($"(mode={cv.renderMode} order={cv.sortingOrder} layer={cv.sortingLayerName})");
                    if (c is SpriteRenderer sr) sb.Append($"(spr={(sr.sprite != null ? sr.sprite.name : "null")} order={sr.sortingOrder} layer={sr.sortingLayerName})");
                    if (c is UnityEngine.UI.Image im) sb.Append($"(spr={(im.sprite != null ? im.sprite.name : "null")})");
                }
                if (t is RectTransform rt) sb.Append($" [aMin{rt.anchorMin} aMax{rt.anchorMax} size{rt.rect.size}]");
                else sb.Append($" [pos{t.localPosition} sc{t.localScale}]");
                sb.Append('\n');
                int n = 0;
                foreach (Transform c in t) if (n++ < 25) Walk(c, depth + 1);
            }
            foreach (var root in sub.gameObject.scene.GetRootGameObjects()) Walk(root.transform, 0);
            Log.LogInfo(sb.ToString());
        }

        private static void ClickButton(string path)
        {
            foreach (var b in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>())
            {
                if (b == null || !b.gameObject.activeInHierarchy) continue;
                string full = b.name;
                for (var t = b.transform.parent; t != null; t = t.parent) full = t.name + "/" + full;
                if (!full.ToLowerInvariant().EndsWith(path)) continue;
                Log.LogInfo("Test click: " + full);
                b.onClick.Invoke();
                return;
            }
            Log.LogWarning("Test click: no active button ends with " + path);
        }

        private void Update()
        {
            if (!loggedUpdate)
            {
                loggedUpdate = true;
                Log.LogInfo("Update loop running.");
            }
            Features.Safe("update guard", UpdateGuard.Tick);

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
                    else if (cmd == "dumppalette") Features.Safe("cmd dumppalette", () => File.WriteAllText(Path.Combine(DataDir, "skins_color_palette.csv"), Resources.Load<TextAsset>("sprites/skins/skins_color_palette")?.text ?? "not found"));
                    else if (cmd == "nuke") Features.Safe("cmd nuke", () => Sandbox.ForceNuke = true);
                    else if (cmd == "dumpvh") Features.Safe("cmd dumpvh", VoteHistoryDump.Dump);
                    else if (cmd == "dumptile") Features.Safe("cmd dumptile", () => VoteHistoryDump.DumpTransform(Mindnight.Matchmaking.Instance?.gameModeSelector?.transform.Find("QolOfflineTest")));
                    else if (cmd == "dumpplay") Features.Safe("cmd dumpplay", () => VoteHistoryDump.DumpTransform(Mindnight.Matchmaking.Instance?.gameModeSelector?.transform));
                    else if (cmd == "dumpsprites") Features.Safe("cmd dumpsprites", () => File.WriteAllLines(Path.Combine(DataDir, "sprites.txt"),
                        Resources.FindObjectsOfTypeAll<Sprite>().Select(s => $"{s.name}\t{(int)s.rect.width}x{(int)s.rect.height}\t{(s.texture != null ? s.texture.name : "")}").Distinct().OrderBy(x => x)));
                    else if (cmd == "notestab") Features.Safe("cmd notestab", () => { var tg = Game.PM.ui.ChatControl.GetComponent<Mindnight.UI.Controls.ToggleGroup>(); tg.Buttons[tg.Buttons.Length - 1].Button.onClick.Invoke(); });
                    else if (cmd == "votes") Features.Safe("cmd votes", () => { var tg = Game.PM.ui.ChatControl.GetComponent<Mindnight.UI.Controls.ToggleGroup>(); tg.OnToggleButton(tg.Buttons[1]); });
                    else if (cmd.StartsWith("turn ")) Features.Safe("cmd turn", () => HarmonyLib.AccessTools.Method("MoreGamemodes.AlphasGame:DebugTurn")?.Invoke(null, new object[] { int.Parse(cmd.Substring(5)) }));
                    else if (cmd == "leaderboard") Features.Safe("cmd leaderboard", () =>
                        HarmonyLib.Traverse.Create(UnityEngine.Object.FindObjectOfType<Mindnight.UI.Screens.MainMenuScreen>())
                            .Field("btnLeaderboard").GetValue<UnityEngine.UI.Button>().onClick.Invoke());
                    else if (cmd == "playmenu") Features.Safe("cmd playmenu", () => Mindnight.Matchmaking.Instance?.OpenMatchingSelector());
                    else if (cmd.StartsWith("tags ")) Features.Safe("cmd tags", () =>
                    {
                        var p = cmd.Split(new[] { ' ' }, 5);
                        var d = Game.Player(int.Parse(p[1]));
                        d.Tag = int.Parse(p[2]);
                        d.Traits = int.Parse(p[3]);
                        if (p.Length > 4) d.Notes = p[4];
                        PlayersFeature.UpdateBadge(Game.PM.GuyArray[int.Parse(p[1])]);
                    });
                    else if (cmd.StartsWith("popup ")) Features.Safe("cmd popup", () => NotesPopup.Open(Game.PM.GuyArray[int.Parse(cmd.Substring(6))]));
                    else if (cmd.StartsWith("fails ")) Features.Safe("cmd fails", () => Game.PM.ui.pnlProposal.SetProposals(int.Parse(cmd.Substring(6))));
                    else if (cmd.StartsWith("chatsize ")) Features.Safe("cmd chatsize", () => { var p = cmd.Substring(9).Split(' '); ChatResize.SetSize(new Vector2(float.Parse(p[0]), float.Parse(p[1]))); ChatResize.SaveSize(); });
                    else if (cmd == "mgcheck") Features.Safe("cmd mgcheck", () =>
                    {
                        var names = Resources.FindObjectsOfTypeAll<RectTransform>().Where(t => t.gameObject.scene.IsValid() && t.name.StartsWith("Mg")).Select(t => t.name + (t.gameObject.activeInHierarchy ? "" : "(off)")).ToList();
                        var items = Game.PM?.ui?.pnlPlayerInfo?.Items;
                        Log.LogInfo($"MG check: mode {MoreGamemodesLink.Mode ?? "none"}, objects [{string.Join(", ", names.ToArray())}], role '{(items != null && items.Count > 0 ? items[0].txtRole.text : "?")}'");
                    });
                    else if (cmd.StartsWith("seat ")) Features.Safe("cmd seat", () =>
                    {
                        var p = cmd.Substring(5).Split(' ');
                        var inv = System.Globalization.CultureInfo.InvariantCulture;
                        AccessTools.TypeByName("MoreGamemodes.SeatMove")?.GetMethod("DebugSend", AccessTools.all)?.Invoke(null, new object[] { float.Parse(p[0], inv), float.Parse(p[1], inv) });
                    });
                    else if (cmd == "seatback") Features.Safe("cmd seatback", () => GameObject.Find("MgSeatBack")?.GetComponent<UnityEngine.UI.Button>()?.onClick.Invoke());
                    else if (cmd == "rules") Features.Safe("cmd rules", () => TournamentPanel.Open(false));
                    else if (cmd == "rulesguest") Features.Safe("cmd rules guest", () => TournamentPanel.Open(true));
                    else if (cmd == "clicktest") Features.Safe("cmd clicktest", () =>
                    {
                        SandboxDialog.Open();
                        var panel = Overlay.Root.Find("QolSandboxDialog/Panel");
                        var handler = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IPointerClickHandler>(panel.gameObject);
                        Log.LogInfo("Click test: a click in the offline dialog frame goes to " + (handler != null ? handler.name : "nothing"));
                    });
                    else if (cmd.StartsWith("bans "))Features.Safe("cmd bans", () => Tournament.HostBans.Value = int.Parse(cmd.Substring(5)));
                    else if (cmd.StartsWith("timelimit ")) Features.Safe("cmd timelimit", () => TimeLimit.SetActive(int.Parse(cmd.Substring(10))));
                    else if (cmd.StartsWith("elapsed ")) Features.Safe("cmd elapsed", () => Game.S.StartUtcTicks = System.DateTime.UtcNow.AddSeconds(-double.Parse(cmd.Substring(8), System.Globalization.CultureInfo.InvariantCulture)).Ticks);
                    else if (cmd.StartsWith("click ")) Features.Safe("cmd click", () => ClickButton(cmd.Substring(6)));
                    else if (cmd.StartsWith("dumpname ")) Features.Safe("cmd dumpname", () => VoteHistoryDump.DumpTransform(Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t => t.gameObject.scene.IsValid() && t.name.ToLowerInvariant() == cmd.Substring(9))));
                    else if (cmd == "dumpbg") Features.Safe("cmd dumpbg", DumpBackgroundScene);
                    else if (cmd.StartsWith("badgetest ")) Features.Safe("cmd badgetest", () => ModBadges.OnLobbyMessage(new Mindnight.Packets.Serverbound.LobbyMessagePacket
                    {
                        Message = cmd.StartsWith("badgetest mg ") ? "[PlimpMods] More Game Modes 2.3" : ModBadges.Message(),
                        Sender = new Mindnight.Packets.Clientbound.LobbyPlayer { Nickname = cmd.Substring(cmd.LastIndexOf(' ') + 1) },
                    }));
                    else if (cmd == "lobbyprivate") Features.Safe("cmd lobbyprivate", () =>
                        Traverse.Create(UnityEngine.Object.FindObjectOfType<Mindnight.UI.Screens.CustomGameScreen>()).Field("drpVisibility").GetValue<UnityEngine.UI.Dropdown>().value = 0);
                    else if (cmd.StartsWith("testmap ")) Features.Safe("cmd testmap", () => Sandbox.TestMap = (Map)int.Parse(cmd.Substring(8)));
                    else if (cmd == "godmap") Features.Safe("cmd godmap", () => { var f = AccessTools.Field(AccessTools.TypeByName("MoreGamemodes.CustomMaps"), "DebugForce"); f?.SetValue(null, !(bool)f.GetValue(null)); Log.LogInfo("godmap: " + f?.GetValue(null)); });
                    else if (cmd == "favorites") Features.Safe("cmd favorites", () => FavoritesPopup.Toggle(null));
                    else if (cmd.StartsWith("foldnode ")) Features.Safe("cmd foldnode", () => AccessTools.Method(typeof(VoteHistoryView), "ToggleNode").Invoke(null, new object[] { int.Parse(cmd.Substring(9)) }));
                    else if (cmd == "loadshot") LoadingTip.DebugCapture = true;
                    else if (cmd == "fakeoutdated") Features.Safe("cmd fakeoutdated", () => UpdateGuard.Show(new System.Collections.Generic.List<string> { "Quality Of Life v" + ModInfo.Version + " (latest: v9.9.9)" }));
                    else if (cmd == "leave") Features.Safe("cmd leave", () => Mindnight.PlayManager.Instance?.BackToMainMenu());
                    else if (cmd == "chatinfo") Features.Safe("cmd chatinfo", ChatResize.LogInfo);
                    else if (cmd == "chatreset") Features.Safe("cmd chatreset", ChatResize.ResetSize);
                    else if (cmd == "chattoggle") Features.Safe("cmd chattoggle", () => Settings.ChatResize.Value = !Settings.ChatResize.Value);
                    else if (cmd == "close") Features.Safe("cmd close", () => { NotesPopup.Close(); SettingsPanel.Close(); SandboxDialog.Close(); ModsPanel.Close(); TournamentPanel.Close(); });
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
