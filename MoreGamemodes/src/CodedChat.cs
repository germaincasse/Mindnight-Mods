using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Chat;
using TMPro;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Messages codes "[ALPHAS] XXXXXXXXXXXXXXXXXXXX", "[PAYLOAD] ...", "[MG] ..." (20 caracteres, ou plus pour les cles
    /// et les champs chiffres de SecretChannel) : lus par le mod a leur arrivee, jamais
    /// affiches (ni ligne de chat ni bulle), chez l'envoyeur comme chez les autres (le jeu n'affiche un message, meme
    /// le sien, qu'a son retour du serveur). Seuls les joueurs sans le mod les voient.
    /// </summary>
    internal static class CodedChat
    {
        private static readonly Regex coded = new Regex(@"\[(ALPHAS|PAYLOAD|MG)\]\s+[0-9A-Z]{16,70}\s*$");
        // Message d'une ancienne version ou le serveur a remplace deux caracteres par un emoji : illisible, mais on le cache
        // aussi. Le jeu n'affiche jamais de balise "sprite" tapee par un joueur : elle vient toujours du serveur.
        private static readonly Regex codedEmoji = new Regex(@"\[(ALPHAS|PAYLOAD|MG)\]\s+(?=.*<sprite)(?:[0-9A-Z]|<sprite[^>]*>){8,}\s*$");
        private static readonly Regex sprites = new Regex("<sprite[^>]*>");
        private static readonly Regex tags = new Regex("<(?!sprite)[^>]*>");
        private static readonly AccessTools.FieldRef<ChatLog, RectTransform> ContentRef = AccessTools.FieldRefAccess<ChatLog, RectTransform>("ChatContent");
        private static float next;

        public static bool IsCoded(string message)
        {
            if (message == null) return false;
            string m = message.Trim();
            return coded.IsMatch(m) || (codedEmoji.IsMatch(m) && sprites.Replace(m, "").Length >= 10);
        }

        /// <summary>Message code : deja lu par le mod, on ne l'affiche pas.</summary>
        public static bool ShouldHide(string message) => IsCoded(message);

        /// <summary>
        /// Reconnexion : le jeu reaffiche l'historique du chat sans passer par la reception normale. On en retire les
        /// messages codes, en rejouant les deplacements de siege (les modes de jeu gardent deja leur etat).
        /// </summary>
        public static void OnReplay(MatchUpdatePacket packet)
        {
            if (packet?.Chat == null) return;
            var kept = new System.Collections.Generic.List<ChatMessage>();
            foreach (var m in packet.Chat)
            {
                if (m == null || !IsCoded(m.Message)) { kept.Add(m); continue; }
                if (m.Message.StartsWith(SeatMove.Prefix))
                    Plugin.Safe("seat replay", () => SeatMove.OnChat(new ReceiveChatPacket { Slot = m.PlayerSlot, Message = m.Message }));
            }
            if (kept.Count != packet.Chat.Count)
            {
                packet.Chat.Clear();
                packet.Chat.AddRange(kept);
            }
        }

        /// <summary>Filet de securite : retire du chat une ligne codee qui serait passee par un autre chemin.</summary>
        public static void Tick()
        {
            var pm = PlayManager.Instance;
            if (pm == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f;
            var log = pm.ui?.ChatControl?.chatLog;
            if (log == null) return;
            var content = ContentRef(log);
            if (content == null) return;
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                var child = content.GetChild(i);
                if (!child.gameObject.activeSelf) continue;
                var tmp = child.GetComponent<TextMeshProUGUI>();
                if (tmp == null || !IsCoded(tags.Replace(tmp.text ?? "", ""))) continue;
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
        }
    }
}

namespace MoreGamemodes
{
    [HarmonyPatch(typeof(GameSession), "OnMatchUpdate")]
    internal static class Patch_CodedReplay
    {
        private static void Prefix(MatchUpdatePacket packet) => Plugin.Safe("coded replay", () => CodedChat.OnReplay(packet));
    }
}
