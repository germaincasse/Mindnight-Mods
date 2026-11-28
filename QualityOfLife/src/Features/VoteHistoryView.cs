using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Onglet VOTE HISTORY detaille (desactivable : on retrouve alors le tableau du jeu), dans le format du tableau du
    /// jeu (memes cases, memes couleurs) : le jeu n'y montre que l'equipe retenue a chaque noeud. Ici, un seul tableau :
    /// les noms a gauche, puis de gauche a droite chaque noeud sur autant de colonnes que de propositions (5 au plus),
    /// la derniere etant l'equipe retenue, avec un trait vertical entre les noeuds. Pour chaque joueur et chaque
    /// proposition : cadre jaune pour celui qui propose, fond jaune pour l'equipe, et son vote.
    /// Taille : les noms suivent la taille du texte du chat ; les cases suivent la taille du chat (le tableau occupe
    /// toujours toute la hauteur, et defile horizontalement si le chat est trop etroit).
    /// Les cases sont placees a la main (pas de mise en page automatique) : une reconstruction reste legere.
    /// </summary>
    internal static class VoteHistoryView
    {
        private const float MinCellWidth = 22f, MaxCellWidth = 110f, MinRowHeight = 10f;
        // plafond : avec tres peu de joueurs (partie de test), les lignes ne deviennent pas geantes
        private const float MaxRowHeight = 56f;
        private const float CellSpacing = 2f, NodeGap = 4f, RowSpacing = 2f, SeparatorWidth = 2f;
        // hauteur des deux lignes d'en-tete, en lignes de joueur
        private const float NodeHeaderRows = 1.3f, PropHeaderRows = 0.75f;
        private static readonly Color SeparatorColor = new Color(1f, 1f, 1f, 0.35f);

        private static RectTransform root, names, area, table;
        private static GameObject original;
        private static ScrollRect scroll;
        private static VoteHistory vh;
        private static Sprite forIcon, againstIcon, leaderSprite, cellSprite, white;
        private static Color cellColor = new Color32(0xA1, 0xA1, 0xA1, 0x1E), teamColor = new Color32(0xFF, 0xFF, 0x00, 0x2C),
            leaderColor = new Color32(0xFF, 0xE3, 0x00, 0xB2);
        private static int lastSignature = -1;
        // noeuds replies : seul le vote final du noeud reste (cliquer sur l'en-tete du noeud)
        private static readonly HashSet<int> collapsed = new HashSet<int>(); // noeuds inverses a la main
        private static bool collapseAll; // bouton du coin : tout replie (garde d'une partie a l'autre)

        /// <summary>Noeud replie : selon le bouton du coin, sauf s'il a ete inverse d'un clic sur son en-tete.</summary>
        private static bool Folded(int node) => collapseAll != collapsed.Contains(node);
        private static Vector2 lastSize;
        // une mise a jour est arrivee pendant que l'onglet etait cache : on la fera quand il sera affiche
        private static bool pending;
        private static int activeSince = -1;

        // dimensions du dernier calcul
        private static float nameWidth, cellWidth, rowHeight, nodeHeaderHeight, propHeaderHeight;

        private static bool On => Settings.DetailedVotes.Value;

        public static void Attach(PlayManager pm)
        {
            root = names = area = table = null;
            original = null;
            lastSignature = -1;
            lastSize = Vector2.zero;
            pending = true;
            collapsed.Clear();
            activeSince = -1;
            vh = pm?.ui?.VoteHistory;
            if (vh == null) return;
            forIcon = vh.VoteForIcon;
            againstIcon = vh.VoteAgainstIcon;
            OptionIcons.KeepVotes(forIcon, againstIcon);
            white = Theme.GameSprite("whitepixel");
            // cases du jeu : fond gris, equipe en jaune pale, cadre jaune pour celui qui propose
            var row = vh.PlayerListEntryPrefab != null ? vh.PlayerListEntryPrefab.GetComponent<PlayerVoteHistory>() : null;
            var node = row != null && row.Nodes != null && row.Nodes.Length > 0 ? row.Nodes[0] : null;
            if (node != null)
            {
                var bg = node.GetComponent<Image>();
                if (bg != null) { cellSprite = bg.sprite; cellColor = bg.color; }
                if (node.OnMission != null) teamColor = node.OnMission.color;
                if (node.Leader != null) { leaderSprite = node.Leader.sprite; leaderColor = node.Leader.color; }
            }

            // le contenu d'origine (5 colonnes, une par noeud, a taille fixe) : cache quand notre tableau est actif
            original = vh.transform.Find("Panel")?.gameObject;
            Build(vh.transform);
            ApplyVisibility();
        }

        public static void Detach()
        {
            root = names = area = table = null;
            original = null;
            vh = null;
        }

        /// <summary>Reglages changes (activation, taille du texte, numeros) : on reconstruit.</summary>
        public static void Refresh()
        {
            ApplyVisibility();
            lastSignature = -1;
            pending = true;
        }

        /// <summary>Notre tableau ou celui du jeu, selon le reglage.</summary>
        private static void ApplyVisibility()
        {
            if (root != null && root.gameObject.activeSelf != On) root.gameObject.SetActive(On);
            if (original != null && original.activeSelf == On) original.SetActive(!On);
        }

        /// <summary>
        /// Chaque image : reconstruit si une mise a jour attend ou si le chat a change de taille, seulement quand l'onglet
        /// est affiche depuis au moins une image (sa taille est alors a jour).
        /// </summary>
        public static void Tick()
        {
            if (root == null || !On) return;
            if (!root.gameObject.activeInHierarchy) { activeSince = -1; return; }
            if (activeSince < 0) { activeSince = Time.frameCount; return; }
            var size = root.rect.size;
            if (pending || Mathf.Abs(size.x - lastSize.x) > 0.5f || Mathf.Abs(size.y - lastSize.y) > 0.5f) Rebuild();
        }

        private static void Build(Transform parent)
        {
            root = UIKit.Rect("QolVoteHistory", parent).Stretch(5, 5, 5, 5);

            // colonne des noms, fixe
            names = UIKit.Rect("Names", root);
            names.anchorMin = new Vector2(0f, 0f);
            names.anchorMax = new Vector2(0f, 1f);
            names.pivot = new Vector2(0f, 1f);
            names.anchoredPosition = Vector2.zero;

            // tableau, a droite des noms, defilement horizontal si le chat est trop etroit
            area = UIKit.Rect("Table", root);
            area.anchorMin = new Vector2(0f, 0f);
            area.anchorMax = new Vector2(1f, 1f);
            area.offsetMax = Vector2.zero;
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            var viewport = UIKit.Image(area, "Viewport", Theme.GameSprite("whitepixel"), new Color(1, 1, 1, 0.003f), true);
            viewport.rectTransform.Stretch();
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll.viewport = viewport.rectTransform;

            table = UIKit.Rect("Content", viewport.rectTransform);
            table.anchorMin = new Vector2(0f, 1f);
            table.anchorMax = new Vector2(0f, 1f);
            table.pivot = new Vector2(0f, 1f);
            table.anchoredPosition = Vector2.zero;
            scroll.content = table;
        }

        /// <summary>Le jeu met a jour son historique : on reconstruira a la prochaine image ou l'onglet est affiche.</summary>
        public static void OnHistoryChanged() => pending = true;

        private static void Rebuild()
        {
            pending = false;
            RebuildNow();
        }

        private static void RebuildNow()
        {
            if (table == null || root == null || !Game.Active) return;
            var hist = Game.PM.GameSession?.MatchHistory;
            if (hist == null) return;
            var size = root.rect.size;
            if (size.x < 20f || size.y < 20f) { pending = true; return; }
            int sig = (Signature(hist) * 31 + Settings.ChatTextSize.Value) * 2 + (Settings.PlayerNumbers.Value ? 1 : 0);
            foreach (int c in collapsed) sig = sig * 31 + c + 1;
            sig = sig * 2 + (collapseAll ? 1 : 0);
            if (sig == lastSignature && size == lastSize) return;
            lastSignature = sig;
            lastSize = size;
            Clear(names);
            Clear(table);

            var guys = Game.GuysByNumber();
            var nodes = hist.NodeHistory.OrderBy(n => n.NodeNumber).ToList();
            var props = nodes.ToDictionary(n => n, n => n.ProposeHistoryList
                .Where(p => p != null && p.ProposedPlayers != null && p.ProposedPlayers.Count > 0).ToList());
            // colonnes affichees : toutes les propositions, ou seulement la derniere d'un noeud replie
            var shown = nodes.ToDictionary(n => n, n => Folded(n.NodeNumber) && props[n].Count > 1
                ? Enumerable.Range(props[n].Count - 1, 1).ToList() : Enumerable.Range(0, props[n].Count).ToList());
            int columns = nodes.Sum(n => Mathf.Max(1, shown[n].Count));
            MeasureRows(size, guys.Count);

            // ---- noms, dans la taille du texte du chat ; la colonne prend la largeur du plus long (45 % au plus)
            float font = ChatFontSize();
            float widest = 0f;
            for (int r = 0; r < guys.Count; r++)
            {
                var g = guys[r];
                string label = Settings.PlayerNumbers.Value ? Game.RichLabel(g) : PlayerColors.GuyName(g);
                var n = UIKit.Tmp(names, "Name" + g.Slot, label, font, Theme.White);
                n.enableWordWrapping = false;
                n.overflowMode = TextOverflowModes.Ellipsis;
                n.alignment = TextAlignmentOptions.MidlineLeft;
                n.raycastTarget = false;
                Put(n.rectTransform, 0f, RowTop(r), 0f, rowHeight, stretchWidth: true);
                float w = n.GetPreferredValues(label).x;
                if (w < 1f) w = System.Text.RegularExpressions.Regex.Replace(label, "<[^>]*>", "").Length * font * 0.6f;
                widest = Mathf.Max(widest, w);
            }
            nameWidth = Mathf.Ceil(Mathf.Min(Mathf.Max(widest + 6f, 70f), size.x * 0.45f));
            names.sizeDelta = new Vector2(nameWidth, 0f);
            area.offsetMin = new Vector2(nameWidth + 4f, 0f);
            MeasureCells(size, columns, nodes.Count);

            // ---- tableau
            int headFont = Mathf.Clamp(Mathf.RoundToInt(nodeHeaderHeight * 0.62f), 12, 34);

            // bouton du coin, au-dessus des noms : tout replier (seul le vote final de chaque noeud) ou tout deplier
            var all = Img(names, "QolCollapseAll", white, new Color(1f, 1f, 1f, 0.12f), true);
            Put(all.rectTransform, 0f, 0f, 0f, nodeHeaderHeight, stretchWidth: true);
            var ab = all.gameObject.AddComponent<Button>();
            ab.transition = Selectable.Transition.ColorTint;
            var acb = ColorBlock.defaultColorBlock;
            acb.highlightedColor = new Color(1.8f, 1.8f, 1.8f, 1f);
            acb.colorMultiplier = 2f;
            ab.colors = acb;
            ab.navigation = new Navigation { mode = Navigation.Mode.None };
            ab.onClick.AddListener(ToggleAll);
            var at = UIKit.Text(all.transform, "Text", collapseAll ? "Expand" : "Collapse", Mathf.Max(11, Mathf.RoundToInt(headFont * 0.8f)), Theme.White, TextAnchor.MiddleCenter);
            at.rectTransform.Stretch();
            at.horizontalOverflow = HorizontalWrapMode.Overflow;
            at.raycastTarget = false;
            UIKit.Tooltip(all.gameObject, collapseAll
                ? "Show every proposal of every node."
                : "Show only the final vote of every node. Click a node to fold or unfold it alone.");
            int numFont = Mathf.Clamp(Mathf.RoundToInt(propHeaderHeight * 0.85f), 10, 26);
            float tableHeight = RowTop(guys.Count) - RowSpacing;
            float x = 0f;
            for (int k = 0; k < nodes.Count; k++)
            {
                var node = nodes[k];
                if (k > 0)
                {
                    // trait vertical entre deux noeuds, sur toute la hauteur
                    var sep = Img(table, "Separator", white, SeparatorColor, false);
                    Put(sep.rectTransform, x + NodeGap, 0f, SeparatorWidth, tableHeight);
                    x += 2f * NodeGap + SeparatorWidth;
                }
                var list = props[node];
                var cols_ = shown[node];
                int cols = Mathf.Max(1, cols_.Count);
                float width = cols * cellWidth + (cols - 1) * CellSpacing;
                int chosen = ChosenIndex(node, list);
                bool folded = Folded(node.NodeNumber) && list.Count > 1;

                // en-tete du noeud (couleur du jeu selon l'etat) ; un clic replie ou deplie ses propositions
                var head = Img(table, "Node" + node.NodeNumber, white, NodeColor(node.State), list.Count > 1);
                Put(head.rectTransform, x, 0f, width, nodeHeaderHeight);
                if (list.Count > 1)
                {
                    int number = node.NodeNumber;
                    var b = head.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.ColorTint;
                    var cb = ColorBlock.defaultColorBlock;
                    cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
                    cb.colorMultiplier = 1.5f;
                    b.colors = cb;
                    b.navigation = new Navigation { mode = Navigation.Mode.None };
                    b.onClick.AddListener(() => ToggleNode(number));
                    UIKit.Tooltip(head.gameObject, folded
                        ? "Node " + number + ": only its final vote is shown (" + (list.Count - 1) + " earlier proposals hidden). Click to show every proposal."
                        : "Click to show only the final vote of node " + number + ".");
                }
                string label = width >= headFont * 3.2f ? "Node " + node.NodeNumber : "N" + node.NodeNumber; // replie : pas de "+N", l'infobulle le dit
                var ht = UIKit.Text(head.transform, "Text", label, headFont, Theme.White, TextAnchor.MiddleCenter);
                ht.rectTransform.Stretch();
                ht.horizontalOverflow = HorizontalWrapMode.Overflow;
                ht.raycastTarget = false;

                if (list.Count == 0)
                {
                    // noeud pas encore joue : une colonne vide, comme dans le tableau du jeu
                    for (int r = 0; r < guys.Count; r++)
                        Put(Img(table, "Cell", cellSprite ?? white, cellColor, false).rectTransform, x, RowTop(r), cellWidth, rowHeight);
                }
                for (int c = 0; c < cols_.Count; c++)
                {
                    int i = cols_[c];
                    var p = list[i];
                    bool isChosen = i == chosen;
                    float cx = x + c * (cellWidth + CellSpacing);
                    // numero de la proposition (la retenue a la couleur du noeud), infobulle avec le detail
                    var num = Img(table, "P" + (i + 1), cellSprite ?? white, isChosen ? NodeColor(node.State) : new Color(1, 1, 1, 0.05f), true);
                    Put(num.rectTransform, cx, nodeHeaderHeight + RowSpacing, cellWidth, propHeaderHeight);
                    var nt = UIKit.Text(num.transform, "N", (i + 1).ToString(), numFont, isChosen ? Theme.White : Theme.TextGray, TextAnchor.MiddleCenter);
                    nt.rectTransform.Stretch();
                    nt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    nt.verticalOverflow = VerticalWrapMode.Overflow;
                    nt.raycastTarget = false;
                    UIKit.Tooltip(num.gameObject, ProposalTip(node, p, i, isChosen));
                    for (int r = 0; r < guys.Count; r++) PlayerCell(guys[r], p, cx, RowTop(r));
                }
                x += width;
            }
            table.sizeDelta = new Vector2(x, tableHeight);
            scroll.horizontalNormalizedPosition = 1f; // le noeud en cours, a droite
        }

        /// <summary>Bouton du coin : tout replier ou tout deplier (les inversions noeud par noeud sont oubliees).</summary>
        private static void ToggleAll()
        {
            collapseAll = !collapseAll;
            collapsed.Clear();
            pending = true;
        }

        /// <summary>Replie (seul le vote final reste) ou deplie un noeud.</summary>
        private static void ToggleNode(int node)
        {
            if (!collapsed.Remove(node)) collapsed.Add(node);
            pending = true;
        }

        /// <summary>Haut de la ligne du joueur r (0 = premier), sous les deux lignes d'en-tete.</summary>
        private static float RowTop(int r) => nodeHeaderHeight + propHeaderHeight + 2f * RowSpacing + r * (rowHeight + RowSpacing);

        /// <summary>La hauteur des lignes remplit toute la hauteur du chat.</summary>
        private static void MeasureRows(Vector2 size, int players)
        {
            int p = Mathf.Max(1, players);
            float rows = p + NodeHeaderRows + PropHeaderRows;
            float h = Mathf.Clamp((size.y - RowSpacing * (p + 1)) / rows, MinRowHeight, MaxRowHeight);
            nodeHeaderHeight = Mathf.Floor(h * NodeHeaderRows);
            propHeaderHeight = Mathf.Floor(h * PropHeaderRows);
            rowHeight = Mathf.Clamp(Mathf.Floor((size.y - RowSpacing * (p + 1) - nodeHeaderHeight - propHeaderHeight) / p), MinRowHeight, MaxRowHeight);
        }

        /// <summary>Largeur des cases : la place a droite des noms, partagee entre toutes les colonnes (bornee).</summary>
        private static void MeasureCells(Vector2 size, int columns, int nodeCount)
        {
            float available = size.x - nameWidth - 4f;
            int seps = Mathf.Max(0, nodeCount - 1);
            float fixedWidth = seps * (SeparatorWidth + 2f * NodeGap) + Mathf.Max(0, columns - nodeCount) * CellSpacing;
            cellWidth = Mathf.Floor(Mathf.Clamp((available - fixedWidth) / Mathf.Max(1, columns), MinCellWidth, MaxCellWidth));
        }

        /// <summary>Taille du texte des messages du chat (celle de son modele de ligne, fois le reglage CHAT TEXT SIZE).</summary>
        private static float ChatFontSize()
        {
            float baseSize = 0f;
            try
            {
                var log = Game.PM?.ui?.ChatControl?.chatLog;
                var prefab = log != null ? Traverse.Create(log).Field("ChatTextPrefab").GetValue<Component>() : null;
                var tmp = prefab != null ? prefab.GetComponent<TextMeshProUGUI>() : null;
                if (tmp != null) baseSize = tmp.fontSize;
            }
            catch { }
            if (baseSize <= 0f) baseSize = 20f;
            return Mathf.Round(baseSize * Settings.ChatTextSize.Value / 100f);
        }

        /// <summary>Case d'un joueur pour une proposition, comme celles du jeu : fond, equipe, cadre du proposeur, vote.</summary>
        private static void PlayerCell(Guy g, ProposeHistory p, float x, float y)
        {
            var cell = Img(table, "Cell", cellSprite ?? white, cellColor, true);
            Put(cell.rectTransform, x, y, cellWidth, rowHeight);
            bool onTeam = p.ProposedPlayers.Contains(g);
            bool leader = p.Proposer == g;
            bool yes = p.AgreedGuys != null && p.AgreedGuys.Contains(g), no = p.RefusedGuys != null && p.RefusedGuys.Contains(g);
            if (onTeam) Img(cell.transform, "OnMission", white, teamColor, false).rectTransform.Stretch(2, 2, 2, 2);
            if (leader)
            {
                var frame = Img(cell.transform, "Leader", leaderSprite ?? white, leaderColor, false);
                if (leaderSprite != null) frame.type = Image.Type.Sliced;
                frame.rectTransform.Stretch();
            }
            if (yes || no)
            {
                var v = Img(cell.transform, "Vote", yes ? forIcon : againstIcon, Color.white, false);
                v.preserveAspect = true;
                v.rectTransform.Stretch(2, 2, 2, 2);
            }
            string tip = g.Username + (leader ? " proposed this team" : onTeam ? " was on this team" : " was not on this team")
                + (yes ? ", voted for it." : no ? ", voted against it." : ".");
            UIKit.Tooltip(cell.gameObject, tip);
        }

        /// <summary>Colonne de l'equipe retenue : la derniere d'un noeud joue (ou la derniere acceptee du noeud en cours).</summary>
        private static int ChosenIndex(NodeHistory node, List<ProposeHistory> list)
        {
            if (list.Count == 0) return -1;
            bool done = node.State == NodeState.Secured || node.State == NodeState.Hacked;
            var last = list[list.Count - 1];
            bool accepted = last.AgreedGuys != null && last.RefusedGuys != null && last.AgreedGuys.Count > last.RefusedGuys.Count;
            return done || accepted ? list.Count - 1 : -1;
        }

        private static Color NodeColor(NodeState state)
        {
            if (vh == null) return Theme.TabIdle;
            switch (state)
            {
                case NodeState.Secured: return vh.NodeSecuredColor;
                case NodeState.Hacked: return vh.NodeHackedColor;
                case NodeState.Active: return vh.NodeActiveColor;
                default: return vh.NodeDefaultColor;
            }
        }

        private static string ProposalTip(NodeHistory node, ProposeHistory p, int index, bool chosen)
        {
            string who = p.Proposer != null ? Game.PlainLabel(p.Proposer) : "?";
            int yes = p.AgreedGuys?.Count ?? 0, no = p.RefusedGuys?.Count ?? 0;
            string result = yes + no == 0 ? "vote in progress" : (yes > no ? "accepted" : "refused") + $" {yes}-{no}";
            string team = string.Join(", ", p.ProposedPlayers.Select(Game.PlainLabel).ToArray());
            return $"Node {node.NodeNumber}, proposal {index + 1} by {who}: {result}.\nTeam: {team}."
                + (chosen ? "\nThis is the team that went on the node." : "");
        }

        /// <summary>Empreinte de l'historique, pour ne reconstruire que s'il a change.</summary>
        private static int Signature(MatchHistory hist)
        {
            unchecked
            {
                int h = 17;
                foreach (var node in hist.NodeHistory)
                {
                    h = h * 31 + (int)node.State;
                    foreach (var p in node.ProposeHistoryList)
                    {
                        if (p == null) continue;
                        h = h * 31 + (p.ProposedPlayers?.Count ?? 0);
                        h = h * 31 + (p.AgreedGuys?.Count ?? 0) * 7 + (p.RefusedGuys?.Count ?? 0);
                    }
                }
                return h;
            }
        }

        // ------------------------------------------------------------------ briques

        private static void Clear(RectTransform rt)
        {
            for (int i = rt.childCount - 1; i >= 0; i--)
            {
                var ch = rt.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }
        }

        private static Image Img(Transform parent, string name, Sprite sprite, Color color, bool raycast)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>Place un element par son coin haut gauche (en pixels depuis le haut gauche de son parent).</summary>
        private static void Put(RectTransform rt, float x, float y, float w, float h, bool stretchWidth = false)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(stretchWidth ? 1f : 0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(stretchWidth ? 0f : w, h);
        }
    }

    /// <summary>Le jeu met a jour son historique des votes : on mettra le notre a jour.</summary>
    [HarmonyPatch(typeof(VoteHistory), nameof(VoteHistory.LoadFromGameSession))]
    internal static class Patch_VoteHistoryLoad
    {
        private static void Postfix() => VoteHistoryView.OnHistoryChanged();
    }
}

