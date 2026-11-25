using System;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight.Data;
using Mindnight.UI.Chat;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Easter egg : dans le chat global du menu (pas dans les lobbys ni en partie), le nom de Plimpton s'affiche en orange
    /// chez tous ceux qui ont le mod, chez lui aussi (le jeu met ses propres messages en vert), et le survol de ses messages
    /// dit "hey :)". C'est seulement l'affichage : rien n'est ajoute aux messages, les joueurs sans le mod les voient
    /// normalement.
    /// </summary>
    internal static class GlobalChatName
    {
        private const string Owner = "Plimpton";
        private const string Color = "#FF8A1E";
        private const string Tip = "hey :)";

        // Le jeu prepare "[heure][<color=...><noparse>Nom</noparse></color>]: " : on ne change que la couleur du nom.
        private static readonly Regex nameColor = new Regex("<color=[^>]*>(?=<noparse>)");

        public static bool IsOwner(GlobalChatMessage message) =>
            string.Equals(message.Username?.Trim(), Owner, StringComparison.OrdinalIgnoreCase);

        public static string Recolor(string from) =>
            string.IsNullOrEmpty(from) ? from : nameColor.Replace(from, "<color=" + Color + ">", 1);

        /// <summary>Infobulle sur toute la ligne du message (son texte est deja cliquable : il ouvre le profil Steam).</summary>
        public static void AddTip(RectTransform line)
        {
            var text = line != null ? line.GetComponentInChildren<ChatLogText>(true) : null;
            if (text != null) UIKit.Tooltip(text.gameObject, Tip);
        }
    }

    [HarmonyPatch(typeof(ChatLog), nameof(ChatLog.Print))]
    internal static class Patch_GlobalChatName
    {
        /// <summary>globalChatMessage n'est fourni que pour un message du chat global (nouveau ou de l'historique).</summary>
        private static void Prefix(ChatLog __instance, ref string from, GlobalChatMessage globalChatMessage)
        {
            if (!Applies(__instance, globalChatMessage)) return;
            try { from = GlobalChatName.Recolor(from); }
            catch (Exception e) { Plugin.Log.LogWarning("Global chat name: " + e.Message); }
        }

        private static void Postfix(ChatLog __instance, GlobalChatMessage globalChatMessage, RectTransform __result)
        {
            if (!Applies(__instance, globalChatMessage)) return;
            try { GlobalChatName.AddTip(__result); }
            catch (Exception e) { Plugin.Log.LogWarning("Global chat tip: " + e.Message); }
        }

        private static bool Applies(ChatLog log, GlobalChatMessage message) =>
            message != null && log.Channel == ChatChannel.General && GlobalChatName.IsOwner(message);
    }
}
