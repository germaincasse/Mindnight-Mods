using System.Collections.Generic;
using System.Linq;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Colonne de pastilles a gauche de chaque noeud termine : l'equipe qui y est allee.</summary>
    internal static class NodePips
    {
        private const string ColumnName = "QolPips";

        public static void Refresh()
        {
            var nd = NodeDisplay.Instance;
            if (nd == null || nd.NodeDisplayItems == null) return;
            var hist = Game.Active ? Game.PM.GameSession?.MatchHistory : null;

            for (int i = 0; i < nd.NodeDisplayItems.Length; i++)
            {
                var item = nd.NodeDisplayItems[i];
                if (item == null) continue;
                List<Guy> team = null;
                if (Settings.NodePips.Value && hist != null && i < hist.NodeHistory.Count)
                {
                    var node = hist.NodeHistory[i];
                    if ((node.State == NodeState.Hacked || node.State == NodeState.Secured) && node.LastProposal != null)
                        team = node.LastProposal.ProposedPlayers;
                }
                Fill(Column(item), team);
            }
        }

        private static RectTransform Column(NodeDisplayItem item)
        {
            var t = item.transform.Find(ColumnName);
            if (t != null) return (RectTransform)t;
            var rt = UIKit.Rect(ColumnName, item.transform)
                .Place(new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-50f, 0f), new Vector2(34f, 110f));
            rt.SetAsFirstSibling();
            var vl = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 3;
            vl.childAlignment = TextAnchor.MiddleRight;
            vl.childControlWidth = false;
            vl.childControlHeight = false;
            vl.childForceExpandWidth = false;
            vl.childForceExpandHeight = false;
            return rt;
        }

        private static void Fill(RectTransform col, List<Guy> team)
        {
            for (int i = col.childCount - 1; i >= 0; i--)
            {
                var ch = col.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }
            if (team == null) return;

            bool numbers = Settings.PlayerNumbers.Value;
            foreach (var g in team.Where(x => x != null).OrderBy(x => Game.Number(x.Slot)))
            {
                var row = UIKit.Rect("Pip_" + g.Slot, col);
                row.sizeDelta = new Vector2(34f, 16f);
                var pip = UIKit.Image(row, "Pip", PixelArt.Pip(Game.ColorOf(g)), Color.white);
                pip.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
                if (numbers)
                {
                    var num = UIKit.Text(row, "Num", Game.Number(g.Slot).ToString(), 16, Game.ColorOf(g), TextAnchor.MiddleRight);
                    num.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-19f, 1f), new Vector2(16f, 18f));
                    num.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
        }
    }
}
