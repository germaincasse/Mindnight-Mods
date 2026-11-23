using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Chat;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Mods que l'hote peut interdire (bit de chaque mod dans les messages, a ne jamais changer). More Gamemodes n'en fait
    /// pas partie : il n'agit que si le lobby joue un de ses modes.
    /// </summary>
    internal enum ModBan { OtherMods = 1 }

    /// <summary>
    /// Regles de tournoi : l'hote d'un lobby custom choisit les fonctions de Quality Of Life interdites, et peut couper les
    /// mods qui ne font pas partie de PlimpMods
    /// (bouton QoL RULES du lobby). Ses choix partent dans des messages codes invisibles : dans le chat du lobby a chaque
    /// changement (les autres joueurs les voient en lecture seule), puis dans celui de la partie a son debut. Le mod de
    /// chaque joueur coupe alors ces fonctions et ces mods jusqu'a la fin de la partie. Les drapeaux ne sont pas
    /// concernes : ils ne montrent que des pseudos deja affiches en clair. Les regles s'exportent dans un fichier.
    /// </summary>
    internal static class Tournament
    {
        public const string Prefix = "[QOL] ";
        private const byte KindRules = 1;
        private static readonly QolCodec codec = new QolCodec(Prefix, "REDACTED", KindRules);

        private const string MoreGamemodesGuid = "plimpton.mindnight.moregamemodes";

        /// <summary>Fonctions et mods interdits dans les parties des lobbys qu'on heberge (bits de Ban / ModBan).</summary>
        public static ConfigEntry<int> HostBans, HostModBans;

        /// <summary>Fonctions et mods interdits dans la partie en cours.</summary>
        public static int Active { get; private set; }
        public static int ActiveMods { get; private set; }

        // Regles annoncees par l'hote du lobby actuel (pour les autres joueurs, en lecture seule)
        private static int lobbyBans, lobbyModBans;
        private static string lobbyId;
        private static bool lobbyHost;
        private static int lobbyPlayers;
        private static bool otherModsDisabled;

        public static readonly Dictionary<Ban, string> Labels = new Dictionary<Ban, string>
        {
            [Ban.PlayerNumbers] = "PLAYER NUMBERS",
            [Ban.HammerIcon] = "HAMMER ICON",
            [Ban.NodePips] = "NODE TEAM PIPS",
            [Ban.GameTimer] = "GAME TIMER",
            [Ban.GameMode] = "GAME MODE",
            [Ban.DetailedVotes] = "DETAILED VOTE HISTORY",
            [Ban.ChatTimestamps] = "CHAT TIMESTAMPS",
            [Ban.ChatTextSize] = "CHAT TEXT SIZE",
            [Ban.ChatResize] = "CHAT RESIZE",
            [Ban.NotesAndTags] = "PLAYER NOTES AND TAGS",
            [Ban.ChatFilter] = "CHAT FILTER BY PLAYER",
        };

        public static readonly Dictionary<Ban, string> Hints = new Dictionary<Ban, string>
        {
            [Ban.PlayerNumbers] = "\"1. Name\" numbers in front of the names",
            [Ban.HammerIcon] = "Hammer on the player who makes the last proposal of the node",
            [Ban.NodePips] = "Colored pips next to the finished nodes",
            [Ban.GameTimer] = "Total game duration at the top of the screen",
            [Ban.GameMode] = "Game mode at the top of the screen",
            [Ban.DetailedVotes] = "Every proposal of every node in the VOTE HISTORY tab",
            [Ban.ChatTimestamps] = "Time of each chat message",
            [Ban.ChatTextSize] = "Bigger chat text",
            [Ban.ChatResize] = "Bigger chat box",
            [Ban.NotesAndTags] = "Right-click card with notes and tags on players, and the NOTES tab",
            [Ban.ChatFilter] = "Chat filtered by player (number buttons above the chat)",
        };

        /// <summary>Mods qui ne font pas partie de PlimpMods.</summary>
        public static readonly Dictionary<ModBan, string> ModLabels = new Dictionary<ModBan, string>
        {
            [ModBan.OtherMods] = "OTHER MODS",
        };

        public static readonly Dictionary<ModBan, string> ModHints = new Dictionary<ModBan, string>
        {
            [ModBan.OtherMods] = "Every mod that is not part of PlimpMods (mods made by other people). They stay off until the player restarts the game.",
        };

        public static bool IsBanned(Ban? b) => b.HasValue && (Active & Bit(b.Value)) != 0;

        private static int Bit(Ban b) => 1 << (int)b;
        private static int Bit(ModBan b) => 1 << (int)b;

        private static int AllMask => Labels.Keys.Aggregate(0, (m, b) => m | Bit(b));
        private static int AllModsMask => ModLabels.Keys.Aggregate(0, (m, b) => m | Bit(b));

        public static int Count(int bans, int modBans) =>
            Labels.Keys.Count(b => (bans & Bit(b)) != 0) + ModLabels.Keys.Count(b => (modBans & Bit(b)) != 0);

        public static string Describe(int bans, int modBans)
        {
            var parts = Labels.Where(kv => (bans & Bit(kv.Key)) != 0).Select(kv => kv.Value)
                .Concat(ModLabels.Where(kv => (modBans & Bit(kv.Key)) != 0).Select(kv => kv.Value)).ToArray();
            return parts.Length > 0 ? string.Join(", ", parts) : "nothing";
        }

        // ------------------------------------------------------------------ application en partie

        /// <summary>Applique les regles recues (et les garde dans la session, pour une reconnexion).</summary>
        private static void SetActive(int bans, int modBans, bool announce)
        {
            bans &= AllMask;
            modBans &= AllModsMask;
            if (Game.Active && (Game.S.Bans != bans || Game.S.BanMods != modBans))
            {
                Game.S.Bans = bans;
                Game.S.BanMods = modBans;
                Store.MarkDirty();
            }
            if (Active == bans && ActiveMods == modBans) return;
            Active = bans;
            ActiveMods = modBans;
            Plugin.Log.LogInfo("Tournament rules: " + (bans == 0 && modBans == 0 ? "everything allowed." : "banned " + Describe(bans, modBans) + "."));
            string others = (modBans & Bit(ModBan.OtherMods)) != 0 ? DisableOtherMods() : null;
            if (bans != 0 && IsBanned(Ban.NotesAndTags)) NotesPopup.Close();
            Settings.RaiseChanged();
            // pas de message dans le chat : les options interdites sont barrees dans le panneau, avec l'explication au survol
        }

        /// <summary>
        /// Coupe les mods qui ne font pas partie de PlimpMods : leurs patchs Harmony sont retires et leur plugin desactive.
        /// On ne sait pas les remettre en route proprement : ils restent coupes jusqu'au redemarrage du jeu.
        /// </summary>
        private static string DisableOtherMods()
        {
            if (otherModsDisabled) return null;
            otherModsDisabled = true;
            var names = new List<string>();
            try
            {
                var patched = Harmony.GetAllPatchedMethods().ToList();
                foreach (var info in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
                {
                    var guid = info?.Metadata?.GUID;
                    if (info?.Instance == null || guid == ModInfo.Guid || guid == MoreGamemodesGuid) continue;
                    var asm = info.Instance.GetType().Assembly;
                    foreach (var method in patched)
                    {
                        var p = Harmony.GetPatchInfo(method);
                        if (p == null) continue;
                        var mine = p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Concat(p.Finalizers)
                            .Where(x => x.PatchMethod?.DeclaringType != null && x.PatchMethod.DeclaringType.Assembly == asm).ToList();
                        foreach (var x in mine) new Harmony(x.owner).Unpatch(method, x.PatchMethod);
                    }
                    info.Instance.enabled = false;
                    names.Add(info.Metadata.Name);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Tournament rules: could not turn every other mod off: " + e.Message); }
            Plugin.Log.LogInfo("Tournament rules: other mods turned off: " + (names.Count > 0 ? string.Join(", ", names.ToArray()) : "none installed") + ".");
            return names.Count > 0 ? string.Join(", ", names.ToArray()) : null;
        }

        /// <summary>Debut de partie : rien d'interdit (ou les regles gardees, en cas de reconnexion), puis l'hote envoie les siennes.</summary>
        public static void OnGameInit(PlayManager pm)
        {
            TournamentPanel.Close();
            if (Game.Restored && Game.S != null) SetActive(Game.S.Bans, Game.S.BanMods, false);
            else SetActive(0, 0, false);
            bool host = Sandbox.Active || (lobbyHost && CountryFlags.LastMatchType == MatchType.Custom);
            int bans = HostBans.Value & AllMask, mods = HostModBans.Value & AllModsMask;
            if (host && (bans != 0 || mods != 0) && !Game.Restored) Plugin.Instance.StartCoroutine(SendRules(pm, bans, mods));
        }

        public static void OnGameExit()
        {
            if (Active != 0 || ActiveMods != 0) SetActive(0, 0, false);
        }

        private static IEnumerator SendRules(PlayManager pm, int bans, int mods)
        {
            yield return new WaitForSeconds(0.8f);
            var nm = NetworkManager.Instance;
            if (PlayManager.Instance != pm || nm == null || nm.gameSession == null) yield break;
            while (Time.time - nm.gameSession.lastChatSend < 0.35f) yield return null;
            nm.SendChat(Encode(bans, mods));
            Plugin.Log.LogInfo("Tournament rules sent: banned " + Describe(bans, mods) + ".");
        }

        private static string Encode(int bans, int mods) =>
            codec.Encode(KindRules, (byte)(bans & 0xFF), (byte)((bans >> 8) & 0xFF), (byte)(mods & 0xFF), 0);

        private static bool Decode(string message, out int bans, out int mods)
        {
            bans = mods = 0;
            if (!codec.Decode(message, out byte kind, out byte d0, out byte d1, out byte d2, out _) || kind != KindRules) return false;
            bans = d0 | (d1 << 8);
            mods = d2;
            return true;
        }

        /// <summary>Message de chat recu. Vrai si c'est un message code de QoL : il est lu ici et ne s'affiche pas.</summary>
        public static bool OnChat(ReceiveChatPacket packet)
        {
            if (packet?.Message == null || !packet.Message.StartsWith(Prefix)) return false;
            if (!codec.Decode(packet.Message, out _, out _, out _, out _, out _)) return false;
            if (Decode(packet.Message, out int bans, out int mods)) SetActive(bans, mods, true);
            return true;
        }

        /// <summary>Reconnexion : le jeu reaffiche l'historique du chat. On y lit les regles et on retire nos messages codes.</summary>
        public static void OnMatchUpdate(MatchUpdatePacket packet)
        {
            if (packet?.Chat == null) return;
            for (int i = packet.Chat.Count - 1; i >= 0; i--)
            {
                var m = packet.Chat[i];
                if (m?.Message == null || !m.Message.StartsWith(Prefix) || !codec.Decode(m.Message, out _, out _, out _, out _, out _)) continue;
                if (Decode(m.Message, out int bans, out int mods)) SetActive(bans, mods, false);
                packet.Chat.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ lobby

        private static Button lobbyButton;
        private static bool sendScheduled;
        private static float sendAt;

        public static bool IsLobbyHost => lobbyHost;
        public static int LobbyBans => lobbyBans;
        public static int LobbyModBans => lobbyModBans;

        /// <summary>Bouton QoL RULES sous le code du lobby : reglage pour l'hote, lecture seule pour les autres.</summary>
        public static void OnLobbyReset(CustomGameScreen screen)
        {
            if (screen == null) return;
            var config = Traverse.Create(screen).Property("LobbyConfig").GetValue<LobbyInfoPacket>();
            lobbyHost = config != null && config.Host;
            string id = config?.LobbyID ?? "";
            if (id != lobbyId)
            {
                // nouveau lobby : on oublie les regles annoncees dans le precedent
                lobbyId = id;
                lobbyBans = lobbyModBans = 0;
                lobbyPlayers = 0;
            }
            int players = config?.Players != null ? config.Players.Length : 0;
            if (lobbyHost && players > lobbyPlayers) ScheduleLobbySend(); // pour ceux qui viennent d'arriver
            lobbyPlayers = players;

            if (lobbyButton == null)
            {
                var functions = screen.transform.Find("Functions");
                var invite = functions != null ? functions.Find("btnInvite")?.GetComponent<Button>() : null;
                if (invite == null) return;
                lobbyButton = MenuButtons.CloneButton(invite, functions, "QolRules", "QoL Rules", () => TournamentPanel.Open(!lobbyHost));
                var rt = (RectTransform)lobbyButton.transform;
                rt.anchoredPosition = new Vector2(-107f, -78f);
                rt.sizeDelta = new Vector2(176f, 58f);
                UIKit.Tooltip(lobbyButton.gameObject, "Quality Of Life features and mods allowed in the games of this lobby (tournament rules)");
            }
            RefreshLobbyButton();
        }

        public static void RefreshLobbyButton()
        {
            if (lobbyButton == null) return;
            int n = lobbyHost ? Count(HostBans.Value, HostModBans.Value) : Count(lobbyBans, lobbyModBans);
            // les autres joueurs ne voient le bouton que si l'hote a interdit quelque chose
            lobbyButton.gameObject.SetActive(lobbyHost || n > 0);
            var txt = lobbyButton.GetComponentInChildren<Text>(true);
            if (txt != null) txt.text = n == 0 ? "QoL Rules" : "QoL Rules (" + n + ")";
        }

        /// <summary>Annonce codee des regles dans le chat du lobby, une seconde apres le dernier changement.</summary>
        private static void ScheduleLobbySend()
        {
            sendAt = Time.unscaledTime + 1f;
            if (sendScheduled || Plugin.Instance == null) return;
            sendScheduled = true;
            Plugin.Instance.StartCoroutine(LobbySend());
        }

        private static IEnumerator LobbySend()
        {
            while (Time.unscaledTime < sendAt) yield return null;
            sendScheduled = false;
            if (!lobbyHost || NetworkManager.Instance == null || PlayManager.Instance != null) yield break;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = Encode(HostBans.Value & AllMask, HostModBans.Value & AllModsMask) });
            Plugin.Log.LogInfo("Tournament rules announced in the lobby.");
        }

        /// <summary>Message du chat du lobby. Vrai si c'est une annonce codee de QoL : lue ici, elle ne s'affiche pas.</summary>
        public static bool OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (packet?.Message == null || !packet.Message.StartsWith(Prefix)) return false;
            if (!Decode(packet.Message, out int bans, out int mods)) return false;
            if (packet.Sender != null && packet.Sender.Host && !lobbyHost)
            {
                lobbyBans = bans;
                lobbyModBans = mods;
                RefreshLobbyButton();
                TournamentPanel.RefreshIfOpen();
            }
            return true;
        }

        // ------------------------------------------------------------------ reglages de l'hote

        public static bool HostAllows(Ban b) => (HostBans.Value & Bit(b)) == 0;
        public static bool HostAllows(ModBan b) => (HostModBans.Value & Bit(b)) == 0;

        public static void HostToggle(Ban b) => SetHost(HostBans.Value ^ Bit(b), HostModBans.Value);

        public static void HostToggle(ModBan b) => SetHost(HostBans.Value, HostModBans.Value ^ Bit(b));

        public static void HostAllowAll() => SetHost(0, 0);

        public static void HostBanAll() => SetHost(AllMask, AllModsMask);

        private static void SetHost(int bans, int mods)
        {
            HostBans.Value = bans & AllMask;
            HostModBans.Value = mods & AllModsMask;
            RefreshLobbyButton();
            if (lobbyHost) ScheduleLobbySend();
        }

        // ------------------------------------------------------------------ fichier de regles

        public static string RulesFile => Path.Combine(ExportFeature.Folder, "QoL rules.txt");

        /// <summary>Ecrit les regles de l'hote dans Documents/MINDNIGHT QualityOfLife/QoL rules.txt.</summary>
        public static void ExportRules()
        {
            try
            {
                Directory.CreateDirectory(ExportFeature.Folder);
                var sb = new StringBuilder();
                sb.AppendLine("Quality Of Life tournament rules (PlimpMods).");
                sb.AppendLine("Hosts: put this file in Documents/MINDNIGHT QualityOfLife, then click IMPORT in the QoL Rules window of your custom lobby.");
                sb.AppendLine();
                sb.AppendLine("Banned features: " + Names(Labels, HostBans.Value));
                sb.AppendLine("Banned mods: " + Names(ModLabels, HostModBans.Value));
                File.WriteAllText(RulesFile, sb.ToString());
                Toast.Show("Rules saved: Documents/MINDNIGHT QualityOfLife/QoL rules.txt", 6f);
                Application.OpenURL(new Uri(ExportFeature.Folder).AbsoluteUri);
            }
            catch (Exception e) { Toast.Show("Could not save the rules: " + e.Message, 7f); }
        }

        private static string Names<T>(Dictionary<T, string> labels, int mask) where T : struct
        {
            var list = labels.Where(kv => (mask & (1 << Convert.ToInt32(kv.Key))) != 0).Select(kv => kv.Value).ToArray();
            return list.Length > 0 ? string.Join(", ", list) : "none";
        }

        /// <summary>Lit QoL rules.txt (meme dossier) et en fait les regles de l'hote.</summary>
        public static void ImportRules()
        {
            if (!File.Exists(RulesFile))
            {
                Toast.Show("No rules file: put \"QoL rules.txt\" in Documents/MINDNIGHT QualityOfLife first.", 7f);
                try { Directory.CreateDirectory(ExportFeature.Folder); Application.OpenURL(new Uri(ExportFeature.Folder).AbsoluteUri); } catch { }
                return;
            }
            try
            {
                int bans = 0, mods = 0;
                foreach (var raw in File.ReadAllLines(RulesFile))
                {
                    string line = raw.Trim();
                    int colon = line.IndexOf(':');
                    if (colon < 0) continue;
                    string key = line.Substring(0, colon).Trim().ToLowerInvariant();
                    var items = line.Substring(colon + 1).Split(',').Select(x => x.Trim().ToUpperInvariant()).ToList();
                    if (key == "banned features")
                        foreach (var kv in Labels) { if (items.Contains(kv.Value)) bans |= Bit(kv.Key); }
                    else if (key == "banned mods")
                        foreach (var kv in ModLabels) { if (items.Contains(kv.Value)) mods |= Bit(kv.Key); }
                }
                SetHost(bans, mods);
                Toast.Show("Rules imported: banned " + Describe(bans, mods) + ".", 6f);
            }
            catch (Exception e) { Toast.Show("Could not read the rules file: " + e.Message, 7f); }
        }
    }

    /// <summary>Fenetre des regles : une case par fonction et par mod (cochee = autorisee). Lecture seule hors hote.</summary>
    internal static class TournamentPanel
    {
        private const float RowHeight = 30f;
        private static RectTransform blocker;
        private static Text title, intro, hint;
        private static RectTransform hostButtons, guestButtons;
        private static bool readOnly;
        private static readonly List<KeyValuePair<Ban, Image>> checks = new List<KeyValuePair<Ban, Image>>();
        private static readonly List<KeyValuePair<ModBan, Image>> modChecks = new List<KeyValuePair<ModBan, Image>>();
        private static readonly List<Selectable> rows = new List<Selectable>();
        private const string HostHint = "Untick what you want to ban. Country flags stay: they only show names already visible.";
        private const string GuestHint = "Set by the host. Banned features and mods are turned off for everyone when the game starts.";

        public static bool IsOpen => blocker != null && blocker.gameObject.activeSelf;

        public static void Open(bool asGuest)
        {
            Build();
            readOnly = asGuest;
            title.text = readOnly ? "QoL RULES (set by the host)" : "QoL RULES";
            intro.text = readOnly
                ? "Quality Of Life features and mods allowed in the games of this lobby."
                : "Quality Of Life features and mods allowed in the games of your lobby. Players with the mod get the banned ones turned off when the game starts.";
            foreach (var r in rows) r.interactable = !readOnly;
            hostButtons.gameObject.SetActive(!readOnly);
            guestButtons.gameObject.SetActive(readOnly);
            Refresh();
            hint.text = readOnly ? GuestHint : HostHint;
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
        }

        public static void Close()
        {
            if (blocker != null) blocker.gameObject.SetActive(false);
        }

        public static void RefreshIfOpen()
        {
            if (IsOpen) Refresh();
        }

        private static void Refresh()
        {
            int bans = readOnly ? Tournament.LobbyBans : Tournament.HostBans.Value;
            int mods = readOnly ? Tournament.LobbyModBans : Tournament.HostModBans.Value;
            foreach (var kv in checks) if (kv.Value != null) kv.Value.sprite = PixelArt.Checkbox((bans & (1 << (int)kv.Key)) == 0);
            foreach (var kv in modChecks)
                if (kv.Value != null) kv.Value.sprite = PixelArt.Checkbox((mods & (1 << (int)kv.Key)) == 0);
        }

        private static void Build()
        {
            if (blocker != null) return;
            var dim = UIKit.Image(Overlay.Root, "QolRules", null, Theme.Blocker, true);
            blocker = dim.rectTransform.Stretch();
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Close);

            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            panelImg.gameObject.AddComponent<QolClickSink>(); // un clic dans le cadre ne le ferme pas
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 400));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(30, 30, 16, 20);
            vl.spacing = 2;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            title = AddText(panel, "QoL RULES", 40, Theme.White, 46);
            intro = AddText(panel, "", 19, Theme.TextGray, 48);

            Section(panel, "QUALITY OF LIFE FEATURES");
            checks.Clear();
            rows.Clear();
            foreach (var kv in Tournament.Labels)
            {
                var ban = kv.Key;
                var check = Row(panel, kv.Value, () => Tournament.HostToggle(ban), () => Tournament.Hints[ban], out _);
                checks.Add(new KeyValuePair<Ban, Image>(ban, check));
            }

            Section(panel, "MODS");
            modChecks.Clear();
            foreach (var kv in Tournament.ModLabels)
            {
                var mod = kv.Key;
                var check = Row(panel, kv.Value, () => Tournament.HostToggle(mod), () => Tournament.ModHints[mod], out _);
                modChecks.Add(new KeyValuePair<ModBan, Image>(mod, check));
            }

            hint = AddText(panel, HostHint, 19, Theme.TextGray, 46);

            hostButtons = UIKit.Rect("HostButtons", panel);
            var hb = hostButtons.gameObject.AddComponent<VerticalLayoutGroup>();
            hb.spacing = 8;
            hb.childControlWidth = true;
            hb.childControlHeight = true;
            hb.childForceExpandWidth = true;
            hb.childForceExpandHeight = false;
            var line1 = ButtonLine(hostButtons);
            UIKit.GameButton(line1, "BanAll", "BAN ALL MODS", 22, () => { Tournament.HostBanAll(); Refresh(); });
            UIKit.GameButton(line1, "AllowAll", "ALLOW ALL", 22, () => { Tournament.HostAllowAll(); Refresh(); });
            var line2 = ButtonLine(hostButtons);
            UIKit.GameButton(line2, "Export", "EXPORT", 22, Tournament.ExportRules);
            UIKit.GameButton(line2, "Import", "IMPORT", 22, () => { Tournament.ImportRules(); Refresh(); });
            UIKit.GameButton(line2, "Done", "DONE", 22, Close);

            guestButtons = ButtonLine(panel);
            UIKit.GameButton(guestButtons, "Close", "CLOSE", 22, Close);

            blocker.gameObject.SetActive(false);
        }

        private static RectTransform ButtonLine(RectTransform parent)
        {
            var line = UIKit.Rect("Buttons", parent);
            line.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;
            var hl = line.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 12;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            return line;
        }

        private static void Section(RectTransform parent, string text)
        {
            var t = AddText(parent, text, 22, Theme.Hex("#8C8C8C"), 30);
            t.alignment = TextAnchor.LowerLeft;
        }

        private static Image Row(RectTransform parent, string text, Action toggle, Func<string> rowHint, out Text label)
        {
            var row = UIKit.FlatButton(parent, "Row_" + text, null, 0, Color.white, Theme.White, () =>
            {
                if (readOnly) return;
                toggle();
                Refresh();
            });
            var cb = row.colors;
            cb.normalColor = new Color(1, 1, 1, 0f);
            cb.highlightedColor = new Color(1, 1, 1, 0.07f);
            cb.pressedColor = new Color(1, 1, 1, 0.12f);
            cb.selectedColor = new Color(1, 1, 1, 0f);
            cb.disabledColor = new Color(1, 1, 1, 0f);
            cb.colorMultiplier = 1f;
            row.colors = cb;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
            var check = UIKit.Image(row.transform, "Check", PixelArt.Checkbox(true), Color.white);
            check.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(20, 20));
            label = UIKit.Text(row.transform, "Label", text, 24, Theme.White, TextAnchor.MiddleLeft);
            label.rectTransform.Stretch(38, 0, 0, 0);
            var hover = row.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = rowHint(); };
            hover.OnExit = () => { if (hint != null) hint.text = readOnly ? GuestHint : HostHint; };
            rows.Add(row);
            return check;
        }

        private static Text AddText(RectTransform parent, string s, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Text", s, size, color, TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "ResetUI")]
    internal static class Patch_TournamentLobby
    {
        private static void Postfix(CustomGameScreen __instance) => Features.Safe("tournament lobby", () => Tournament.OnLobbyReset(__instance));
    }

    [HarmonyPatch(typeof(GlobalChat), "OnLobbyMessage")]
    internal static class Patch_TournamentLobbyMessage
    {
        /// <summary>Annonce codee des regles : lue, jamais affichee.</summary>
        private static bool Prefix(LobbyMessagePacket packet)
        {
            bool coded = false;
            Features.Safe("tournament lobby message", () => coded = Tournament.OnLobbyMessage(packet));
            return !coded;
        }
    }

    /// <summary>
    /// Messages codes de QoL, "[QOL] XXXXXXXXXXXXXXXX" : meme format que ceux de More Gamemodes (16 caracteres, un
    /// type et quatre octets masques par une cle), avec une cle propre. Le but est qu'ils soient illisibles, pas incassables.
    /// </summary>
    internal sealed class QolCodec
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const byte Magic = 0x5A;
        private static readonly System.Random rng = new System.Random();
        private readonly string prefix, key;
        private readonly byte maxKind;

        public QolCodec(string prefix, string sharedKey, byte maxKind)
        {
            this.prefix = prefix;
            key = sharedKey;
            this.maxKind = maxKind;
        }

        public string Encode(byte kind, byte d0, byte d1, byte d2, byte d3)
        {
            var nonce = new byte[4];
            rng.NextBytes(nonce);
            var plain = new byte[] { Magic, kind, d0, d1, d2, d3 };
            var ks = KeyStream(nonce);
            var bytes = new byte[10];
            Array.Copy(nonce, bytes, 4);
            for (int i = 0; i < 6; i++) bytes[4 + i] = (byte)(plain[i] ^ ks[i]);
            var sb = new StringBuilder(prefix);
            int buffer = 0, bits = 0;
            foreach (var b in bytes)
            {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5)
                {
                    sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        public bool Decode(string message, out byte kind, out byte d0, out byte d1, out byte d2, out byte d3)
        {
            kind = d0 = d1 = d2 = d3 = 0;
            if (message == null || !message.StartsWith(prefix)) return false;
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char c in message.Substring(prefix.Length).Trim().ToUpperInvariant())
            {
                int v = Alphabet.IndexOf(c);
                if (v < 0) return false;
                buffer = (buffer << 5) | v;
                bits += 5;
                if (bits >= 8)
                {
                    bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                    bits -= 8;
                }
            }
            if (bytes.Count != 10) return false;
            var ks = KeyStream(bytes.Take(4).ToArray());
            var plain = new byte[6];
            for (int i = 0; i < 6; i++) plain[i] = (byte)(bytes[4 + i] ^ ks[i]);
            if (plain[0] != Magic || plain[1] == 0 || plain[1] > maxKind) return false;
            kind = plain[1];
            d0 = plain[2];
            d1 = plain[3];
            d2 = plain[4];
            d3 = plain[5];
            return true;
        }

        private byte[] KeyStream(byte[] nonce)
        {
            using (var sha = SHA256.Create())
            {
                var k = Encoding.UTF8.GetBytes(key);
                var buf = new byte[k.Length + nonce.Length];
                Array.Copy(k, buf, k.Length);
                Array.Copy(nonce, 0, buf, k.Length, nonce.Length);
                return sha.ComputeHash(buf);
            }
        }
    }
}
