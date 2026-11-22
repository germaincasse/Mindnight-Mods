using System.Collections;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Chat;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace MoreGamemodes
{
    /// <summary>
    /// Lobby custom : "Payload" et "Alphas" dans la liste GAME MODE. Le serveur ne connait que ses trois modes : on lui
    /// envoie le mode de base (MAINFRAME pour Payload, DEFAULT pour Alphas), et le mod de l'hote annonce le vrai mode
    /// dans le chat du lobby pour que les mods des autres joueurs le sachent (leur liste l'affiche alors aussi).
    /// L'annonce est refaite quand quelqu'un rejoint. Un mode est grise si le nombre de joueurs ne lui convient pas.
    /// </summary>
    internal static class Lobby
    {
        public enum Mode { None, Payload, Alphas }

        private sealed class Def
        {
            public Mode Mode;
            public string Label;
            public GameMode Server;
            public int Min, Max;
            public string OnText, OffText;
            public System.Func<int, string> Description;
        }

        private static readonly Def[] Defs =
        {
            new Def
            {
                Mode = Mode.Payload, Label = "Payload", Server = GameMode.Mainframe, Min = PayloadGame.MinPlayers, Max = 8,
                OnText = PayloadGame.Prefix + "Game mode set to Payload: MAINFRAME + the Payload role. Every player needs the More Gamemodes mod.",
                OffText = PayloadGame.Prefix + "Payload mode is off.",
                Description = n => "MAINFRAME + the Payload, an agent who sees the Admin and the Scriptie. 7 or 8 players, everyone needs More Gamemodes."
                    + Warning(n, PayloadGame.MinPlayers, 8),
            },
            new Def
            {
                Mode = Mode.Alphas, Label = "Alphas", Server = GameMode.Default, Min = AlphasGame.MinPlayers, Max = AlphasGame.MaxPlayers,
                OnText = AlphasGame.Prefix + "Game mode set to Alphas: DEFAULT + Alpha / Beta alignments. Every player needs the More Gamemodes mod.",
                OffText = AlphasGame.Prefix + "Alphas mode is off.",
                Description = n => "DEFAULT + " + AlphaArt.Word(true) + " / " + AlphaArt.Word(false) + ": Alpha hackers hack, Beta hackers secure. "
                    + "5 to 7 players, everyone needs More Gamemodes."
                    + (n >= AlphasGame.MinPlayers && n <= AlphasGame.MaxPlayers ? "\n" + n + " players: " + AlphasGame.CompositionText(n, true) + "." : Warning(n, AlphasGame.MinPlayers, AlphasGame.MaxPlayers)),
            },
        };

        private static string Warning(int n, int min, int max) =>
            n >= min && n <= max ? "" : $"\n<color=#ED1C25>Needs {min} to {max} players (now {n}).</color>";

        private static Mode mode;
        private static string lobbyId; // lobby ou l'hote a choisi ce mode (null : aucun)

        /// <summary>Mode choisi par l'hote du lobby actuel.</summary>
        public static Mode Current => lobbyId != null ? mode : Mode.None;

        private static int lastPlayerCount;
        private static Dropdown modeDropdown;
        private static CustomGameScreen screenRef;

        private static Def Find(Mode m) => Defs.FirstOrDefault(d => d.Mode == m);
        private static Def FindLabel(string label) => Defs.FirstOrDefault(d => d.Label == label);

        private static Traverse T(CustomGameScreen s) => Traverse.Create(s);
        private static Dropdown ModeDropdown(CustomGameScreen s) => T(s).Field("drpGameMode").GetValue<Dropdown>();
        private static LobbyInfoPacket Config(CustomGameScreen s) => T(s).Property("LobbyConfig").GetValue<LobbyInfoPacket>();
        private static int PlayerCount(LobbyInfoPacket cfg) => cfg?.Players != null ? cfg.Players.Length : 0;

        private static int IndexOf(Dropdown drp, string label)
        {
            for (int i = 0; i < drp.options.Count; i++) if (drp.options[i].text == label) return i;
            return -1;
        }

        private static void SetDescription(CustomGameScreen screen, Def def)
        {
            var desc = T(screen).Field("txtGameModeDescription").GetValue<Text>();
            if (desc == null) return;
            desc.supportRichText = true;
            desc.text = def.Description(PlayerCount(Config(screen)));
        }

        public static void OnEnable(CustomGameScreen screen)
        {
            var drp = ModeDropdown(screen);
            if (drp == null) return;
            screenRef = screen;
            modeDropdown = drp;
            bool added = false;
            foreach (var def in Defs)
                if (IndexOf(drp, def.Label) < 0) { drp.options.Add(new Dropdown.OptionData(def.Label)); added = true; }
            if (!added) return;
            // la liste du jeu a une hauteur fixe : on la laisse afficher toutes les options, sans barre de defilement
            var template = drp.template;
            if (template != null)
            {
                var item = template.GetComponentInChildren<Toggle>(true);
                float h = item != null ? ((RectTransform)item.transform).rect.height : 36f;
                template.sizeDelta = new Vector2(template.sizeDelta.x, Mathf.Max(template.sizeDelta.y, (h > 0 ? h : 36f) * drp.options.Count + 40f));
                var scroll = template.GetComponent<ScrollRect>();
                if (scroll != null && scroll.verticalScrollbar != null)
                {
                    scroll.verticalScrollbar.gameObject.SetActive(false);
                    scroll.verticalScrollbar = null;
                }
            }
        }

        /// <summary>Choix dans GAME MODE. Retourne false pour remplacer le code du jeu (choix d'un de nos modes).</summary>
        public static bool OnGameModeChange(CustomGameScreen screen, int value)
        {
            var t = T(screen);
            bool byUser = t.Field("sendChanges").GetValue<bool>(); // false : le jeu remet la liste a jour lui-meme
            var drp = ModeDropdown(screen);
            var cfg = Config(screen);
            bool host = cfg != null && cfg.Host;
            var def = drp != null && value >= 0 && value < drp.options.Count ? FindLabel(drp.options[value].text) : null;
            if (def != null)
            {
                var options = t.Field("gameOptions").GetValue<GameOptions>();
                if (options != null) options.GameMode = def.Server;
                SetDescription(screen, def);
                t.Method("UpdateLobbyOptions").GetValue();
                if (byUser && host)
                {
                    mode = def.Mode;
                    lobbyId = cfg.LobbyID ?? "";
                    SendLobby(def.OnText);
                }
                return false;
            }
            if (byUser && host && Current != Mode.None)
            {
                SendLobby(Find(Current).OffText);
                lobbyId = null;
            }
            return true;
        }

        /// <summary>Apres chaque mise a jour du lobby : la liste affiche notre mode s'il est choisi.</summary>
        public static void AfterResetUI(CustomGameScreen screen)
        {
            var cfg = Config(screen);
            var drp = ModeDropdown(screen);
            if (cfg == null || drp == null) return;
            var server = cfg.GameOptions != null ? cfg.GameOptions.GameMode : GameMode.Default;
            var def = Find(Current);
            if (def != null && lobbyId != (cfg.LobbyID ?? ""))
            {
                // Nouveau lobby (ex. retour apres une partie) : l'hote garde son mode, les autres attendent son annonce.
                if (cfg.Host && server == def.Server) lobbyId = cfg.LobbyID ?? "";
                else lobbyId = null;
                lastPlayerCount = 0;
            }
            if (def != null && server != def.Server) lobbyId = null;
            def = Find(Current);

            int players = PlayerCount(cfg);
            if (def != null && cfg.Host && players > lastPlayerCount) SendLobby(def.OnText); // pour ceux qui viennent d'arriver
            lastPlayerCount = players;

            if (def != null)
            {
                int idx = IndexOf(drp, def.Label);
                if (idx >= 0) drp.SetValueWithoutNotify(idx);
                SetDescription(screen, def);
            }
        }

        /// <summary>Annonces de l'hote dans le chat du lobby.</summary>
        public static void OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (packet?.Message == null) return;
            var def = Defs.FirstOrDefault(d => packet.Message == d.OnText || packet.Message == d.OffText);
            if (def == null) return;
            var screen = Object.FindObjectOfType<CustomGameScreen>();
            var cfg = screen != null ? Config(screen) : null;
            bool fromHost = packet.Sender != null && (packet.Sender.Host
                || (cfg?.Players != null && cfg.Players.Any(p => p.Host && p.Nickname == packet.Sender.Nickname)));
            if (!fromHost) return;
            if (packet.Message == def.OnText)
            {
                mode = def.Mode;
                lobbyId = cfg?.LobbyID ?? "";
            }
            else if (Current == def.Mode) lobbyId = null;
            if (screen != null) AfterResetUI(screen);
        }

        /// <summary>
        /// Liste GAME MODE ouverte : nos modes sont grises (non cliquables, avec une infobulle) quand le nombre de
        /// joueurs du lobby ne leur convient pas. Les modes du jeu ne sont pas touches.
        /// </summary>
        public static void OnDropdownShown(Dropdown drp)
        {
            if (drp == null || drp != modeDropdown || screenRef == null) return;
            int players = PlayerCount(Config(screenRef));
            var items = Traverse.Create(drp).Field("m_Items").GetValue() as IList;
            if (items == null) return;
            for (int i = 0; i < items.Count && i < drp.options.Count; i++)
            {
                var def = FindLabel(drp.options[i].text);
                if (def == null) continue;
                var it = Traverse.Create(items[i]);
                var toggle = it.Property("toggle").GetValue<Toggle>();
                var text = it.Property("text").GetValue<Text>();
                bool ok = players >= def.Min && players <= def.Max;
                if (toggle != null) toggle.interactable = ok;
                if (text != null && !ok) text.color = new Color(0.42f, 0.42f, 0.42f, 1f);
                var target = toggle != null && toggle.targetGraphic != null ? toggle.targetGraphic.gameObject : null;
                if (target != null && !ok)
                {
                    var tt = target.GetComponent<TooltipTrigger>() ?? target.AddComponent<TooltipTrigger>();
                    tt.tooltipString = $"{def.Label} needs {def.Min} to {def.Max} players (there are {players}).";
                }
            }
        }

        private static void SendLobby(string text)
        {
            if (NetworkManager.Instance == null) return;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = text });
            Plugin.Log.LogInfo("More Gamemodes: lobby announcement sent.");
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnEnable")]
    internal static class Patch_LobbyEnable
    {
        private static void Postfix(CustomGameScreen __instance) => Plugin.Safe("lobby mode list", () => Lobby.OnEnable(__instance));
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnGameModeChange")]
    internal static class Patch_LobbyModeChange
    {
        private static bool Prefix(CustomGameScreen __instance, int value)
        {
            bool runOriginal = true;
            Plugin.Safe("lobby mode change", () => runOriginal = Lobby.OnGameModeChange(__instance, value));
            return runOriginal;
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "ResetUI")]
    internal static class Patch_LobbyReset
    {
        private static void Postfix(CustomGameScreen __instance) => Plugin.Safe("lobby reset", () => Lobby.AfterResetUI(__instance));
    }

    [HarmonyPatch(typeof(GlobalChat), "OnLobbyMessage")]
    internal static class Patch_LobbyMessage
    {
        private static void Prefix(LobbyMessagePacket packet) => Plugin.Safe("lobby message", () => Lobby.OnLobbyMessage(packet));
    }

    [HarmonyPatch(typeof(Dropdown), nameof(Dropdown.Show))]
    internal static class Patch_ModeDropdownShow
    {
        private static void Postfix(Dropdown __instance) => Plugin.Safe("lobby mode greyed", () => Lobby.OnDropdownShown(__instance));
    }

    /// <summary>"/payload" et "/alphas" en partie : envoient "!payload" / "!alphas" (relance chez tout le monde).</summary>
    [HarmonyPatch(typeof(PlayManager), nameof(PlayManager.SendChatOrCommand))]
    internal static class Patch_SlashRetry
    {
        private static bool Prefix(string text)
        {
            string t = text?.Trim().ToLowerInvariant();
            string send = t == "/payload" ? PayloadGame.RetryCommand : t == "/alphas" ? AlphasGame.RetryCommand : null;
            if (send == null) return true;
            Plugin.Safe("slash retry", () => NetworkManager.Instance?.SendChat(send));
            return false;
        }
    }
}
