using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mindnight;
using UnityEngine;

namespace MoreGamemodes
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
        /// <summary>Partie de test lancee en mode ALPHAS.</summary>
        public static bool AlphasSelected => bridge != null && Get<bool>("AlphasSelected");

        /// <summary>Cherche QualityOfLife quelques fois apres le lancement (ordre de chargement des mods inconnu).</summary>
        public static void Tick()
        {
            if (requested || attempts >= 15 || Time.unscaledTime < nextAttempt) return;
            attempts++;
            nextAttempt = Time.unscaledTime + 2f;
            bridge = AccessTools.TypeByName("QualityOfLife.SandboxBridge");
            if (bridge == null) return;
            bridge.GetField("MoreGamemodesAvailable", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, true);
            requested = true;
            Plugin.Log.LogInfo("More Game Modes: QualityOfLife found, its offline test game offers the PAYLOAD and ALPHAS modes.");
        }

        private static bool HasProperty(string property) => bridge?.GetProperty(property, BindingFlags.Public | BindingFlags.Static) != null;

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
            // Payload choisi par la partie de test selon le role demande ; -1 : c'est toi l'Admin, ton mod le choisit.
            int payload = HasProperty("PayloadSlot") ? Get<int>("PayloadSlot") : local;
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
            if (payload < 0) payload = PayloadGame.PayloadSlot; // choisi par ton mod (tu es l'Admin)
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

        // ------------------------------------------------------------------ mode ALPHAS

        /// <summary>
        /// Les bots font comme de vrais joueurs : si le joueur 1 est un bot, il tire et envoie les alignements, puis
        /// chaque bot confirme ce qu'il a recu, et le bot qui a distribue annonce le resultat.
        /// </summary>
        public static IEnumerator PlayAlphasBots(PlayManager pm)
        {
            int local = Get<int>("LocalSlot");
            int first = Get<int>("FirstSlot");
            int[] bots = Get<int[]>("Bots") ?? new int[0];
            bool botHandsOut = first != local;

            if (botHandsOut)
            {
                yield return new WaitForSeconds(0.3f + (float)rng.NextDouble() * 0.3f);
                if (!RunningAlphas(pm)) yield break;
                var slots = pm.GuysList.Where(g => g != null).Select(g => g.Slot).OrderBy(_ => rng.Next()).ToList();
                var c = AlphasGame.Composition(slots.Count) ?? new[] { slots.Count / 2, slots.Count / 2, slots.Count % 2 };
                int m = 0;
                for (int i = 0; i < slots.Count; i++)
                    if (i < c[0] || (i >= c[0] + c[1] && rng.Next(2) == 0)) m |= 1 << slots[i];
                BotChat(first, AlphasGame.EncodeFor(AlphasGame.Kind.Assign, m));
            }

            // chaque bot (sauf celui qui a distribue) confirme une fois les alignements recus
            float t0 = Time.time;
            while (AlphasGame.Mask < 0 && Time.time < t0 + 6f) { if (!RunningAlphas(pm)) yield break; yield return null; }
            int mask = AlphasGame.Mask;
            if (mask < 0) yield break;
            foreach (int b in bots.Where(b => b != first).OrderBy(_ => rng.Next()))
            {
                yield return new WaitForSeconds(0.2f + (float)rng.NextDouble() * 0.4f);
                if (!RunningAlphas(pm)) yield break;
                BotChat(b, AlphasGame.EncodeFor(AlphasGame.Kind.Ack, mask));
            }
            if (!botHandsOut) yield break;
            yield return new WaitForSeconds(2f);
            if (RunningAlphas(pm)) BotChat(first, AlphasGame.ReadyText());
        }

        private static bool RunningAlphas(PlayManager pm) => AlphasSelected && PlayManager.Instance == pm;
    }
}
