using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mindnight;
using UnityEngine;

namespace Payload
{
    /// <summary>
    /// Partie de test hors ligne de QualityOfLife (si ce mod est installe) : on lui demande une partie MAINFRAME,
    /// et nos bots y jouent l'Admin et le Scriptie (l'Admin te choisit comme Payload). Tout passe par reflexion :
    /// le mod Payload fonctionne aussi sans QualityOfLife.
    /// </summary>
    internal static class SandboxBridge
    {
        private static Type bridge;
        private static bool requested;
        private static int attempts;
        private static float nextAttempt;
        private static readonly System.Random rng = new System.Random();

        public static bool Active => bridge != null && Get<bool>("Active");

        /// <summary>Cherche QualityOfLife quelques fois apres le lancement (ordre de chargement des mods inconnu).</summary>
        public static void Tick()
        {
            if (requested || attempts >= 15 || Time.unscaledTime < nextAttempt) return;
            attempts++;
            nextAttempt = Time.unscaledTime + 2f;
            bridge = AccessTools.TypeByName("QualityOfLife.SandboxBridge");
            if (bridge == null) return;
            bridge.GetField("MainframeRequested", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, true);
            requested = true;
            Plugin.Log.LogInfo("Payload: QualityOfLife found, its offline test games will be MAINFRAME games with the Payload role.");
        }

        private static T Get<T>(string property)
        {
            var p = bridge?.GetProperty(property, BindingFlags.Public | BindingFlags.Static);
            return p != null ? (T)p.GetValue(null) : default(T);
        }

        private static void BotChat(int slot, string text) =>
            bridge?.GetMethod("BotChat", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { slot, text });

        /// <summary>Les bots font les memes trois tours de messages que de vrais joueurs.</summary>
        public static IEnumerator PlayBots(PlayManager pm)
        {
            int local = Get<int>("LocalSlot");
            int first = Get<int>("FirstSlot");
            int[] hackers = Get<int[]>("Hackers") ?? new int[0];
            int[] bots = Get<int[]>("Bots") ?? new int[0];
            var agents = bots.Where(b => !hackers.Contains(b)).ToList();
            int admin = agents.Count > 0 ? agents[rng.Next(agents.Count)] : -1;
            int scriptie = hackers.Length > 0 ? hackers[rng.Next(hackers.Length)] : -1;
            Plugin.Log.LogInfo($"Payload (test game): Admin = slot {admin}, Scriptie = slot {scriptie}, Payload = you (slot {local}).");

            float t0 = Time.time;
            var order = bots.OrderBy(_ => rng.Next()).ToList();
            foreach (int b in order)
            {
                yield return new WaitForSeconds(0.1f + (float)rng.NextDouble() * 0.25f);
                if (!Running(pm)) yield break;
                var kind = b == admin ? PayloadGame.Kind.Admin : b == scriptie ? PayloadGame.Kind.Scriptie : PayloadGame.Kind.Nothing;
                BotChat(b, PayloadGame.Encode(kind, b == admin ? local : -1));
            }
            while (Time.time < t0 + 3.7f) { if (!Running(pm)) yield break; yield return null; }
            foreach (int b in order)
            {
                yield return new WaitForSeconds(0.05f + (float)rng.NextDouble() * 0.15f);
                if (!Running(pm)) yield break;
                BotChat(b, PayloadGame.Encode(PayloadGame.Kind.Nothing, -1));
            }
            while (Time.time < t0 + 6.7f) { if (!Running(pm)) yield break; yield return null; }
            if (first != local) BotChat(first, PayloadGame.ReadyText());
        }

        private static bool Running(PlayManager pm) => Active && PlayManager.Instance == pm;
    }
}
