using Mindnight;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Petite fenetre ouverte au clic droit sur un joueur : noeuds, tags de suspicion, notes. Se deplace a la souris
    /// (position retenue pour chaque joueur) et se ferme en cliquant ailleurs.
    /// </summary>
    internal static class NotesPopup
    {
        private const float Width = 330f;

        private static RectTransform root;
        private static TextMeshProUGUI title;
        private static RectTransform tagRow;
        private static RectTransform nodeRow;
        private static Image[] tagBgs;
        private static Text[] tagLabels;
        private static QolInputField input;
        private static Button chatButton;
        private static Text chatButtonText;
        private static Guy current;
        private static bool loading;
        private static float closedAt = -10f;
        private static int closedSlot = -1;

        public static bool IsOpen => root != null && root.gameObject.activeSelf;

        public static void Toggle(Guy g)
        {
            if (IsOpen && current == g) Close();
            // le clic droit qui vient de la fermer (appui = "clic ailleurs") ne doit pas la rouvrir au relachement
            else if (!IsOpen && g != null && g.Slot == closedSlot && Time.unscaledTime - closedAt < 0.8f) return;
            else Open(g);
        }

        /// <summary>Clic (gauche ou droit) en dehors de la fiche : on la ferme.</summary>
        public static void Tick()
        {
            if (!IsOpen || QolDragHandle.Dragging) return;
            if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1)) return;
            if (RectTransformUtility.RectangleContainsScreenPoint(root, Input.mousePosition, null)) return;
            closedSlot = current != null ? current.Slot : -1;
            closedAt = Time.unscaledTime;
            Close();
        }

        public static void Open(Guy g)
        {
            if (g == null || !Game.Active) return;
            if (!Settings.PlayerNotes.Value && !Settings.PlayerTags.Value) return;
            Build();
            current = g;
            Fill();
            Position(g);
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
        }

        public static void Close()
        {
            if (root == null) return;
            if (input != null && input.isFocused) input.DeactivateInputField();
            root.gameObject.SetActive(false);
            current = null;
        }

        /// <summary>Met a jour le contenu (options modifiees, filtre de chat change...).</summary>
        public static void Refresh()
        {
            if (!IsOpen) return;
            if (!Game.Active || (!Settings.PlayerNotes.Value && !Settings.PlayerTags.Value))
            {
                Close();
                return;
            }
            Fill();
        }

        private static void Fill()
        {
            var g = current;
            var p = Game.Player(g.Slot);
            title.text = Game.RichLabel(g);
            FillNodes(g);

            tagRow.gameObject.SetActive(Settings.PlayerTags.Value);
            for (int i = 0; i < tagBgs.Length; i++)
            {
                bool sel = p.Tag == i && i > 0;
                tagBgs[i].color = sel ? Theme.Hex("#5A5A5A") : Theme.TabIdle;
                tagLabels[i].color = sel ? Theme.White : Theme.TextGray;
            }

            input.gameObject.SetActive(Settings.PlayerNotes.Value);
            loading = true;
            input.text = p.Notes ?? "";
            loading = false;

            chatButton.gameObject.SetActive(Settings.ChatFilter.Value);
            chatButtonText.text = ChatFeature.FilterSlot == g.Slot ? "SHOW ALL CHAT" : "ONLY THEIR CHAT";
        }

        /// <summary>Ronds "n1".."n5" : noeuds termines ou le joueur etait dans l'equipe (vert = securise, rouge = hacke).</summary>
        private static void FillNodes(Guy g)
        {
            for (int i = nodeRow.childCount - 1; i >= 0; i--)
            {
                var ch = nodeRow.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }

            var hist = Game.PM?.GameSession?.MatchHistory;
            int count = 0;
            if (hist != null)
            {
                foreach (var node in hist.NodeHistory)
                {
                    bool done = node.State == NodeState.Secured || node.State == NodeState.Hacked;
                    var team = node.LastProposal?.ProposedPlayers;
                    if (!done || team == null || !team.Contains(g)) continue;
                    var c = UIKit.Image(nodeRow, "N" + node.NodeNumber, PixelArt.Circle(), node.State == NodeState.Secured ? Theme.Agent : Theme.Hacker);
                    c.rectTransform.sizeDelta = new Vector2(28f, 28f);
                    var t = UIKit.Text(c.transform, "Label", "n" + node.NodeNumber, 17, Theme.White, TextAnchor.MiddleCenter);
                    t.rectTransform.Stretch(0, 1, 0, 0);
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                    count++;
                }
            }
            if (count == 0)
            {
                var none = UIKit.Text(nodeRow, "None", "No node yet", 18, Theme.TextGray, TextAnchor.MiddleLeft);
                none.rectTransform.sizeDelta = new Vector2(200f, 28f);
            }
        }

        /// <summary>Position retenue pour ce joueur, sinon a cote de lui (coin haut gauche, pour tout garder a l'ecran).</summary>
        private static void Position(Guy g)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(root);
            float h = root.rect.height;
            root.pivot = new Vector2(0f, 1f);
            var p = Game.Player(g.Slot);
            Vector2 pos;
            if (p.PopupPlaced) pos = new Vector2(p.PopupX, p.PopupY);
            else
            {
                Vector2 feet = Overlay.FromWorld(g.transform);
                bool leftSide = feet.x < 0;
                pos = new Vector2(leftSide ? feet.x + 75f : feet.x - 75f - Width, feet.y + 90f + h / 2f);
            }
            root.anchoredPosition = Clamp(pos, h);
        }

        private static Vector2 Clamp(Vector2 pos, float h)
        {
            var half = Overlay.Root.rect.size / 2f;
            pos.x = Mathf.Clamp(pos.x, -half.x + 10f, half.x - Width - 10f);
            pos.y = Mathf.Clamp(pos.y, -half.y + h + 10f, half.y - 10f);
            return pos;
        }

        /// <summary>Fin du glisser : on garde la fiche a l'ecran et on retient sa place pour ce joueur.</summary>
        private static void OnDragEnd()
        {
            root.anchoredPosition = Clamp(root.anchoredPosition, root.rect.height);
            if (current == null || !Game.Active) return;
            var p = Game.Player(current.Slot);
            p.PopupPlaced = true;
            p.PopupX = Mathf.RoundToInt(root.anchoredPosition.x);
            p.PopupY = Mathf.RoundToInt(root.anchoredPosition.y);
            Store.MarkDirty();
        }

        private static void SetTag(int tag)
        {
            if (current == null) return;
            var p = Game.Player(current.Slot);
            p.Tag = p.Tag == tag ? 0 : tag;
            Store.MarkDirty();
            PlayersFeature.UpdateBadge(current);
            Fill();
        }

        private static void Build()
        {
            if (root != null) return;

            var bg = UIKit.Image(Overlay.Root, "QolNotesPopup", PixelArt.PanelFrame(), Color.white, true);
            root = bg.rectTransform;
            root.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(Width, 200));
            var vl = root.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(12, 12, 10, 12);
            vl.spacing = 8;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            var fit = root.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // glisser depuis le fond, le titre ou les tags (le champ de notes garde la selection de texte)
            var drag = root.gameObject.AddComponent<QolDragHandle>();
            drag.Target = root;
            drag.OnEnd = OnDragEnd;

            // titre + fermer
            var header = UIKit.Rect("Header", root);
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
            title = UIKit.Tmp(header, "Title", "", 28, Theme.White);
            title.rectTransform.Stretch(2, 0, 36, 0);
            var close = UIKit.FlatButton(header, "Close", null, 0, Theme.TabIdle, Theme.White, Close);
            ((RectTransform)close.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(28, 28));
            var x = UIKit.Image(close.transform, "Icon", PixelArt.CloseIcon(), Color.white);
            x.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14, 14));

            // noeuds ou le joueur est alle
            nodeRow = UIKit.Rect("Nodes", root);
            nodeRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;
            var nl = nodeRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            nl.spacing = 6;
            nl.childAlignment = TextAnchor.MiddleLeft;
            nl.childControlWidth = false;
            nl.childControlHeight = false;
            nl.childForceExpandWidth = false;
            nl.childForceExpandHeight = false;

            // tags
            tagRow = UIKit.Rect("Tags", root);
            tagRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
            var hl = tagRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 4;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            int n = Tags.Count;
            tagBgs = new Image[n];
            tagLabels = new Text[n];
            for (int i = 1; i <= n; i++)
            {
                int tag = i % n; // CLEAR (0) en dernier
                var info = Tags.Get(tag);
                var b = UIKit.FlatButton(tagRow, "Tag_" + info.Label, null, 0, Theme.TabIdle, Theme.White, () => SetTag(tag));
                var icon = UIKit.Image(b.transform, "Badge", PixelArt.TagBadge(tag), Color.white);
                icon.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -5), new Vector2(18, 18));
                var lbl = UIKit.Text(b.transform, "Label", info.Label, 15, Theme.TextGray, TextAnchor.LowerCenter);
                lbl.rectTransform.Stretch(0, 3, 0, 0);
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                tagBgs[tag] = (Image)b.targetGraphic;
                tagLabels[tag] = lbl;
            }

            // notes
            input = UIKit.Input(root, "Notes", "Notes about this player...", 20, true);
            input.gameObject.AddComponent<LayoutElement>().preferredHeight = 150;
            input.onValueChanged.AddListener(v =>
            {
                if (loading || current == null || !Game.Active) return;
                Game.Player(current.Slot).Notes = v;
                Store.MarkDirty();
            });

            // filtre de chat
            chatButton = UIKit.FlatButton(root, "OnlyChat", "ONLY THEIR CHAT", 20, Theme.TabIdle, Theme.White, () =>
            {
                if (current != null) ChatFeature.SetFilter(current.Slot);
            });
            chatButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;
            chatButtonText = chatButton.GetComponentInChildren<Text>();

            root.gameObject.SetActive(false);
        }
    }
}
