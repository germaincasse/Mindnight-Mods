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
    /// dans le chat du lobby, par un message code que les mods lisent sans l'afficher (leur liste montre alors le mode).
    /// Les anciennes annonces en clair ("[PAYLOAD] Game mode set to...", versions precedentes) sont encore comprises.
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
            public string OnText, OffText; // annonces en clair des premieres versions, encore lues : ne pas les modifier
            public System.Func<int, string> Description;
        }

        private enum LobbyKind : byte { Mode = 1 }
        private static readonly Codec lobbyCodec = new Codec("[MG] ", Secrets.Lobby, (byte)LobbyKind.Mode);

        private static readonly Def[] Defs =
        {
            new Def
            {
                Mode = Mode.Payload, Label = "Payload", Server = GameMode.Mainframe, Min = PayloadGame.MinPlayers, Max = 8,
                OnText = PayloadGame.Prefix + "Game mode set to Payload: MAINFRAME + the Payload role. Every player needs the More Gamemodes mod.",
                OffText = PayloadGame.Prefix + "Payload mode is off.",
                Description = n => "MAINFRAME + the Payload, an agent who sees the Admin and the Scriptie (the Nuker below 7 players). 5 to 8 players, everyone needs More Game Modes."
                    + Warning(n, PayloadGame.MinPlayers, 8),
            },
            new Def
            {
                Mode = Mode.Alphas, Label = "Alphas", Server = GameMode.Default, Min = AlphasGame.MinPlayers, Max = AlphasGame.MaxPlayers,
                OnText = AlphasGame.Prefix + "Game mode set to Alphas: DEFAULT + Alpha / Beta alignments. Every player needs the More Gamemodes mod.",
                OffText = AlphasGame.Prefix + "Alphas mode is off.",
                Description = n => "<color=#8C8C8C>(experimental)</color> DEFAULT + " + AlphaArt.Word(true) + " / " + AlphaArt.Word(false) + ": Alpha hackers hack, Beta hackers secure. "
                    + "5 to 7 players, everyone needs More Game Modes."
                    + (n >= AlphasGame.MinPlayers && n <= AlphasGame.MaxPlayers ? "\n" + n + " players: " + AlphasGame.CompositionText(n, true) + "." : Warning(n, AlphasGame.MinPlayers, AlphasGame.MaxPlayers)),
            },
        };

        /// <summary>Le jeu complete un lobby custom avec des bots jusqu'a 5 joueurs.</summary>
        public const int BotFill = 5;

        /// <summary>Nombre de joueurs de la partie : ceux du lobby, completes par des bots jusqu'a 5.</summary>
        private static int Effective(int humans) => Mathf.Max(humans, BotFill);

        /// <summary>Vrais joueurs du dernier lobby (les bots ajoutes au lancement n'ont pas de mod).</summary>
        public static int HumanCount => lastPlayerCount;

        /// <summary>Le dernier lobby etait public.</summary>
        public static bool LastPublic => lastPublic;
        private static bool lastPublic;

        /// <summary>
        /// Lobby public de moins de 5 joueurs : le jeu le completera avec des bots, qui ne peuvent pas repondre aux
        /// messages codes des modes. Nos modes y sont donc bloques.
        /// </summary>
        private static bool BotsInPublic(LobbyInfoPacket cfg) =>
            cfg?.GameOptions != null && cfg.GameOptions.Visibility == Visibility.Public && PlayerCount(cfg) < BotFill;

        private const string NoBotsText = "Not available in a public lobby with fewer than 5 players: the game fills it with bots, "
            + "and bots can't answer the mod's coded messages.";

        // Couleur de chaque mode dans la liste GAME MODE (et dans l'encart GAME MODE de Quality Of Life)
        private static string ColoredLabel(int index, string label)
        {
            switch (index)
            {
                case 1: return "<color=#FF7A7A>" + label + "</color>";
                case 2: return "<color=#FFD84A>" + label + "</color>";
                default:
                    if (label == "Payload") return "<color=#C9A0FF>" + label + "</color>";
                    if (label == "Alphas") return AlphaArt.Gradient(label, AlphaArt.AlphaTop, AlphaArt.AlphaBottom) + Experimental;
                    return label;
            }
        }

        // Regles en bref, dans l'infobulle de chaque mode de la liste
        private static string Rules(int index, string label)
        {
            switch (index)
            {
                case 0: return "DEFAULT: agents win by securing 3 nodes, hackers by hacking 3. Hackers know each other.";
                case 1: return "BLIND HACKER: like DEFAULT, but the hackers don't know each other.";
                case 2: return "MAINFRAME: the Admin (agent) knows the hackers. If the agents win, the Nuker (hacker) can nuke the Admin to steal the win. "
                    + "From 7 players, the Scriptie (hacker) is unknown to the other hackers.";
            }
            if (label == "Payload") return "PAYLOAD: MAINFRAME + the Payload, an agent who sees the Admin and the Scriptie (the Nuker below 7 players) without knowing which is which. "
                + "5 to 8 players (bots fill up to 5), everyone needs the More Game Modes mod.";
            if (label == "Alphas") return "ALPHAS: DEFAULT where everyone is Alpha or Beta. Alpha hackers always hack. Beta hackers secure, and may hack only "
                + "without an Alpha teammate on the node (any node of 3+, or a 2-player node once 2 are secured), turning Alpha. "
                + "5 to 7 players (bots fill up to 5), everyone needs the More Game Modes mod.";
            return label;
        }

        // Alphas est encore en test : on le dit dans le lobby (pas en partie)
        private const string Experimental = " <color=#8C8C8C>(experimental)</color>";

        private static string Warning(int n, int min, int max) =>
            n >= min && n <= max ? "" : $"\n<color=#ED1C25>Needs {min} to {max} players (now {n}).</color>";

        private static Mode mode;
        private static string lobbyId; // lobby ou l'hote a choisi ce mode (null : aucun)

        /// <summary>Mode choisi par l'hote du lobby actuel.</summary>
        public static Mode Current => lobbyId != null ? mode : Mode.None;

        private static int lastPlayerCount;
        private static Dropdown modeDropdown;
        private static CustomGameScreen screenRef;
        /// <summary>Ecran du lobby custom (pour colorer son chat).</summary>
        internal static CustomGameScreen Screen => screenRef;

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
            var cfg = Config(screen);
            int humans = PlayerCount(cfg);
            string text = def.Description(Effective(humans));
            if (BotsInPublic(cfg)) text += "\n<color=#ED1C25>" + NoBotsText + "</color>";
            else if (humans < BotFill) text += $"\n<color=#8C8C8C>{humans} player{(humans > 1 ? "s" : "")} + bots up to {BotFill} (bots don't follow the mode).</color>";
            desc.text = text;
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
                    SendLobbyMode(def.Mode);
                }
                return false;
            }
            if (byUser && host && Current != Mode.None)
            {
                SendLobbyMode(Mode.None);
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
            if (CustomMaps.OnLobby(screen)) lastPlayerCount = 0; // nouveau lobby : l'hote reannonce ses maps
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
            lastPublic = cfg.GameOptions != null && cfg.GameOptions.Visibility == Visibility.Public;
            if ((def != null || CustomMaps.Bits != 0) && cfg.Host && players > lastPlayerCount) SendLobbyMode(Current); // pour ceux qui viennent d'arriver
            lastPlayerCount = players;

            if (def != null)
            {
                int idx = IndexOf(drp, def.Label);
                if (idx >= 0) drp.SetValueWithoutNotify(idx);
                SetDescription(screen, def);
            }
        }

        /// <summary>
        /// Annonces de l'hote dans le chat du lobby. Vrai pour une annonce codee : lue ici, elle ne s'affiche pas.
        /// </summary>
        public static bool OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (packet?.Message == null) return false;
            if (lobbyCodec.Decode(packet.Message, out byte kind, out byte data, out byte maps))
            {
                if (kind == (byte)LobbyKind.Mode && FromHost(packet))
                {
                    CustomMaps.Receive(maps); // 2e octet : les maps du mod choisies (God Francisc...)
                    ApplyMode((Mode)data);
                }
                return true;
            }
            var def = Defs.FirstOrDefault(d => packet.Message == d.OnText || packet.Message == d.OffText);
            if (def == null) return false;
            if (!FromHost(packet)) return false;
            ApplyMode(packet.Message == def.OnText ? def.Mode : Current == def.Mode ? Mode.None : Current);
            return false;
        }

        private static bool FromHost(LobbyMessagePacket packet)
        {
            var screen = Object.FindObjectOfType<CustomGameScreen>();
            var cfg = screen != null ? Config(screen) : null;
            return packet.Sender != null && (packet.Sender.Host
                || (cfg?.Players != null && cfg.Players.Any(p => p.Host && p.Nickname == packet.Sender.Nickname)));
        }

        private static void ApplyMode(Mode m)
        {
            var screen = Object.FindObjectOfType<CustomGameScreen>();
            var cfg = screen != null ? Config(screen) : null;
            if (m == Mode.Payload || m == Mode.Alphas)
            {
                mode = m;
                lobbyId = cfg?.LobbyID ?? "";
            }
            else lobbyId = null;
            if (screen != null) AfterResetUI(screen);
        }

        /// <summary>
        /// Liste GAME MODE ouverte : chaque mode dans sa couleur, avec ses regles en infobulle. Nos modes sont grises
        /// (non cliquables) quand le nombre de joueurs ne leur convient pas ; le jeu complete avec des bots jusqu'a 5.
        /// </summary>
        public static void OnDropdownShown(Dropdown drp)
        {
            if (drp == null || drp != modeDropdown || screenRef == null) return;
            var cfg = Config(screenRef);
            int humans = PlayerCount(cfg);
            int players = Effective(humans);
            bool noBots = BotsInPublic(cfg);
            var items = Traverse.Create(drp).Field("m_Items").GetValue() as IList;
            if (items == null) return;
            for (int i = 0; i < items.Count && i < drp.options.Count; i++)
            {
                string label = drp.options[i].text;
                var def = FindLabel(label);
                var it = Traverse.Create(items[i]);
                var toggle = it.Property("toggle").GetValue<Toggle>();
                var text = it.Property("text").GetValue<Text>();
                bool fits = def == null || (players >= def.Min && players <= def.Max);
                bool ok = def == null || (fits && !noBots);
                if (toggle != null) toggle.interactable = ok;
                string range = def == null ? "" : def.Min == def.Max ? $"{def.Min}" : $"{def.Min}-{def.Max}";
                string need = range + " players";
                if (text != null)
                {
                    text.supportRichText = true;
                    // mode indisponible : grise, avec le nombre de joueurs qu'il faut, ex. "Payload (7-8)"
                    string shown = label == "Alphas" ? label + " (experimental)" : label;
                    text.text = ok ? ColoredLabel(i, label) : fits ? shown : shown + " (" + range + ")";
                    if (!ok) text.color = new Color(0.42f, 0.42f, 0.42f, 1f);
                    text.raycastTarget = false; // l'infobulle est sur toute la ligne, le texte ne doit pas capter la souris
                }
                // sur la ligne entiere (le fond et le texte en sont des enfants)
                var target = toggle != null ? toggle.gameObject : null;
                if (target != null)
                {
                    var tip = target.GetComponent<HoverTip>() ?? target.AddComponent<HoverTip>();
                    tip.Text = Rules(i, label) + (ok ? "" : !fits
                        ? $"\nNot available: needs {need}. There {(humans == 1 ? "is" : "are")} {humans} in the lobby" + (humans < BotFill ? $" (bots only fill up to {BotFill})." : ".")
                        : "\n" + NoBotsText);
                }
            }
        }

        /// <summary>Le mode choisi, affiche en haut de la liste, prend aussi sa couleur.</summary>
        public static void OnCaptionRefreshed(Dropdown drp)
        {
            if (drp == null || drp != modeDropdown || drp.captionText == null) return;
            int v = drp.value;
            if (v < 0 || v >= drp.options.Count) return;
            drp.captionText.supportRichText = true;
            drp.captionText.text = ColoredLabel(v, drp.options[v].text);
        }

        /// <summary>Annonce codee du mode et des maps du mod (invisible pour les joueurs qui ont le mod).</summary>
        private static void SendLobbyMode(Mode m)
        {
            if (NetworkManager.Instance == null) return;
            byte maps = CustomMaps.Bits;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = lobbyCodec.Encode((byte)LobbyKind.Mode, (byte)m, maps) });
            Plugin.Log.LogInfo("More Game Modes: lobby mode sent (" + m + ", maps " + maps + ").");
        }

        /// <summary>Reannonce le mode actuel (avec les maps du mod), apres un changement de maps.</summary>
        public static void SendState() => SendLobbyMode(Current);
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
        private static bool Prefix(LobbyMessagePacket packet)
        {
            bool coded = false;
            Plugin.Safe("lobby message", () => coded = Lobby.OnLobbyMessage(packet));
            return !coded;
        }
    }

    [HarmonyPatch(typeof(Dropdown), nameof(Dropdown.RefreshShownValue))]
    internal static class Patch_ModeDropdownCaption
    {
        private static void Postfix(Dropdown __instance) => Plugin.Safe("lobby mode caption", () => Lobby.OnCaptionRefreshed(__instance));
    }

    [HarmonyPatch(typeof(Dropdown), nameof(Dropdown.Show))]
    internal static class Patch_ModeDropdownShow
    {
        private static void Postfix(Dropdown __instance) => Plugin.Safe("lobby mode greyed", () => Lobby.OnDropdownShown(__instance));
    }

    /// <summary>
    /// "/payload" et "/alphas" en partie : envoient "!payload" / "!alphas" (relance chez tout le monde). Hors d'une partie
    /// de ce mode, rien ne part.
    /// </summary>
    [HarmonyPatch(typeof(PlayManager), nameof(PlayManager.SendChatOrCommand))]
    internal static class Patch_SlashRetry
    {
        private static bool Prefix(string text)
        {
            string t = text?.Trim().ToLowerInvariant();
            string send = t == "/payload" ? PayloadGame.RetryCommand : t == "/alphas" ? AlphasGame.RetryCommand : null;
            if (send == null) return true;
            Plugin.Safe("slash retry", () =>
            {
                bool payload = send == PayloadGame.RetryCommand;
                if (payload ? PayloadGame.CanRetry : AlphasGame.CanRetry) NetworkManager.Instance?.SendChat(send);
                else ChatOut.System(payload ? "This is not a Payload game." : "This is not an Alphas game.");
            });
            return false;
        }
    }
}
