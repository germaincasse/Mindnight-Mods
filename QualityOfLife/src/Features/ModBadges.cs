using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Bootstrap;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Chat;
using Mindnight.UI.Screens;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Lobby custom : chaque joueur qui a les mods le dit dans le chat, en clair ("[PlimpMods] Quality Of Life 7.1 +
    /// More Game Modes 2.3"), et son nom recoit une icone. Message ordinaire, sans signature : seul le format exact est
    /// verifie. Jamais envoye en partie, seulement dans le chat du lobby : en arrivant dans un lobby ou il y a des joueurs
    /// qui ne l'ont pas vu, et en reponse a l'annonce d'un joueur arrive apres la notre (il n'a pas vu la notre).
    /// L'icone (piece de puzzle) est a droite de la ligne du joueur, hors du cadre de la liste ; au survol, tous ses mods.
    /// Les icones restent pour la session (lobbies d'apres-partie).
    /// </summary>
    internal static class ModBadges
    {
        public const string Tag = "[PlimpMods]";
        public const string MoreGamemodesGuid = "plimpton.mindnight.moregamemodes";
        private static readonly Regex Format = new Regex(@"^\[PlimpMods\] ((?:Quality Of Life|More Game Modes) \d+(?:\.\d+)*)(?: \+ ((?:Quality Of Life|More Game Modes) \d+(?:\.\d+)*))?$");

        private sealed class Info
        {
            public string Mods;
            public bool Qol;
        }

        private static readonly Dictionary<string, Info> byName = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> announcedTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<LobbyUserPanel, string> panels = new Dictionary<LobbyUserPanel, string>();

        private static string lobbyId, myName;
        private static List<string> lobbyNames = new List<string>();
        private static bool scheduled;
        private static float sendAt;

        // ------------------------------------------------------------------ message

        /// <summary>Le message : nos mods et leurs versions.</summary>
        public static string Message()
        {
            var parts = new List<string> { ModInfo.Name + " " + ModInfo.Version };
            if (Chainloader.PluginInfos.TryGetValue(MoreGamemodesGuid, out var mg) && mg?.Metadata != null)
                parts.Add(mg.Metadata.Name + " " + mg.Metadata.Version);
            return Tag + " " + string.Join(" + ", parts.ToArray());
        }

        // ------------------------------------------------------------------ chat du lobby

        /// <summary>Annonce recue (format exact) : icone sur le nom de l'envoyeur.</summary>
        public static void OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (packet?.Message == null || !packet.Message.StartsWith(Tag)) return;
            var m = Format.Match(packet.Message.Trim());
            string name = packet.Sender?.Nickname;
            if (!m.Success || string.IsNullOrEmpty(name)) return;
            string mods = packet.Message.Trim().Substring(Tag.Length).Trim();
            byName[name] = new Info { Mods = mods, Qol = mods.IndexOf(ModInfo.Name, StringComparison.OrdinalIgnoreCase) >= 0 };
            RefreshPanels();
            // arrive apres notre annonce : il ne l'a pas vue, on la refait
            if (!IsMe(name) && !announcedTo.Contains(name)) Schedule(UnityEngine.Random.Range(1f, 2.5f));
        }

        /// <summary>Lobby (mis a jour a chaque arrivee) : nouvelle annonce si on arrive parmi des joueurs qui ne l'ont pas vue.</summary>
        public static void OnLobbyReset(CustomGameScreen screen)
        {
            var config = Traverse.Create(screen).Property("LobbyConfig").GetValue<LobbyInfoPacket>();
            if (config?.Players == null) return;
            string me = MySteamId();
            var mine = config.Players.FirstOrDefault(p => p != null && !string.IsNullOrEmpty(me) && p.SteamId == me);
            if (mine != null) myName = mine.Nickname;
            lobbyNames = config.Players.Where(p => p != null && !string.IsNullOrEmpty(p.Nickname)).Select(p => p.Nickname).ToList();
            string id = config.LobbyID ?? "";
            if (id == lobbyId) return;
            lobbyId = id;
            // nouveau lobby : seulement s'il y a des joueurs qui n'ont pas vu notre annonce (pas apres une partie)
            if (lobbyNames.Any(n => !IsMe(n) && !announcedTo.Contains(n))) Schedule(UnityEngine.Random.Range(0.8f, 2f));
        }

        private static bool IsMe(string name) => !string.IsNullOrEmpty(myName) && string.Equals(name, myName, StringComparison.OrdinalIgnoreCase);

        private static string MySteamId()
        {
            try { return SteamUser.GetSteamID().m_SteamID.ToString(); } catch { return null; }
        }

        private static void Schedule(float delay)
        {
            sendAt = Mathf.Max(sendAt, Time.unscaledTime + delay);
            if (scheduled || Plugin.Instance == null) return;
            scheduled = true;
            Plugin.Instance.StartCoroutine(Send());
        }

        private static IEnumerator Send()
        {
            while (Time.unscaledTime < sendAt) yield return null;
            scheduled = false;
            // seulement dans un lobby custom (pas en partie)
            if (NetworkManager.Instance == null || PlayManager.Instance != null || string.IsNullOrEmpty(myName)) yield break;
            if (UnityEngine.Object.FindObjectOfType<CustomGameScreen>() == null) yield break;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = Message() });
            foreach (var n in lobbyNames) announcedTo.Add(n);
            Plugin.Log.LogInfo("Mods announced in the lobby chat.");
        }

        // ------------------------------------------------------------------ icones dans la liste des joueurs

        public static void OnLobbyPanel(LobbyUserPanel panel, LobbyPlayer player)
        {
            if (panel == null || player == null) return;
            panels[panel] = player.Nickname;
            Apply(panel, player.Nickname);
        }

        private static void RefreshPanels()
        {
            foreach (var p in panels.Keys.Where(p => p == null).ToList()) panels.Remove(p);
            foreach (var kv in panels) Apply(kv.Key, kv.Value);
        }

        private const float IconSize = 32f; // 16 texels x 2 : pixels nets

        /// <summary>Piece de puzzle a droite de la ligne du joueur, hors du cadre de la liste ; au survol, ses mods.</summary>
        private static void Apply(LobbyUserPanel panel, string nickname)
        {
            var row = (RectTransform)panel.transform;
            byName.TryGetValue(nickname ?? "", out var info);
            var icon = row.Find("QolModBadge") as RectTransform;
            if (info == null)
            {
                if (icon != null) icon.gameObject.SetActive(false);
                return;
            }
            if (icon == null)
            {
                var img = UIKit.Image(row, "QolModBadge", PixelArt.PuzzleIcon(), Color.white, true);
                icon = img.rectTransform;
                icon.anchorMin = icon.anchorMax = new Vector2(1f, 0.5f);
                icon.pivot = new Vector2(0f, 0.5f);
                icon.anchoredPosition = new Vector2(12f, 0f);
                icon.sizeDelta = new Vector2(IconSize, IconSize);
                var le = icon.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
                le.ignoreLayout = true;
            }
            icon.gameObject.SetActive(true);
            UIKit.Tooltip(icon.gameObject, "Mods: " + info.Mods);
        }
    }

    [HarmonyPatch(typeof(GlobalChat), "OnLobbyMessage")]
    internal static class Patch_ModBadgesMessage
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(LobbyMessagePacket packet) => Features.Safe("mod badges message", () => ModBadges.OnLobbyMessage(packet));
    }

    [HarmonyPatch(typeof(CustomGameScreen), "ResetUI")]
    internal static class Patch_ModBadgesLobby
    {
        private static void Postfix(CustomGameScreen __instance) => Features.Safe("mod badges lobby", () => ModBadges.OnLobbyReset(__instance));
    }

    [HarmonyPatch(typeof(LobbyUserPanel), nameof(LobbyUserPanel.SetPlayer))]
    internal static class Patch_ModBadgesPanel
    {
        [HarmonyPriority(Priority.Low)]
        private static void Postfix(LobbyUserPanel __instance, LobbyPlayer lobbyPlayer) =>
            Features.Safe("mod badges panel", () => ModBadges.OnLobbyPanel(__instance, lobbyPlayer));
    }
}
