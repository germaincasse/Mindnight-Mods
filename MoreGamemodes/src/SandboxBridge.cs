using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mindnight;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Partie de test hors ligne de QualityOfLife (si ce mod est installe) : on lui signale que les modes PAYLOAD et
    /// ALPHAS existent, et quand l'un est choisi, nos bots y jouent comme de vrais joueurs (chacun avec sa paire de cles).
    /// Tout passe par reflexion : les modes fonctionnent aussi sans QualityOfLife.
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

        private static int Seats(PlayManager pm) => pm.GuysList.Count == 0 ? 0 : pm.GuysList.Max(g => g.Slot) + 1;

        /// <summary>Chaque bot publie sa cle, puis on attend celles de tout le monde (la tienne comprise).</summary>
        private static IEnumerator SendKeys(PlayManager pm, SecretChannel ch, Dictionary<int, Identity> ids, Func<bool> running)
        {
            float t0 = Time.time;
            var order = ids.Keys.OrderBy(_ => rng.Next()).ToList();
            var times = order.Select(_ => 0.1f + (float)rng.NextDouble() * 0.3f).OrderBy(t => t).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                while (Time.time < t0 + times[i]) { if (!running()) yield break; yield return null; }
                BotChat(order[i], ch.KeyMessage(ids[order[i]]));
            }
            while (!pm.GuysList.All(g => ch.HasKey(g.Slot)) && Time.time < t0 + 3f) { if (!running()) yield break; yield return null; }
        }

        // ------------------------------------------------------------------ mode PAYLOAD

        /// <summary>Les bots font les memes tours de messages que de vrais joueurs : cle, champs chiffres, annonce.</summary>
        public static IEnumerator PlayBots(PlayManager pm)
        {
            int local = Get<int>("LocalSlot");
            int first = Get<int>("FirstSlot");
            int[] hackers = Get<int[]>("Hackers") ?? new int[0];
            int[] bots = Get<int[]>("Bots") ?? new int[0];
            // roles MAINFRAME tires par la partie de test (Admin parmi les agents, Nuker parmi les hackers, Scriptie a 7+)
            int admin = Get<int>("AdminSlot");
            int scriptie = Get<int>("ScriptieSlot");
            int nuker = HasProperty("NukerSlot") ? Get<int>("NukerSlot") : -1;
            bool withScriptie = PayloadGame.DecoyRole(pm.GuysList.Count) == Mindnight.Data.GuyRole.Scriptie;
            int decoy = withScriptie ? scriptie : nuker;
            // Payload choisi par la partie de test selon le role demande ; -1 : c'est toi l'Admin, ton mod le choisit.
            int payload = HasProperty("PayloadSlot") ? Get<int>("PayloadSlot") : local;
            Plugin.Log.LogInfo($"Payload (test game): Admin = slot {admin}, decoy = slot {decoy} ({(withScriptie ? "Scriptie" : "Nuker")}), Payload = slot {payload} (you are slot {local}).");

            var ch = PayloadGame.Channel;
            var ids = bots.ToDictionary(b => b, b => ch.NewIdentity());
            float t0 = Time.time;
            yield return SendKeys(pm, ch, ids, () => Running(pm));
            if (!Running(pm)) yield break;

            int seats = Seats(pm);
            foreach (int b in bots.OrderBy(_ => rng.Next()))
            {
                yield return new WaitForSeconds(0.05f + (float)rng.NextDouble() * 0.15f);
                if (!Running(pm)) yield break;
                Func<int, byte> data = r => PayloadGame.DataNone;
                if (b == admin) data = r => r == payload ? PayloadGame.DataAdmin : PayloadGame.DataNone;
                else if (b == decoy) data = r => !withScriptie && hackers.Contains(r) ? PayloadGame.DataNone : PayloadGame.DataDecoy;
                BotChat(b, ch.Vector(ids[b], PayloadGame.TypeRoles, b, seats, data));
            }
            // si le joueur 1 est un bot, c'est lui qui annonce
            while (!PayloadGame.Ready && Time.time < t0 + PayloadGame.AnnounceBy) { if (!Running(pm)) yield break; yield return null; }
            yield return new WaitForSeconds(0.4f);
            if (Running(pm) && first != local) BotChat(first, PayloadGame.ReadyText());
        }

        /// <summary>Fin de partie : un Admin bot dit qui etait le Payload, comme le ferait son mod.</summary>
        public static void RevealPayloadBots()
        {
            int local = Get<int>("LocalSlot");
            int admin = Get<int>("AdminSlot");
            int payload = HasProperty("PayloadSlot") ? Get<int>("PayloadSlot") : -1;
            if (admin >= 0 && admin != local && payload >= 0) BotChat(admin, PayloadGame.RevealFor(payload));
        }

        private static bool Running(PlayManager pm) => PayloadSelected && PlayManager.Instance == pm;

        // ------------------------------------------------------------------ mode ALPHAS

        /// <summary>Alignements de depart de la partie de test, connus des bots (-1 avant la distribution).</summary>
        public static int AlphasMask { get; private set; } = -1;

        /// <summary>Alignement reel d'un siege pour les bots de la partie de test (0 hors partie de test).</summary>
        public static int AlphasTruth(int slot)
        {
            if (!AlphasSelected || AlphasMask < 0 || slot < 0) return 0;
            bool alpha = ((AlphasMask >> slot) & 1) == 1 || AlphasGame.AlignmentOf(slot) == AlphasGame.Alpha;
            return alpha ? AlphasGame.Alpha : AlphasGame.Beta;
        }

        private static byte Bit(int mask, int slot) => (byte)(((mask >> slot) & 1) == 1 ? AlphasGame.Alpha : AlphasGame.Beta);

        /// <summary>
        /// Les bots font comme de vrais joueurs : chacun publie sa cle ; si le joueur 1 est un bot, il tire et envoie les
        /// alignements ; puis chaque bot envoie le sien a ses coequipiers, et le bot qui a distribue annonce le resultat.
        /// </summary>
        public static IEnumerator PlayAlphasBots(PlayManager pm)
        {
            AlphasMask = -1;
            int local = Get<int>("LocalSlot");
            int first = Get<int>("FirstSlot");
            int[] bots = Get<int[]>("Bots") ?? new int[0];
            int[] hackers = Get<int[]>("Hackers") ?? new int[0];
            bool botHandsOut = first != local;

            var ch = AlphasGame.Channel;
            var ids = bots.ToDictionary(b => b, b => ch.NewIdentity());
            yield return SendKeys(pm, ch, ids, () => RunningAlphas(pm));
            if (!RunningAlphas(pm)) yield break;
            int seats = Seats(pm);

            if (botHandsOut)
            {
                yield return new WaitForSeconds(0.1f + (float)rng.NextDouble() * 0.2f);
                if (!RunningAlphas(pm)) yield break;
                var slots = pm.GuysList.Where(g => g != null).Select(g => g.Slot).OrderBy(_ => rng.Next()).ToList();
                var c = AlphasGame.Composition(slots.Count) ?? new[] { slots.Count / 2, slots.Count / 2, slots.Count % 2 };
                int m = 0;
                for (int i = 0; i < slots.Count; i++)
                    if (i < c[0] || (i >= c[0] + c[1] && rng.Next(2) == 0)) m |= 1 << slots[i];
                AlphasMask = m;
                BotChat(first, ch.Vector(ids[first], AlphasGame.TypeDeal, first, seats, r => Bit(m, r)));
            }
            else
            {
                // c'est toi qui distribues : les bots lisent ton tirage (hors ligne, rien a cacher)
                float t0 = Time.time;
                while (AlphasGame.FullMask < 0 && Time.time < t0 + 6f) { if (!RunningAlphas(pm)) yield break; yield return null; }
                AlphasMask = AlphasGame.FullMask;
            }
            int mask = AlphasMask;
            if (mask < 0) yield break;

            // chaque bot envoie son alignement a ses coequipiers hackers (ce message vaut "bien recu")
            foreach (int b in bots.OrderBy(_ => rng.Next()))
            {
                yield return new WaitForSeconds(0.2f + (float)rng.NextDouble() * 0.4f);
                if (!RunningAlphas(pm)) yield break;
                bool hacker = hackers.Contains(b);
                byte mine = Bit(mask, b);
                BotChat(b, ch.Vector(ids[b], AlphasGame.TypeShare, b, seats, r => hacker && hackers.Contains(r) ? mine : (byte)0));
            }
            if (!botHandsOut) yield break;
            yield return new WaitForSeconds(2f);
            if (RunningAlphas(pm)) BotChat(first, AlphasGame.ReadyText());
        }

        /// <summary>Fin de partie : chaque bot revele son alignement de depart, comme le ferait son mod.</summary>
        public static IEnumerator RevealAlphasBots(PlayManager pm)
        {
            int mask = AlphasMask;
            int[] bots = Get<int[]>("Bots") ?? new int[0];
            if (mask < 0) yield break;
            foreach (int b in bots.OrderBy(_ => rng.Next()))
            {
                yield return new WaitForSeconds(0.1f + (float)rng.NextDouble() * 0.2f);
                if (PlayManager.Instance != pm) yield break;
                BotChat(b, AlphasGame.RevealFor(Bit(mask, b), false));
            }
        }

        private static bool RunningAlphas(PlayManager pm) => AlphasSelected && PlayManager.Instance == pm;
    }
}
