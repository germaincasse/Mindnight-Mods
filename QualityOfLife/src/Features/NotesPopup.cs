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
        private static RectTransform alignRow;
        private static Image[] alignBgs;
        private static QolInputField input;
        private static Button chatButton;
        private static Text chatButtonText;
        private static Guy current;
        private static bool loading;
        // Fiche fermee par l'appui du clic droit en cours : le relachement de CE clic ne doit pas la rouvrir.
        // Remis a zero au clic droit suivant, donc un nouveau clic droit rouvre toujours la fiche du premier coup.
        private static int suppressSlot = -1;

        public static bool IsOpen => root != null && root.gameObject.activeSelf;

        public static void Toggle(Guy g)
        {
            if (g == null) return;
            if (suppressSlot == g.Slot) { suppressSlot = -1; return; }
            if (IsOpen && current == g) Close();
            else Open(g);
        }

        /// <summary>Clic (gauche ou droit) en dehors de la fiche : on la ferme.</summary>
        public static void Tick()
        {
            bool right = Input.GetMouseButtonDown(1);
            if (right) suppressSlot = -1;
            if (!IsOpen || QolDragHandle.Dragging) return;
            if (!Input.GetMouseButtonDown(0) && !right) return;
            if (RectTransformUtility.RectangleContainsScreenPoint(root, Input.mousePosition, null)) return;
            if (right && current != null) suppressSlot = current.Slot;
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
                if (tagBgs[i] == null) continue;
                bool sel = p.Tag == i && i > 0;
                tagBgs[i].color = sel ? Theme.Hex("#5A5A5A") : Theme.TabIdle;
                tagLabels[i].color = sel ? Theme.White : Theme.TextGray;
            }

            // tags Alpha / Beta : seulement en partie Alphas (mod More Gamemodes)
            alignRow.gameObject.SetActive(Settings.PlayerTags.Value && MoreGamemodesLink.IsAlphasGame);
            for (int a = 1; a <= 2; a++)
                alignBgs[a].color = p.Align == a ? Theme.Hex("#5A5A5A") : Theme.TabIdle;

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

        private static void SetAlign(int align)
        {
            if (current == null) return;
            var p = Game.Player(current.Slot);
            p.Align = p.Align == align ? 0 : align;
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

            // tags : deux lignes (cote agent, cote hacker). Recliquer sur le tag choisi l'enleve.
            tagRow = UIKit.Rect("Tags", root);
            tagRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 104;
            var tv = tagRow.gameObject.AddComponent<VerticalLayoutGroup>();
            tv.spacing = 4;
            tv.childControlWidth = true;
            tv.childControlHeight = true;
            tv.childForceExpandWidth = true;
            tv.childForceExpandHeight = true;
            int n = Tags.Count;
            tagBgs = new Image[n];
            tagLabels = new Text[n];
            RectTransform line = null;
            for (int i = 0; i < Tags.Order.Length; i++)
            {
                if (i % 3 == 0)
                {
                    line = UIKit.Rect("TagLine", tagRow);
                    var hl = line.gameObject.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 4;
                    hl.childControlWidth = true;
                    hl.childControlHeight = true;
                    hl.childForceExpandWidth = true;
                    hl.childForceExpandHeight = true;
                }
                int tag = Tags.Order[i];
                var info = Tags.Get(tag);
                var b = UIKit.FlatButton(line, "Tag_" + info.Label, null, 0, Theme.TabIdle, Theme.White, () => SetTag(tag));
                UIKit.Tooltip(b.targetGraphic.gameObject, info.Hint + " Click again to remove it.");
                var icon = UIKit.Image(b.transform, "Badge", PixelArt.TagBadge(tag), Color.white);
                icon.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -5), new Vector2(18, 18));
                var lbl = UIKit.Text(b.transform, "Label", info.Label, 15, Theme.TextGray, TextAnchor.LowerCenter);
                lbl.rectTransform.Stretch(0, 3, 0, 0);
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                tagBgs[tag] = (Image)b.targetGraphic;
                tagLabels[tag] = lbl;
            }

            // tags Alpha / Beta (une seule valeur, en plus d'un tag ci-dessus)
            alignRow = UIKit.Rect("Align", root);
            alignRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 34;
            var al = alignRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            al.spacing = 4;
            al.childControlWidth = true;
            al.childControlHeight = true;
            al.childForceExpandWidth = true;
            al.childForceExpandHeight = true;
            alignBgs = new Image[3];
            for (int a = 1; a <= 2; a++)
            {
                int align = a;
                bool isAlpha = a == AlignArt.Alpha;
                var b = UIKit.FlatButton(alignRow, isAlpha ? "Alpha" : "Beta", null, 0, Theme.TabIdle, Theme.White, () => SetAlign(align));
                var icon = UIKit.Image(b.transform, "Badge", AlignArt.Badge(isAlpha), Color.white);
                icon.preserveAspect = true;
                icon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-34, 0), new Vector2(22, 22));
                var lbl = UIKit.Text(b.transform, "Label", AlignArt.Word(isAlpha), 18, Theme.White, TextAnchor.MiddleLeft);
                lbl.supportRichText = true;
                lbl.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-18, 0), new Vector2(80, 30));
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                alignBgs[a] = (Image)b.targetGraphic;
                UIKit.Tooltip(b.targetGraphic.gameObject, isAlpha ? "Your guess: this player is Alpha. Only you see it." : "Your guess: this player is Beta. Only you see it.");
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