namespace QualityOfLife
{
    /// <summary>Test : ecrit dans le log la structure du tableau des votes du jeu (commande "dumpvh").</summary>
    internal static class VoteHistoryDump
    {
        public static void DumpTransform(Transform t)
        {
            if (t == null) return;
            var sb = new System.Text.StringBuilder(t.name + " dump:\n");
            Walk(t, 0, sb);
            Plugin.Log.LogInfo(sb.ToString());
        }

        public static void Dump()
        {
            var vh = Game.PM?.ui?.VoteHistory;
            if (vh == null) return;
            var sb = new System.Text.StringBuilder("VoteHistory dump:\n");
            Walk(vh.transform, 0, sb);
            Plugin.Log.LogInfo(sb.ToString());
        }

        private static void Walk(Transform t, int depth, System.Text.StringBuilder sb)
        {
            if (depth > 6) return;
            var rt = t as RectTransform;
            sb.Append(new string(' ', depth * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (inactive)");
            if (rt != null) sb.Append($" [aMin{rt.anchorMin} aMax{rt.anchorMax} pos{rt.anchoredPosition} size{rt.sizeDelta} rect{rt.rect.size}]");
            var img = t.GetComponent<Image>();
            if (img != null) sb.Append($" Image spr={(img.sprite != null ? img.sprite.name : "null")} col=#{ColorUtility.ToHtmlStringRGBA(img.color)} en={img.enabled}");
            var txt = t.GetComponent<Text>();
            if (txt != null) sb.Append($" Text '{txt.text}' size={txt.fontSize}");
            var tmp = t.GetComponent<TMPro.TextMeshProUGUI>();
            if (tmp != null) sb.Append($" TMP '{tmp.text}' size={tmp.fontSize} align={tmp.alignment}");
            foreach (var c in t.GetComponents<Component>())
                if (c is LayoutGroup lg) sb.Append($" {lg.GetType().Name}(spacing={(lg is HorizontalOrVerticalLayoutGroup h ? h.spacing : 0)} pad={lg.padding.left},{lg.padding.right},{lg.padding.top},{lg.padding.bottom})");
            sb.Append('\n');
            // une seule ligne de joueur suffit
            int n = 0;
            foreach (Transform c in t)
            {
                if (t.name == "Players" && n++ > 0) break;
                Walk(c, depth + 1, sb);
            }
        }
    }
}
