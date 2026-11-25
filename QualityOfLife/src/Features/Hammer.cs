using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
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
        private const float Size = 60f;
        // Distance entre le centre du personnage et le centre du marteau, sur le cote exterieur de l'ecran
        private const float SideOffset = 70f;

        private static readonly Dictionary<int, Image> icons = new Dictionary<int, Image>();
        private static readonly Dictionary<int, Guy> guys = new Dictionary<int, Guy>();
        private static int hammerSlot = -1;

        /// <summary>Un personnage peut se retourner en jeu : le marteau reste lisible et de son cote exterieur.</summary>
        public static void Tick()
        {
            if (hammerSlot < 0 || !icons.TryGetValue(hammerSlot, out var img) || img == null || !img.gameObject.activeSelf) return;
            var rt = img.rectTransform;
            if (rt.lossyScale.x >= 0f || !guys.TryGetValue(hammerSlot, out var g) || g == null || g.VoteImage == null) return;
            rt.localScale = new Vector3(-rt.localScale.x, rt.localScale.y, rt.localScale.z);
            PlaceBesideBody(g, g.VoteImage.rectTransform, rt);
        }
        private static bool ended;

        public static void Attach(PlayManager pm)
        {
            icons.Clear();
            ended = false;
            loggedLayout = false;
            var sprite = Theme.GameSprite("emoji_hammer") ?? PixelArt.HammerIcon();
            foreach (var g in pm.GuysList)
            {
                if (g.VoteImage == null) continue;
                // Dans le repere de l'icone de vote du jeu, pour suivre le personnage et ses retournements.
                var vote = g.VoteImage.rectTransform;
                var img = UIKit.Image(vote.parent, "QolHammer", sprite, Color.white);
                var rt = img.rectTransform;
                rt.anchorMin = vote.anchorMin;
                rt.anchorMax = vote.anchorMax;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(Size, Size);
                rt.anchoredPosition = vote.anchoredPosition + new Vector2(0f, -(vote.rect.height / 2f + 4f + Size / 2f));
                PlaceBesideBody(g, vote, rt);
                img.preserveAspect = true;
                if (rt.lossyScale.x < 0f) rt.localScale = new Vector3(-1f, 1f, 1f);
                guys[g.Slot] = g;
                UIKit.Tooltip(img.gameObject, "Hammer: last proposal of this node if nobody passes. Refusing it makes the hackers win.");
                img.gameObject.SetActive(false);
                icons[g.Slot] = img;
            }
            Set(pm.GameSession.FirstPlayer, 0);
        }

        /// <summary>
        /// A mi-hauteur du personnage, sur son cote exterieur (gauche pour les joueurs de gauche de l'ecran, droite
        /// sinon). Le corps est l'image animee du personnage ; sans elle, on garde la place sous l'icone de vote.
        /// </summary>
        private static void PlaceBesideBody(Guy g, RectTransform vote, RectTransform rt)
        {
            var body = Body(g);
            if (body == null) return;
            var parent = (RectTransform)vote.parent;
            Vector3 center = parent.InverseTransformPoint(body.TransformPoint(body.rect.center));
            float side = Overlay.FromWorld(g.transform).x < 0f ? -1f : 1f;
            float flip = parent.lossyScale.x < 0f ? -1f : 1f;
            rt.localPosition = new Vector3(center.x + side * flip * SideOffset, center.y, 0f);
            if (!loggedLayout)
            {
                loggedLayout = true;
                Plugin.Log.LogInfo($"Hammer layout: body {body.name} {body.rect.width:0}x{body.rect.height:0}, center {center.x:0},{center.y:0} in {parent.name}, scale {parent.lossyScale.x:0.###}");
            }
        }

        private static bool loggedLayout;

        /// <summary>Plus grande image du personnage (son sprite anime), ombre exclue.</summary>
        private static RectTransform Body(Guy g)
        {
            if (g.GuyAnim == null) return null;
            Image best = null;
            float bestArea = 0f;
            foreach (var im in g.GuyAnim.GetComponentsInChildren<Image>(true))
            {
                if (im == g.GuyAnim.ShadowImage) continue;
                float area = im.rectTransform.rect.width * im.rectTransform.rect.height;
                if (area > bestArea) { bestArea = area; best = im; }
            }
            return best != null ? best.rectTransform : null;
        }

        public static void Detach()
        {
            icons.Clear();
            guys.Clear();
            hammerSlot = -1;
            banner = null;
            lastFails = 0;
        }

        // ------------------------------------------------------------------ "HAMMER" sous le compteur de propositions

        private static RectTransform banner;
        private static int lastFails;

        /// <summary>Compteur de propositions mis a jour : a 4/5, c'est la proposition du hammer.</summary>
        public static void OnProposalsChanged(pnlProposals panel, int voteFails)
        {
            lastFails = voteFails;
            if (panel == null || panel.txtProposalFails == null) return;
            if (banner == null) BuildBanner(panel.txtProposalFails);
            RefreshBanner();
        }

        private static void BuildBanner(Text counter)
        {
            banner = UIKit.Rect("QolHammerBanner", counter.transform);
            banner.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            banner.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(200f, 30f));
            var hl = banner.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var txt = UIKit.Text(banner, "Label", "HAMMER", 26, Theme.Hex("#FF1C1C"), TextAnchor.MiddleCenter);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
            sh.effectDistance = new Vector2(2f, -2f);

            var icon = UIKit.Image(banner, "Icon", Theme.GameSprite("emoji_hammer") ?? PixelArt.HammerIcon(), Color.white);
            icon.preserveAspect = true;
            var le = icon.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 28;
            le.preferredHeight = 28;
        }

        private static void RefreshBanner()
        {
            if (banner == null) return;
            var options = Game.PM != null ? Game.PM.GameSession?.Options : null;
            bool show = Settings.HammerIcon.Value && !ended && lastFails == 4 && (options == null || options.HammerEnabled);
            if (banner.gameObject.activeSelf != show) banner.gameObject.SetActive(show);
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
            RefreshBanner();
            bool on = Settings.HammerIcon.Value && !ended;
            foreach (var kv in icons)
            {
                if (kv.Value == null) continue;
                bool show = on && kv.Key == hammerSlot;
                if (kv.Value.gameObject.activeSelf != show) kv.Value.gameObject.SetActive(show);
            }
        }
    }

    [HarmonyPatch(typeof(pnlProposals), nameof(pnlProposals.SetProposals))]
    internal static class Patch_ProposalsCounter
    {
        private static void Postfix(pnlProposals __instance, int voteFails) =>
            Features.Safe("hammer banner", () => Hammer.OnProposalsChanged(__instance, voteFails));
    }
}
