using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Mini-jeu cache, en solo : HACKER HUNT. Une partie de MINDNIGHT deja jouee : pour chaque noeud (n1, n2...),
    /// l'equipe et le resultat (vert : securise ; rouge : hacke, avec le nombre de hacks). Les hackers peuvent
    /// securiser pour se cacher : un noeud vert n'apprend rien, un noeud a 1 hack peut contenir 2 hackers. Il faut trouver
    /// les hackers ; chaque enigme a une seule solution (voir HuntPuzzle). Six niveaux, de EASY (5 joueurs, 2 hackers) a
    /// NIGHTMARE (10 joueurs, 6 hackers). Deux bonnes reponses font monter d'un niveau, une erreur fait descendre.
    /// Clic gauche : hacker, clic droit (ou Ctrl+clic sur Mac) : agent (un second clic retire la marque).
    /// Le niveau, la serie et l'enigme en cours sont sauvegardes (PlayerPrefs) d'une session et d'une mise a jour a l'autre.
    /// La fenetre se deplace par son bandeau ; tant qu'elle est ouverte, les touches ne vont plus au jeu, sauf pour le chat.
    /// Echap la ferme (si on ecrit dans le chat, Echap annule d'abord la saisie).
    /// </summary>
    internal static class MiniGame
    {
        private static readonly KeyCode Toggle = (KeyCode)289; // secret
        // second raccourci, Ctrl+G (ou Cmd+G sur Mac) : sur Mac, F8 est la touche lecture/pause et le jeu ne la recoit qu'avec fn.
        // Pas de H ni de S : en mission, le jeu hackerait ou securiserait.
        private static readonly KeyCode Toggle2 = (KeyCode)103;
        private static bool IsMac => Application.platform == RuntimePlatform.OSXPlayer;
        private static bool Ctrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        private static bool Cmd => IsMac && (Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand));
        private static bool TogglePressed => Input.GetKeyDown(Toggle) || (Input.GetKeyDown(Toggle2) && (Ctrl || Cmd));
        private const string BestPref = "qol_hh";
        private static int Best
        {
            get => PlayerPrefs.GetInt(BestPref, 0);
            set { PlayerPrefs.SetInt(BestPref, value); PlayerPrefs.Save(); }
        }

        private sealed class Level
        {
            public string Name;
            public Color Color;
            public HuntPuzzle.Spec Spec;
            public int Players => Spec.Players;
            public int Hackers => Spec.Hackers;
        }

        // MaxNodes : noeuds rouges au plus (plus 2 verts au plus), pour que la fenetre tienne a l'ecran
        private static readonly Level[] Levels =
        {
            new Level { Name = "EASY",      Color = Theme.Hex("#6FE015"), Spec = new HuntPuzzle.Spec { Players = 5,  Hackers = 2, SizeMin = 2, SizeMax = 3, MaxNodes = 7,  HackChance = 0.75, Prune = false } },
            new Level { Name = "NORMAL",    Color = Theme.Hex("#FFEC16"), Spec = new HuntPuzzle.Spec { Players = 6,  Hackers = 2, SizeMin = 2, SizeMax = 4, MaxNodes = 8,  HackChance = 0.7,  Prune = true } },
            new Level { Name = "HARD",      Color = Theme.Hex("#FF8113"), Spec = new HuntPuzzle.Spec { Players = 7,  Hackers = 3, SizeMin = 2, SizeMax = 4, MaxNodes = 10, HackChance = 0.6,  Prune = true } },
            new Level { Name = "EXPERT",    Color = Theme.Hex("#ED1C25"), Spec = new HuntPuzzle.Spec { Players = 8,  Hackers = 4, SizeMin = 3, SizeMax = 5, MaxNodes = 12, HackChance = 0.55, Prune = true } },
            new Level { Name = "INSANE",    Color = Theme.Hex("#D31FD4"), Spec = new HuntPuzzle.Spec { Players = 10, Hackers = 5, SizeMin = 3, SizeMax = 5, MaxNodes = 13, HackChance = 0.5,  Prune = true } },
            new Level { Name = "NIGHTMARE", Color = Theme.Hex("#8B3DFF"), Spec = new HuntPuzzle.Spec { Players = 10, Hackers = 6, SizeMin = 3, SizeMax = 6, MaxNodes = 13, HackChance = 0.5,  Prune = true } },
        };
        private const int PointsPerLevel = 2;

        // couleurs des joueurs du jeu (et deux de plus pour 9 et 10 joueurs)
        private static readonly Color[] PlayerColor =
        {
            Theme.Hex("#00A6F6"), Theme.Hex("#D31FD4"), Theme.Hex("#6FE015"), Theme.Hex("#9D9D9D"), Theme.Hex("#FF8113"),
            Theme.Hex("#FFEC16"), Theme.Hex("#00B48B"), Theme.Hex("#0041F6"), Theme.Hex("#C08A5A"), Theme.Hex("#E8E8E8"),
        };
        private static readonly Color SecuredColor = Theme.Hex("#1DA61D"), HackedColor = Theme.Hex("#ED1C25");
        private static readonly Color Line = Theme.Hex("#333333"), Dim = Theme.Hex("#8A8A8A");

        private const int None = 0, MarkHacker = 1, MarkAgent = 2;

        private static RectTransform panel, nodesBox, playersBox, levelPips;
        private static Text levelText, streakText, infoText, countText;
        private static Image levelBadge;
        private static Button checkButton;

        private static int level, points, streak; // niveau de la prochaine enigme
        private static int puzzleLevel;           // niveau de l'enigme affichee
        private static Level Cur => Levels[puzzleLevel];
        private static HashSet<int> hackers = new HashSet<int>();
        private static readonly Dictionary<int, int> marks = new Dictionary<int, int>();
        private static List<HuntPuzzle.Node> nodes = new List<HuntPuzzle.Node>();
        private static bool answered, lastWin, loading;
        private static int loadFrame;
        private static readonly System.Random rng = new System.Random();
        private static EventSystem navOff; // ses fleches ne deplacent plus la selection des menus pendant le jeu
        private static bool restored;

        public static bool IsOpen => panel != null && panel.gameObject.activeSelf;

        public static void Tick()
        {
            HuntCode.Attach();
            if (TogglePressed && !InputGuard.Typing) ToggleWindow();
            if (loading && IsOpen && Time.frameCount > loadFrame + 1)
            {
                loading = false;
                NewPuzzle();
            }
        }

        public static void ToggleWindow()
        {
            if (IsOpen) Close();
            else Open();
        }

        public static void Close()
        {
            if (navOff != null) navOff.sendNavigationEvents = true;
            navOff = null;
            if (panel != null) panel.gameObject.SetActive(false);
        }

        private static void Open()
        {
            Build();
            if (!restored) { restored = true; Features.Safe("hacker hunt load", Load); }
            if (nodes.Count == 0) RequestPuzzle();
            else Draw();
            panel.gameObject.SetActive(true);
            panel.SetAsLastSibling();
            KeepOnScreen();
            Plugin.Log.LogInfo("HACKER HUNT: window opened.");
            Features.Safe("mission hold", HuntCode.StopMissionHold);
            var es = EventSystem.current;
            if (es != null)
            {
                es.SetSelectedGameObject(null);
                if (es.sendNavigationEvents) { es.sendNavigationEvents = false; navOff = es; }
            }
        }

        // ------------------------------------------------------------------ enigme

        private static void NewPuzzle()
        {
            marks.Clear();
            answered = false;
            // plus d'une seconde sans enigme valable : on prend le niveau en dessous (EASY trouve toujours, en moins d'1 ms)
            HuntPuzzle puzzle = null;
            for (puzzleLevel = level; puzzle == null; puzzleLevel--)
            {
                puzzle = HuntPuzzle.Create(Cur.Spec, rng, puzzleLevel == 0 ? 0 : puzzleLevel == level ? 1000 : 300);
                if (puzzle != null) break;
                Plugin.Log.LogInfo("HACKER HUNT: no " + Cur.Name + " puzzle in time, trying an easier level.");
            }
            hackers = puzzle.Hackers;
            nodes = puzzle.Nodes;
            Save();
            Draw();
        }

        // ------------------------------------------------------------------ sauvegarde

        // Dans les PlayerPrefs du jeu (registre de Windows, comme le record) : rien ne s'y perd d'une session ou d'une mise
        // a jour a l'autre, ni meme si les mods sont desinstalles. Niveau, progression, serie, et l'enigme en cours.
        private const string StatePref = "qol_hh_state";

        private static void Save()
        {
            if (loading) return; // pas d'enigme a garder : la suivante se genere
            Features.Safe("hacker hunt save", () =>
            {
                var o = new Dictionary<string, object>
                {
                    ["v"] = 1L,
                    ["level"] = (long)level,
                    ["points"] = (long)points,
                    ["streak"] = (long)streak,
                    ["puzzleLevel"] = (long)puzzleLevel,
                    ["answered"] = answered,
                    ["win"] = lastWin,
                    ["hackers"] = hackers.Select(h => (object)(long)h).ToList(),
                    ["nodes"] = nodes.Select(nd => (object)new Dictionary<string, object>
                    {
                        ["team"] = nd.Team.Select(p => (object)(long)p).ToList(),
                        ["hacks"] = (long)nd.Hacks,
                    }).ToList(),
                    ["marks"] = marks.Select(kv => (object)new List<object> { (long)kv.Key, (long)kv.Value }).ToList(),
                };
                PlayerPrefs.SetString(StatePref, MiniJson.Write(o));
                PlayerPrefs.Save();
            });
        }

        /// <summary>Reprend la derniere session. Une sauvegarde abimee ou d'une autre version des niveaux est ignoree.</summary>
        private static void Load()
        {
            string json = PlayerPrefs.GetString(StatePref, "");
            if (string.IsNullOrEmpty(json) || !(MiniJson.Read(json) is Dictionary<string, object> o)) return;
            int max = Levels.Length - 1;
            level = Mathf.Clamp(MiniJson.Int(o, "level"), 0, max);
            points = Mathf.Clamp(MiniJson.Int(o, "points"), 0, PointsPerLevel - 1);
            streak = Math.Max(0, MiniJson.Int(o, "streak"));

            // l'enigme en cours, seulement si elle tient encore avec les regles du niveau
            int pl = MiniJson.Int(o, "puzzleLevel");
            if (pl < 0 || pl > max) return;
            var spec = Levels[pl].Spec;
            var hs = new HashSet<int>(MiniJson.List(o, "hackers").Select(ToInt));
            if (hs.Count != spec.Hackers || hs.Any(h => h < 0 || h >= spec.Players)) return;
            var ns = new List<HuntPuzzle.Node>();
            foreach (var item in MiniJson.List(o, "nodes"))
            {
                if (!(item is Dictionary<string, object> d)) return;
                var team = MiniJson.List(d, "team").Select(ToInt).ToArray();
                if (team.Length == 0 || team.Any(p => p < 0 || p >= spec.Players)) return;
                ns.Add(new HuntPuzzle.Node { Team = team, Hacks = MiniJson.Int(d, "hacks") });
            }
            if (ns.Count == 0) return;

            puzzleLevel = pl;
            hackers = hs;
            nodes = ns;
            answered = MiniJson.Bool(o, "answered");
            lastWin = MiniJson.Bool(o, "win");
            marks.Clear();
            foreach (var item in MiniJson.List(o, "marks"))
                if (item is List<object> kv && kv.Count == 2)
                {
                    int p = ToInt(kv[0]), m = ToInt(kv[1]);
                    if (p >= 0 && p < spec.Players && (m == MarkHacker || m == MarkAgent)) marks[p] = m;
                }
        }

        private static int ToInt(object v) => v is long l ? (int)l : v is double d ? (int)d : -1;

        /// <summary>"Loading" s'affiche, et l'enigme se genere deux images plus tard (le temps que l'ecran se mette a jour).</summary>
        private static void RequestPuzzle()
        {
            loading = true;
            loadFrame = Time.frameCount;
            marks.Clear();
            answered = false;
            Draw();
        }

        private static int Mark(int p) => marks.TryGetValue(p, out int m) ? m : None;
        private static int HackersMarked => marks.Values.Count(m => m == MarkHacker);

        /// <summary>Clic gauche : hacker (un second clic retire la marque).</summary>
        private static void LeftClick(int p)
        {
            // Mac : Ctrl+clic est le clic droit habituel (souris a un bouton, trackpad)
            if (IsMac && Ctrl) { RightClick(p); return; }
            if (answered) return;
            if (Mark(p) == MarkHacker) marks.Remove(p);
            else if (HackersMarked < Cur.Hackers) marks[p] = MarkHacker;
            Save();
            Draw();
        }

        /// <summary>Clic droit : agent (un second clic retire la marque).</summary>
        private static void RightClick(int p)
        {
            if (answered) return;
            if (Mark(p) == MarkAgent) marks.Remove(p);
            else marks[p] = MarkAgent;
            Save();
            Draw();
        }

        private static void Check()
        {
            if (loading) return;
            if (answered) { RequestPuzzle(); return; }
            if (HackersMarked != Cur.Hackers) return;
            answered = true;
            lastWin = marks.Where(kv => kv.Value == MarkHacker).Select(kv => kv.Key).All(hackers.Contains);
            if (lastWin)
            {
                streak++;
                if (streak > Best) Best = streak;
                if (++points >= PointsPerLevel && level < Levels.Length - 1) { level++; points = 0; }
            }
            else
            {
                streak = 0;
                points = 0;
                if (level > 0) level--;
            }
            Save();
            Draw();
        }

        // ------------------------------------------------------------------ fenetre

        private const float W = 660f, RowH = 38f, NodesTop = 104f;

        private static void Build()
        {
            if (panel != null) return;
            var frame = UIKit.Image(Overlay.Root, "QolMiniGame", PixelArt.PanelFrame(), Color.white, true);
            frame.gameObject.AddComponent<QolClickSink>();
            panel = frame.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, 600f));

            // bandeau : titre (on deplace la fenetre par lui), niveau et sa progression
            var head = UIKit.Image(panel, "Head", Theme.GameSprite("whitepixel"), Theme.Hex("#1A1A1A"), true);
            head.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(W - 8f, 52f));
            var drag = head.gameObject.AddComponent<QolDragHandle>();
            drag.Target = panel;
            drag.OnMove = KeepOnScreen;
            var title = UIKit.Text(head.transform, "Title", "HACKER HUNT", 36, HackedColor, TextAnchor.MiddleLeft);
            title.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(260f, 46f));
            levelBadge = UIKit.Image(head.transform, "Level", Theme.GameSprite("whitepixel"), Color.white);
            levelBadge.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-56f, 0f), new Vector2(200f, 34f));
            levelText = UIKit.Text(levelBadge.transform, "Text", "", 22, Color.black, TextAnchor.MiddleCenter);
            levelText.rectTransform.Stretch();
            levelPips = UIKit.Rect("Pips", head.transform).Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-266f, 0f), new Vector2(30f, 12f));
            // croix pour fermer (comme les notes)
            var close = UIKit.FlatButton(head.transform, "Close", null, 0, Theme.TabIdle, Theme.White, Close);
            ((RectTransform)close.transform).Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(34f, 34f));
            var x = UIKit.Image(close.transform, "Icon", PixelArt.CloseIcon(), Color.white);
            x.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));

            streakText = UIKit.Text(panel, "Streak", "", 20, Dim, TextAnchor.MiddleLeft);
            streakText.rectTransform.Place(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -62f), new Vector2(W - 44f, 30f));
            countText = UIKit.Text(panel, "Count", "", 20, Theme.White, TextAnchor.MiddleRight);
            countText.rectTransform.Place(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -62f), new Vector2(W - 44f, 30f));

            nodesBox = UIKit.Rect("Nodes", panel).Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -NodesTop), new Vector2(W - 40f, 100f));
            playersBox = UIKit.Rect("Players", panel).Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 136f), new Vector2(W - 40f, 58f));

            infoText = UIKit.Text(panel, "Info", "", 20, Dim, TextAnchor.MiddleCenter);
            infoText.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 74f), new Vector2(W - 40f, 54f));
            checkButton = UIKit.FlatButton(panel, "Check", "CHECK", 26, Theme.Hex("#3A3A3A"), Theme.White, Check);
            ((RectTransform)checkButton.transform).Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(240f, 46f));
            panel.gameObject.SetActive(false);
        }

        /// <summary>La fenetre reste entiere dans l'ecran du jeu (deplacee ou agrandie), sinon on pourrait la perdre.</summary>
        private static void KeepOnScreen()
        {
            if (panel == null || !(panel.parent is RectTransform parent)) return;
            Vector2 room = (parent.rect.size - panel.rect.size) / 2f;
            room = Vector2.Max(room, Vector2.zero); // plus grande que l'ecran : centree
            var pos = panel.anchoredPosition;
            panel.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, -room.x, room.x), Mathf.Clamp(pos.y, -room.y, room.y));
        }

        private static void Clear(RectTransform box)
        {
            for (int i = box.childCount - 1; i >= 0; i--)
            {
                var ch = box.GetChild(i).gameObject;
                ch.SetActive(false);
                UnityEngine.Object.Destroy(ch);
            }
        }

        private static string Name(int p) => (p + 1).ToString();

        /// <summary>Icone hacker ou agent (celle des notes de Quality Of Life, du jeu en partie) dans le coin d'un joueur.</summary>
        private static void MarkIcon(Transform chip, int mark, float size)
        {
            if (mark == None) return;
            var img = UIKit.Image(chip, "Mark", TagArt.Opinion(mark == MarkHacker ? Tags.Hacker : Tags.Agent), Color.white);
            img.preserveAspect = true;
            img.rectTransform.Place(new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-3f, -3f), new Vector2(size, size));
        }

        private static void Draw()
        {
            if (panel == null) return;
            var lv = Cur;

            // bandeau : niveau de l'enigme, et la progression vers le suivant
            int shownLevel = loading ? level : puzzleLevel; // pendant le chargement : le niveau demande
            lv = Levels[shownLevel];
            levelBadge.color = lv.Color;
            levelText.text = "LV " + (shownLevel + 1) + "  " + lv.Name;
            Clear(levelPips);
            if (level < Levels.Length - 1)
                for (int i = 0; i < PointsPerLevel; i++)
                {
                    var pip = UIKit.Image(levelPips, "Pip", null, i < points ? Levels[level].Color : Theme.Hex("#444444"));
                    pip.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-i * 16f, 0f), new Vector2(11f, 11f));
                }
            streakText.text = lv.Players + " players, " + lv.Hackers + " hackers   <color=#5E5E5E>|</color>   Streak " + streak + "   Best " + Best;
            countText.text = answered ? "" : "Hackers marked " + HackersMarked + "/" + lv.Hackers;

            nodesBox.gameObject.SetActive(!loading);
            playersBox.gameObject.SetActive(!loading);
            if (loading)
            {
                countText.text = "";
                infoText.text = "<color=#FFFFFF>LOADING...</color>";
                checkButton.GetComponentInChildren<Text>().text = "LOADING...";
                checkButton.interactable = false;
                return;
            }

            // noeuds
            Clear(nodesBox);
            float h = nodes.Count * RowH;
            nodesBox.sizeDelta = new Vector2(W - 40f, h);
            for (int i = 0; i < nodes.Count; i++)
            {
                var nd = nodes[i];
                bool hacked = nd.Hacks > 0;
                var row = UIKit.Rect("n" + (i + 1), nodesBox).Place(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -i * RowH), new Vector2(W - 40f, RowH));
                if (i > 0)
                {
                    var sep = UIKit.Image(row, "Sep", null, Line);
                    sep.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W - 40f, 2f));
                }
                var pill = UIKit.Image(row, "Node", null, hacked ? HackedColor : SecuredColor);
                pill.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(48f, 30f));
                UIKit.Text(pill.transform, "N", "n" + (i + 1), 22, Theme.White, TextAnchor.MiddleCenter).rectTransform.Stretch();
                for (int j = 0; j < nd.Team.Length; j++)
                {
                    int p = nd.Team[j];
                    var chip = UIKit.Image(row, "P", null, PlayerColor[p]);
                    chip.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(66f + j * 40f, 0f), new Vector2(32f, 30f));
                    UIKit.Text(chip.transform, "N", Name(p), 20, Color.black, TextAnchor.MiddleCenter).rectTransform.Stretch();
                    MarkIcon(chip.transform, Mark(p), 16f);
                }
                string res = hacked ? "<color=#ED1C25>" + nd.Hacks + " HACKER" + (nd.Hacks > 1 ? "S" : "") + " DETECTED</color>"
                    : "<color=#1DA61D>SECURED</color>";
                UIKit.Text(row, "Result", res, 22, Theme.White, TextAnchor.MiddleRight)
                    .rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(300f, RowH));
            }
            // la fenetre suit le nombre de noeuds
            panel.sizeDelta = new Vector2(W, NodesTop + h + 220f);
            KeepOnScreen();

            // joueurs : clic gauche hacker, clic droit agent ; apres la reponse, les vrais hackers sont encadres de rouge
            Clear(playersBox);
            int n = lv.Players;
            float size = n > 8 ? 48f : 54f, gap = n > 8 ? 10f : 14f, total = n * size + (n - 1) * gap;
            for (int p = 0; p < n; p++)
            {
                int pp = p;
                float x = -total / 2f + p * (size + gap);
                if (answered && hackers.Contains(p))
                {
                    var ring = UIKit.Image(playersBox, "Ring", null, HackedColor);
                    ring.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x - 4f, 0f), new Vector2(size + 8f, size + 8f));
                }
                var b = UIKit.FlatButton(playersBox, "Player" + (p + 1), Name(p), 28, PlayerColor[p], Color.black, () => LeftClick(pp));
                // meme couleur que dans les noeuds : le multiplicateur de FlatButton (x1.5) eclaircissait le bouton
                var cb = b.colors;
                cb.colorMultiplier = 1f;
                cb.normalColor = cb.selectedColor = Color.white;
                cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
                cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
                b.colors = cb;
                ((RectTransform)b.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(size, size));
                b.gameObject.AddComponent<QolRightClick>().OnRight = () => RightClick(pp);
                MarkIcon(b.transform, Mark(p), 26f);
            }

            if (!answered)
                infoText.text = "Hackers may secure to hide: a node can hold more hackers than hacks.\n"
                    + "<color=#5E5E5E>Left click: hacker   Right click: agent   Click again to remove</color>";
            else
            {
                string next = level > puzzleLevel ? "\n<color=#6FE015>Level up: " + Levels[level].Name + "!</color>"
                    : level < puzzleLevel ? "\n<color=#5E5E5E>Back to " + Levels[level].Name + ".</color>" : "";
                infoText.text = (lastWin ? "<color=#1DA61D>Correct!</color>" : "<color=#ED1C25>Wrong.</color>")
                    + " The hackers were " + List(hackers) + "." + next;
            }
            checkButton.GetComponentInChildren<Text>().text = answered ? "NEXT" : "CHECK";
            checkButton.interactable = answered || HackersMarked == lv.Hackers;
        }

        private static string List(IEnumerable<int> set) => string.Join(", ", set.OrderBy(x => x).Select(Name).ToArray());
    }

    /// <summary>Clic droit sur un element (le Button du jeu ne gere que le gauche).</summary>
    public class QolRightClick : MonoBehaviour, IPointerClickHandler
    {
        public Action OnRight;

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) OnRight?.Invoke();
        }
    }
}
