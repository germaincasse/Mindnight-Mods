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

namespace Payload
{
    /// <summary>
    /// Lobby custom : "Payload" dans la liste GAME MODE. Le serveur ne connait que ses trois modes : on lui envoie
    /// MAINFRAME, et le mod de l'hote l'annonce dans le chat du lobby pour que les mods des autres joueurs le sachent
    /// (leur liste affiche alors "Payload" elle aussi). L'annonce est refaite quand quelqu'un rejoint le lobby.
    /// </summary>
    internal static class PayloadLobby
    {
        public const string OnText = PayloadGame.Prefix + "Game mode set to Payload: MAINFRAME + the Payload role. Every player needs the Payload mod.";
        public const string OffText = PayloadGame.Prefix + "Payload mode is off.";
        private const string Label = "Payload";
        private const string Description = "MAINFRAME with the Payload role, 7+ players (every player needs the Payload mod)";

        /// <summary>Lobby ou l'hote a choisi Payload (null : pas de Payload).</summary>
        public static string LobbyId;
        public static bool On => LobbyId != null;

        private static int lastPlayerCount;

        private static Traverse T(CustomGameScreen s) => Traverse.Create(s);
        private static Dropdown ModeDropdown(CustomGameScreen s) => T(s).Field("drpGameMode").GetValue<Dropdown>();
        private static LobbyInfoPacket Config(CustomGameScreen s) => T(s).Property("LobbyConfig").GetValue<LobbyInfoPacket>();

        private static int PayloadIndex(Dropdown drp)
        {
            for (int i = 0; i < drp.options.Count; i++) if (drp.options[i].text == Label) return i;
            return -1;
        }

        public static void OnEnable(CustomGameScreen screen)
        {
            var drp = ModeDropdown(screen);
            if (drp == null || PayloadIndex(drp) >= 0) return;
            drp.options.Add(new Dropdown.OptionData(Label));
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

        /// <summary>Choix dans GAME MODE. Retourne false pour remplacer le code du jeu (choix "Payload").</summary>
        public static bool OnGameModeChange(CustomGameScreen screen, int value)
        {
            var t = T(screen);
            bool byUser = t.Field("sendChanges").GetValue<bool>(); // false : le jeu remet la liste a jour lui-meme
            var drp = ModeDropdown(screen);
            var cfg = Config(screen);
            bool host = cfg != null && cfg.Host;
            if (drp != null && value == PayloadIndex(drp))
            {
                var options = t.Field("gameOptions").GetValue<GameOptions>();
                if (options != null) options.GameMode = GameMode.Mainframe;
                var desc = t.Field("txtGameModeDescription").GetValue<Text>();
                if (desc != null) desc.text = Description;
                t.Method("UpdateLobbyOptions").GetValue();
                if (byUser && host)
                {
                    LobbyId = cfg.LobbyID ?? "";
                    SendLobby(OnText);
                }
                return false;
            }
            if (byUser && host && On)
            {
                LobbyId = null;
                SendLobby(OffText);
            }
            return true;
        }

        /// <summary>Apres chaque mise a jour du lobby : la liste affiche "Payload" si c'est le mode choisi.</summary>
        public static void AfterResetUI(CustomGameScreen screen)
        {
            var cfg = Config(screen);
            var drp = ModeDropdown(screen);
            if (cfg == null || drp == null) return;
            bool mainframe = cfg.GameOptions != null && cfg.GameOptions.GameMode == GameMode.Mainframe;
            if (On && LobbyId != (cfg.LobbyID ?? ""))
            {
                // Nouveau lobby (ex. retour apres une partie) : l'hote garde Payload, les autres attendent son annonce.
                if (cfg.Host && mainframe) LobbyId = cfg.LobbyID ?? "";
                else LobbyId = null;
                lastPlayerCount = 0;
            }
            if (On && !mainframe) LobbyId = null;

            int players = cfg.Players != null ? cfg.Players.Length : 0;
            if (On && cfg.Host && players > lastPlayerCount) SendLobby(OnText); // pour ceux qui viennent d'arriver
            lastPlayerCount = players;

            int idx = PayloadIndex(drp);
            if (On && idx >= 0)
            {
                drp.SetValueWithoutNotify(idx);
                var desc = T(screen).Field("txtGameModeDescription").GetValue<Text>();
                if (desc != null) desc.text = Description;
            }
        }

        /// <summary>Annonces de l'hote dans le chat du lobby.</summary>
        public static void OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (packet?.Message == null || !packet.Message.StartsWith(PayloadGame.Prefix)) return;
            var screen = Object.FindObjectOfType<CustomGameScreen>();
            var cfg = screen != null ? Config(screen) : null;
            bool fromHost = packet.Sender != null && (packet.Sender.Host
                || (cfg?.Players != null && cfg.Players.Any(p => p.Host && p.Nickname == packet.Sender.Nickname)));
            if (!fromHost) return;
            if (packet.Message == OnText) LobbyId = cfg?.LobbyID ?? "";
            else if (packet.Message == OffText) LobbyId = null;
            else return;
            if (screen != null) AfterResetUI(screen);
        }

        private static void SendLobby(string text)
        {
            if (NetworkManager.Instance == null) return;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = text });
            Plugin.Log.LogInfo("Payload: lobby announcement sent.");
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnEnable")]
    internal static class Patch_LobbyEnable
    {
        private static void Postfix(CustomGameScreen __instance) => Plugin.Safe("lobby mode list", () => PayloadLobby.OnEnable(__instance));
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnGameModeChange")]
    internal static class Patch_LobbyModeChange
    {
        private static bool Prefix(CustomGameScreen __instance, int value)
        {
            bool runOriginal = true;
            Plugin.Safe("lobby mode change", () => runOriginal = PayloadLobby.OnGameModeChange(__instance, value));
            return runOriginal;
        }
    }

    [HarmonyPatch(typeof(CustomGameScreen), "ResetUI")]
    internal static class Patch_LobbyReset
    {
        private static void Postfix(CustomGameScreen __instance) => Plugin.Safe("lobby reset", () => PayloadLobby.AfterResetUI(__instance));
    }

    [HarmonyPatch(typeof(GlobalChat), "OnLobbyMessage")]
    internal static class Patch_LobbyMessage
    {
        private static void Prefix(LobbyMessagePacket packet) => Plugin.Safe("lobby message", () => PayloadLobby.OnLobbyMessage(packet));
    }

    /// <summary>"/payload" en partie : envoie "!payload" (relance la distribution chez tout le monde).</summary>
    [HarmonyPatch(typeof(PlayManager), nameof(PlayManager.SendChatOrCommand))]
    internal static class Patch_SlashPayload
    {
        private static bool Prefix(string text)
        {
            if (text == null || !text.Trim().Equals("/payload", System.StringComparison.OrdinalIgnoreCase)) return true;
            Plugin.Safe("slash payload", () => NetworkManager.Instance?.SendChat(PayloadGame.RetryCommand));
            return false;
        }
    }
}
