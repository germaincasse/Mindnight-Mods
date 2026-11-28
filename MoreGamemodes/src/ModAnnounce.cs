using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Chat;
using Mindnight.UI.Screens;
using Steamworks;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Annonce "[PlimpMods] More Game Modes 2.3" dans le chat du lobby custom, pour un joueur qui n'a pas Quality Of
    /// Life (sinon c'est QoL qui l'envoie, avec la liste des deux mods, et qui affiche les icones). Message ordinaire,
    /// jamais envoye en partie ; memes moments que celle de QoL (ModBadges) : en arrivant parmi des joueurs qui ne l'ont
    /// pas vue, et en reponse a l'annonce d'un joueur arrive apres.
    /// </summary>
    internal static class ModAnnounce
    {
        private const string Tag = "[PlimpMods]";
        private const string QolGuid = "plimpton.mindnight.qualityoflife";

        private static readonly HashSet<string> announcedTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string lobbyId, myName;
        private static List<string> lobbyNames = new List<string>();
        private static bool scheduled;
        private static float sendAt;

        /// <summary>Quality Of Life est la : c'est lui qui annonce les deux mods.</summary>
        private static bool QolPresent => Chainloader.PluginInfos.ContainsKey(QolGuid);

        private static string Message() => Tag + " " + ModInfo.Name + " " + ModInfo.Version;

        public static void OnLobbyMessage(LobbyMessagePacket packet)
        {
            if (QolPresent || packet?.Message == null || !packet.Message.StartsWith(Tag + " ")) return;
            string name = packet.Sender?.Nickname;
            if (string.IsNullOrEmpty(name)) return;
            if (!IsMe(name) && !announcedTo.Contains(name)) Schedule(UnityEngine.Random.Range(1f, 2.5f));
        }

        public static void OnLobbyReset(CustomGameScreen screen)
        {
            if (QolPresent) return;
            var config = Traverse.Create(screen).Property("LobbyConfig").GetValue<LobbyInfoPacket>();
            if (config?.Players == null) return;
            string me = null;
            try { me = SteamUser.GetSteamID().m_SteamID.ToString(); } catch { }
            var mine = config.Players.FirstOrDefault(p => p != null && !string.IsNullOrEmpty(me) && p.SteamId == me);
            if (mine != null) myName = mine.Nickname;
            lobbyNames = config.Players.Where(p => p != null && !string.IsNullOrEmpty(p.Nickname)).Select(p => p.Nickname).ToList();
            string id = config.LobbyID ?? "";
            if (id == lobbyId) return;
            lobbyId = id;
            if (lobbyNames.Any(n => !IsMe(n) && !announcedTo.Contains(n))) Schedule(UnityEngine.Random.Range(0.8f, 2f));
        }

        private static bool IsMe(string name) => !string.IsNullOrEmpty(myName) && string.Equals(name, myName, StringComparison.OrdinalIgnoreCase);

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
            if (NetworkManager.Instance == null || PlayManager.Instance != null || string.IsNullOrEmpty(myName)) yield break;
            if (UnityEngine.Object.FindObjectOfType<CustomGameScreen>() == null) yield break;
            NetworkManager.Instance.Send(new LobbyMessagePacket { Message = Message() });
            foreach (var n in lobbyNames) announcedTo.Add(n);
            Plugin.Log.LogInfo("More Game Modes announced in the lobby chat.");
        }
    }

    [HarmonyPatch(typeof(GlobalChat), "OnLobbyMessage")]
    internal static class Patch_ModAnnounceMessage
    {
        private static void Prefix(LobbyMessagePacket packet) => Plugin.Safe("mod announce message", () => ModAnnounce.OnLobbyMessage(packet));
    }

    [HarmonyPatch(typeof(CustomGameScreen), "ResetUI")]
    internal static class Patch_ModAnnounceLobby
    {
        private static void Postfix(CustomGameScreen __instance) => Plugin.Safe("mod announce lobby", () => ModAnnounce.OnLobbyReset(__instance));
    }
}
