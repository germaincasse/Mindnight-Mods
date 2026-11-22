using System;
using System.Collections.Generic;
using System.Linq;
using Mindnight;
using Mindnight.Packets.Clientbound;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>Partie en cours : references du jeu, numerotation des joueurs, session locale.</summary>
    internal static class Game
    {
        public static PlayManager PM;
        public static bool Restored;

        private static readonly Dictionary<int, int> numbers = new Dictionary<int, int>();

        public static SessionData S => Store.Current;

        public static bool Active => PM != null && Store.Current != null;

        public static void OnInit(PlayManager pm)
        {
            if (pm == null) return;
            PM = pm;
            Theme.ResetCache();

            var guys = pm.GuysList;
            int n = guys.Count;
            int first = pm.GameSession.FirstPlayer;
            numbers.Clear();
            foreach (var g in guys)
                numbers[g.Slot] = n > 0 ? ((g.Slot - first) % n + n) % n + 1 : g.Slot + 1;

            string key = pm.GameSession.Map + "|" + string.Join("|", guys.OrderBy(g => g.Slot).Select(g => g.Slot + ":" + g.Username).ToArray());
            var last = Store.LoadLast();
            Restored = !Sandbox.Active && last != null && last.Key == key && !last.Ended
                && (DateTime.UtcNow - new DateTime(last.CreatedUtcTicks, DateTimeKind.Utc)).TotalHours < 6;

            Store.Current = Restored ? last : new SessionData
            {
                Key = key,
                Map = pm.GameSession.Map.ToString(),
                CreatedUtcTicks = DateTime.UtcNow.Ticks,
            };

            foreach (var g in guys)
            {
                var p = S.Player(g.Slot);
                p.Name = g.Username;
                p.Color = g.Color;
                p.Number = Number(g.Slot);
            }
            if (pm.GameSession.Started && S.StartUtcTicks == 0)
            {
                S.StartUtcTicks = DateTime.UtcNow.Ticks;
                S.StartApprox = true;
            }
            Store.MarkDirty();

            Plugin.Log.LogInfo($"Game init: {n} players, FirstPlayer slot {first}, map {pm.GameSession.Map}, session {(Restored ? "restored" : "new")}. "
                + string.Join(", ", guys.OrderBy(g => Number(g.Slot)).Select(g => $"#{Number(g.Slot)}=slot{g.Slot}/spawn{g.Spawn} {g.Username}").ToArray()));

            Features.OnGameInit(pm);
        }

        public static void OnGameStart()
        {
            if (!Active || S.StartUtcTicks != 0) return;
            S.StartUtcTicks = DateTime.UtcNow.Ticks;
            S.StartApprox = false;
            Store.MarkDirty();
        }

        public static void OnMatchUpdate(MatchUpdatePacket packet)
        {
            if (!Active || Restored || packet == null) return;
            // Partie deja en cours sans session locale : le chrono part de la reconnexion.
            bool progress = (packet.Chat != null && packet.Chat.Count > 0)
                || (packet.MatchHistorySlots != null && packet.MatchHistorySlots.nodes != null
                    && packet.MatchHistorySlots.nodes.Any(nd => nd.proposals != null && nd.proposals.Count > 0));
            if (progress && !S.StartApprox)
            {
                S.StartApprox = true;
                Store.MarkDirty();
            }
        }

        public static void OnGameEnd(GameEndPacket packet)
        {
            if (!Active) return;
            S.Ended = true;
            S.EndUtcTicks = DateTime.UtcNow.Ticks;
            if (packet != null) S.Result = packet.Canceled ? "CANCELED" : packet.Hacked ? "HACKERS WIN" : "AGENTS WIN";
            Store.MarkDirty();
            Store.SaveNow();
            Features.OnGameEnd();
        }

        public static void OnExit()
        {
            if (PM == null) return;
            Store.MarkDirty();
            Store.SaveNow();
            Features.OnGameExit();
            PM = null;
        }

        public static int Number(int slot) => numbers.TryGetValue(slot, out var n) ? n : slot + 1;

        public static PlayerData Player(int slot) => S?.Player(slot);

        public static Color ColorOf(Guy g) => PlayerColors.GetTextColor(g.Color);

        public static string Hex(Guy g) => Theme.ToHex(ColorOf(g));

        /// <summary>"3 - Nom" en couleur du joueur (texte riche).</summary>
        public static string RichLabel(Guy g) => $"<color={Hex(g)}>{Number(g.Slot)} - </color>{PlayerColors.GuyName(g)}";

        public static string PlainLabel(Guy g) => g == null ? "?" : $"{Number(g.Slot)} - {g.Username}";

        public static List<Guy> GuysByNumber()
        {
            if (PM == null) return new List<Guy>();
            return PM.GuysList.OrderBy(g => Number(g.Slot)).ToList();
        }
    }
}
