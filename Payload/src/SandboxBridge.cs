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
    /// Partie de test hors ligne de QualityOfLife (si ce mod est installe) : on lui signale que le mode PAYLOAD
    /// existe, et quand il est choisi, nos bots y jouent l'Admin et le Scriptie (l'Admin te choisit comme Payload).
    /// Tout passe par reflexion : le mod Payload fonctionne aussi sans QualityOfLife.
    /// </summary>
    internal static class SandboxBridge
    {
        private static Type bridge;
        private static bool requested;
        private static int attempts;
        private static float nextAttempt;
        private static readonly System.Random rng = new System.Random();

        public static bool Active => bridge != null && Get<bool>("Active");
        /// <summary>Partie de test lancee en mode PAYLOAD.</summary>
        public static bool PayloadSelected => bridge != null && Get<bool>("PayloadSelected");

        /// <summary>Cherche QualityOfLife quelques fois apres le lancement (ordre de chargement des mods inconnu).</summary>
        public static void Tick()
        {
            if (requested || attempts >= 15 || Time.unscaledTime < nextAttempt) return;
            attempts++;
            nextAttempt = Time.unscaledTime + 2f;
            bridge = AccessTools.TypeByName("QualityOfLife.SandboxBridge");
            if (bridge == null) return;
            bridge.GetField("PayloadAvailable", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, true);
            requested = true;
            Plugin.Log.LogInfo("Payload: QualityOfLife found, its offline test game offers the PAYLOAD mode.");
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
            // roles MAINFRAME tires par la partie de test (Admin parmi les agents, Scriptie a partir de 7 joueurs)
            int admin = Get<int>("AdminSlot");
            int scriptie = Get<int>("ScriptieSlot");
            // l'Admin choisit le Payload au hasard parmi les agents simples (toi compris)
            var agents = bots.Where(b => !hackers.Contains(b) && b != admin).Concat(new[] { local }).ToList();
            int payload = Get<bool>("TestPayloadIsLocal") ? local : agents[rng.Next(agents.Count)];
            Plugin.Log.LogInfo($"Payload (test game): Admin = slot {admin}, Scriptie = slot {scriptie}, Payload = slot {payload} (you are slot {local}).");

            float t0 = Time.time;
            var order = bots.OrderBy(_ => rng.Next()).ToList();
            // tour 1 : chaque bot parle a un instant au hasard dans la premiere demi-seconde
            var times = order.Select(_ => 0.2f + (float)rng.NextDouble() * 0.3f).OrderBy(t => t).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                while (Time.time < t0 + times[i]) { if (!Running(pm)) yield break; yield return null; }
                int b = order[i];
                var kind = b == admin ? PayloadGame.Kind.Admin : b == scriptie ? PayloadGame.Kind.Scriptie : PayloadGame.Kind.Nothing;
                BotChat(b, PayloadGame.Encode(kind, b == admin ? payload : -1));
            }
            // tour 2 : un bot Payload confirme, les autres ne disent rien de particulier
            while (Time.time < t0 + PayloadGame.Round2) { if (!Running(pm)) yield break; yield return null; }
            foreach (int b in order)
            {
                yield return new WaitForSeconds((float)rng.NextDouble() * 0.04f);
                if (!Running(pm)) yield break;
                var kind = b == payload ? (admin >= 0 && scriptie >= 0 ? PayloadGame.Kind.PayloadReady : PayloadGame.Kind.PayloadMissing) : PayloadGame.Kind.Nothing;
                BotChat(b, PayloadGame.Encode(kind, -1));
            }
            // tour 3 : si le joueur 1 est un bot, c'est lui qui annonce
            while (Time.time < t0 + PayloadGame.Round3 + 0.1f) { if (!Running(pm)) yield break; yield return null; }
            if (first != local) BotChat(first, PayloadGame.ReadyText());
        }

        private static bool Running(PlayManager pm) => PayloadSelected && PlayManager.Instance == pm;
    }
}
