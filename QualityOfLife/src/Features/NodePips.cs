using System.Collections.Generic;
using System.Linq;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Colonne de pastilles a gauche de chaque noeud termine : l'equipe qui y est allee. En fin de partie, chaque pastille
    /// porte le nom complet du joueur, et dessous "by" le chef de l'equipe (captures d'ecran des parties classees).
    /// </summary>
    internal static class NodePips
    {
        private const string ColumnName = "QolPips";
        private const float NamesWidth = 320f; // fin de partie : place pour les noms

        public static void Refresh()
        {
            var nd = NodeDisplay.Instance;
            if (nd == null || nd.NodeDisplayItems == null) return;
            var hist = Game.Active ? Game.PM.GameSession?.MatchHistory : null;
            bool ended = Game.Active && Game.S.Ended;

            for (int i = 0; i < nd.NodeDisplayItems.Length; i++)
            {
                var item = nd.NodeDisplayItems[i];
                if (item == null) continue;
                List<Guy> team = null;
                Guy proposer = null;
                if (Settings.NodePips.Value && hist != null && i < hist.NodeHistory.Count)
                {
                    var node = hist.NodeHistory[i];
                    if ((node.State == NodeState.Hacked || node.State == NodeState.Secured) && node.LastProposal != null)
                    {
                        team = node.LastProposal.ProposedPlayers;
                        proposer = node.LastProposal.Proposer;
                    }
                }
                Fill(Column(item, ended), team, ended ? proposer : null, ended);
            }
        }

        private static RectTransform Column(NodeDisplayItem item, bool ended)
        {
            var size = new Vector2(ended ? NamesWidth : 34f, ended ? 130f : 110f);
            var t = item.transform.Find(ColumnName);
            if (t != null)
            {
                var col = (RectTransform)t;
                if (col.sizeDelta != size) col.sizeDelta = size;
                return col;
            }
            var rt = UIKit.Rect(ColumnName, item.transform)
                .Place(new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-50f, 0f), size);
            rt.SetAsFirstSibling();
            var vl = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 2;
            vl.childAlignment = TextAnchor.MiddleRight;
            vl.childControlWidth = false;
            vl.childControlHeight = false;
            vl.childForceExpandWidth = false;
            vl.childForceExpandHeight = false;
            return rt;
        }

        private static void Fill(RectTransform col, List<Guy> team, Guy proposer, bool ended)
        {
            for (int i = col.childCount - 1; i >= 0; i--)
            {
                var ch = col.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }
            if (team == null) return;

            bool numbers = Settings.PlayerNumbers.Value;
            float rowH = ended ? EndRowH : 16f;
            foreach (var g in team.Where(x => x != null).OrderBy(x => Game.Number(x.Slot)))
            {
                var row = UIKit.Rect("Pip_" + g.Slot, col);
                row.sizeDelta = new Vector2(ended ? NamesWidth : 34f, rowH);
                var pip = UIKit.Image(row, "Pip", PixelArt.Pip(Game.ColorOf(g)), Color.white);
                pip.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
                // numero contre la pastille, comme pendant la partie
                if (numbers)
                {
                    var num = UIKit.Text(row, "Num", Game.Number(g.Slot).ToString(), ended ? EndFont : 16, Game.ColorOf(g), TextAnchor.MiddleRight);
                    num.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-19f, 1f), new Vector2(16f, rowH + 2f));
                    num.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
                if (ended)
                {
                    // nom complet, dans la couleur du joueur, a gauche du numero
                    float right = numbers ? 44f : 22f;
                    var name = UIKit.Text(row, "Name", Plain(g.Username), EndFont, Game.ColorOf(g), TextAnchor.MiddleRight);
                    name.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-right, 1f), new Vector2(NamesWidth - right, rowH + 2f));
                    name.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
            if (proposer != null)
            {
                var row = UIKit.Rect("Proposer", col);
                row.sizeDelta = new Vector2(NamesWidth, rowH);
                string who = "<color=" + Game.Hex(proposer) + ">" + Plain(proposer.Username) + "</color>";
                var txt = UIKit.Text(row, "Text", "by " + who, EndFont, Color.white, TextAnchor.MiddleRight);
                txt.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 1f), new Vector2(NamesWidth, rowH + 2f));
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
        }

        private const float EndRowH = 19f;
        private const int EndFont = 20;

        /// <summary>
        /// Pseudo tel quel (le GuyName du jeu ajoute des balises noparse de TextMeshPro, que ce texte afficherait).
        /// "&lt; " : un pseudo ne peut pas ouvrir de balise de texte riche.
        /// </summary>
        private static string Plain(string name) => (name ?? "?").Replace("<", "< ");
    }
}
