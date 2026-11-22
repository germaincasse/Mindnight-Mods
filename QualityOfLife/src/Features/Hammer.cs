using System.Collections.Generic;
using System.Linq;
using Mindnight;
using Mindnight.Packets.Serverbound;
using NodeState = Mindnight.NodeState;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Marteau sur le joueur qui a le "hammer" : celui qui fera la 5e proposition du noeud si personne ne passe
    /// (si elle est refusee, les hackers gagnent, donc on accepte toujours le hammer).
    /// hammer = proposeur a venir + (4 - propositions refusees), dans l'ordre de rotation.
    /// Une proposition refusee fait avancer le proposeur ET le compteur : le hammer ne bouge pas.
    /// Une passe fait avancer le proposeur seulement : le hammer avance d'un cran.
    /// </summary>
    internal static class Hammer
    {
        private const float Size = 34f;

        private static readonly Dictionary<int, Image> icons = new Dictionary<int, Image>();
        private static int hammerSlot = -1;
        private static bool ended;

        public static void Attach(PlayManager pm)
        {
            icons.Clear();
            ended = false;
            var sprite = Theme.GameSprite("emoji_hammer") ?? PixelArt.HammerIcon();
            foreach (var g in pm.GuysList)
            {
                if (g.VoteImage == null) continue;
                // Sous l'icone de vote (le carre "?" du jeu), dans le meme repere pour suivre les retournements.
                var vote = g.VoteImage.rectTransform;
                var img = UIKit.Image(vote.parent, "QolHammer", sprite, Color.white);
                var rt = img.rectTransform;
                rt.anchorMin = vote.anchorMin;
                rt.anchorMax = vote.anchorMax;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(Size, Size);
                rt.anchoredPosition = vote.anchoredPosition + new Vector2(0f, -(vote.rect.height / 2f + 4f + Size / 2f));
                img.preserveAspect = true;
                if (rt.lossyScale.x < 0f) rt.localScale = new Vector3(-1f, 1f, 1f);
                UIKit.Tooltip(img.gameObject, "Hammer: last proposal of this node if nobody passes. Refusing it makes the hackers win.");
                img.gameObject.SetActive(false);
                icons[g.Slot] = img;
            }
            Set(pm.GameSession.FirstPlayer, 0);
        }

        public static void Detach()
        {
            icons.Clear();
            hammerSlot = -1;
        }

        /// <summary>Debut d'une selection : on connait le proposeur actuel et le compteur du noeud.</summary>
        public static void OnSelectPhaseStart(SelectPhaseStartPacket packet)
        {
            if (Game.Active && packet != null) Set(packet.Player, Game.PM.voteFails);
        }

        /// <summary>Debut d'un noeud (phase de discussion) : compteur a 0, proposeur = suivant du dernier.</summary>
        public static void OnTalkingPhaseStart()
        {
            if (!Game.Active) return;
            var sp = Game.PM.selectPhasePacket;
            Set(sp != null ? sp.NextPlayer : Game.PM.GameSession.FirstPlayer, 0);
        }

        /// <summary>Reconnexion : estimation depuis l'historique, corrigee a la prochaine selection.</summary>
        public static void FromHistory()
        {
            if (!Game.Active) return;
            var hist = Game.PM.GameSession?.MatchHistory;
            if (hist == null || hist.NodeHistory.Count == 0) return;
            var node = hist.GetCurrentNode();
            var last = node.ProposeHistoryList.LastOrDefault(p => p.Proposer != null);
            if (last != null)
            {
                if (!last.IsCompleted)
                    Set(last.Proposer.Slot, node.NumFailedProposals);           // proposition en cours de vote
                else if (last.AgreedGuys.Count > last.RefusedGuys.Count)
                    Set(last.Proposer.Slot + 1, 0);                             // acceptee : noeud suivant
                else
                    Set(last.Proposer.Slot + 1, node.NumFailedProposals);       // refusee : suivant, compteur a jour
                return;
            }
            // Noeud pas encore commence : proposeur = suivant de celui qui a fait passer le noeud precedent.
            var prev = hist.NodeHistory.LastOrDefault(n => n.State == NodeState.Secured || n.State == NodeState.Hacked);
            var accepted = prev?.LastProposal;
            Set(accepted?.Proposer != null ? accepted.Proposer.Slot + 1 : Game.PM.GameSession.FirstPlayer, 0);
        }

        public static void OnGameEnd()
        {
            ended = true;
            Refresh();
        }

        private static void Set(int upcomingSlot, int fails)
        {
            var pm = Game.PM;
            int n = pm.GuysList.Count;
            var options = pm.GameSession?.Options;
            if (n == 0 || (options != null && !options.HammerEnabled))
                hammerSlot = -1;
            else
                hammerSlot = ((upcomingSlot + Mathf.Max(0, 4 - fails)) % n + n) % n;
            Refresh();
        }

        public static void Refresh()
        {
            bool on = Settings.HammerIcon.Value && !ended;
            foreach (var kv in icons)
            {
                if (kv.Value == null) continue;
                bool show = on && kv.Key == hammerSlot;
                if (kv.Value.gameObject.activeSelf != show) kv.Value.gameObject.SetActive(show);
            }
        }
    }
}
