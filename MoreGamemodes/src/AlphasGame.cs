using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.PlayStates;
using Mindnight.UI;
using UnityEngine;
using UnityEngine.UI;

namespace MoreGamemodes
{
    /// <summary>
    /// Mode Alphas (variante de DEFAULT, 5 a 7 joueurs, tous avec le mod). Chaque joueur est Alpha ou Beta.
    /// Les hackers Alpha hackent toujours, les hackers Beta securisent ; un Beta peut hacker une fois 2 noeuds
    /// securises, et devient alors Alpha pour le reste de la partie. Les hackers connaissent l'alignement de leurs
    /// coequipiers, personne d'autre ne voit celui des autres avant la fin.
    ///   1. Le joueur numero 1 tire les alignements et les envoie a tous dans un message code "[ALPHAS] xxxx"
    ///      (si son mod reste muet, le joueur suivant qui a le mod prend le relais).
    ///   2. Chaque autre mod repond par un message code : "bien recu", avec ce qu'il a recu.
    ///   3. Celui qui a distribue annonce en clair que le mode est pret, ou qui n'a pas repondu.
    /// Le mod bloque le bouton de mission interdit (croix noire). A la fin, tous les alignements sont reveles.
    /// </summary>
    internal static class AlphasGame
    {
        public const string Prefix = "[ALPHAS] ";
        public const string RetryCommand = "!alphas";
        public const int MinPlayers = 5, MaxPlayers = 7;
        public const int Alpha = 1, Beta = 2;
        /// <summary>Un hacker Beta peut hacker a partir de ce nombre de noeuds securises (il devient Alpha).</summary>
        public const int BetaMayHackAt = 2;

        public enum Kind : byte { Assign = 1, Ack = 2, Converted = 3 }
        private static readonly Codec codec = new Codec(Prefix, "REDACTED", (byte)Kind.Converted);

        private static bool active, gameEnded, shownIntro;
        private static string gameKey;
        private static int mask = -1;          // bit par siege : 1 = Alpha au depart. -1 : pas encore recu
        private static int distributor = -1;   // siege qui a tire les alignements
        private static int ackedMask = -1;     // alignements deja confirmes par notre mod (pas de double reponse)
        private static readonly HashSet<int> acked = new HashSet<int>();
        private static readonly HashSet<int> declared = new HashSet<int>(); // Beta devenus Alpha (dit par eux, ou nous)
        private static readonly HashSet<int> deduced = new HashSet<int>();  // Beta devenus Alpha (deduit des hacks)
        private static float lastStart = -100f, nextTick, nextDeduce;
        private static Coroutine routine;
        private static readonly System.Random rng = new System.Random();

        private static readonly Dictionary<int, Image> icons = new Dictionary<int, Image>();
        private static readonly Dictionary<PlayerInfoItem, string> roleTexts = new Dictionary<PlayerInfoItem, string>();
        private static Text compositionLine;
        private static pnlIntro introPanelDone;

        // ------------------------------------------------------------------ composition

        /// <summary>Alphas surs, Betas surs, joueurs tires au hasard (regles de la communaute).</summary>
        public static int[] Composition(int n)
        {
            switch (n)
            {
                case 5: return new[] { 2, 2, 1 };
                case 6: return new[] { 3, 2, 1 };
                case 7: return new[] { 3, 3, 1 };
                case 8: return new[] { 3, 3, 2 };
                default: return null;
            }
        }

        public static string CompositionText(int n, bool rich)
        {
            var c = Composition(n);
            if (c == null) return "";
            string a = rich ? AlphaArt.Word(true, c[0] > 1) : "Alpha" + (c[0] > 1 ? "s" : "");
            string b = rich ? AlphaArt.Word(false, c[1] > 1) : "Beta" + (c[1] > 1 ? "s" : "");
            return $"{c[0]} {a}, {c[1]} {b}, {c[2]} random";
        }

        // ------------------------------------------------------------------ etat

        private static bool DefaultCustom(PlayManager pm) =>
            pm != null && pm.GameSession?.Options != null && pm.GameSession.Options.GameMode == GameMode.Default
            && PayloadGame.LastMatchType == MatchType.Custom;

        private static bool Applies(PlayManager pm) => DefaultCustom(pm) && (Lobby.Current == Lobby.Mode.Alphas || SandboxBridge.AlphasSelected);

        private static bool CountOk(PlayManager pm) => pm.GuysList.Count >= MinPlayers && pm.GuysList.Count <= MaxPlayers;

        public static bool IsAlphasGame => active && PlayManager.Instance != null;

        private static int Me(PlayManager pm) => pm != null && pm.localGuy != null ? pm.localGuy.Slot : -1;

        private static bool InitialAlpha(int slot) => mask >= 0 && slot >= 0 && slot < 16 && ((mask >> slot) & 1) == 1;

        /// <summary>Alignement actuel d'un siege (Alpha / Beta, 0 si pas encore distribue).</summary>
        public static int AlignmentOf(int slot)
        {
            if (mask < 0 || slot < 0) return 0;
            return InitialAlpha(slot) || declared.Contains(slot) || deduced.Contains(slot) ? Alpha : Beta;
        }

        /// <summary>Ce que le joueur a le droit de voir : lui-meme, ses coequipiers s'il est hacker, tout le monde a la fin.</summary>
        public static int KnownAlignment(int slot)
        {
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || mask < 0 || pm == null) return 0;
            if (gameEnded || slot == Me(pm)) return AlignmentOf(slot);
            if (pm.IsHacker && pm.GameSession.KnownHackers != null && pm.GameSession.KnownHackers.Contains(slot)) return AlignmentOf(slot);
            return 0;
        }

        private static IEnumerable<Guy> InNumberOrder(PlayManager pm)
        {
            int n = pm.GuysList.Count, first = pm.GameSession.FirstPlayer;
            return pm.GuysList.Where(g => g != null).OrderBy(g => n > 0 ? ((g.Slot - first) % n + n) % n : g.Slot);
        }

        // ------------------------------------------------------------------ deroulement

        public static void OnGameStart()
        {
            var pm = PlayManager.Instance;
            if (!Applies(pm)) { active = false; return; }
            if (!CountOk(pm))
            {
                active = false;
                Plugin.Instance.StartCoroutine(WrongCount(pm));
                return;
            }
            string key = PayloadGame.KeyOf(pm);
            ResetUi();
            if (active && key == gameKey)
            {
                // Reconnexion a la meme partie : on garde ce qui a ete echange, sans rien renvoyer.
                shownIntro = true;
                return;
            }
            active = true;
            gameKey = key;
            mask = distributor = ackedMask = -1;
            declared.Clear();
            deduced.Clear();
            gameEnded = false;
            shownIntro = false;
            StartExchange(pm);
            if (SandboxBridge.AlphasSelected) Plugin.Instance.StartCoroutine(SandboxBridge.PlayAlphasBots(pm));
            Plugin.Log.LogInfo("Alphas: Alphas game, starting the exchange.");
        }

        private static IEnumerator WrongCount(PlayManager pm)
        {
            yield return new WaitForSeconds(1.5f);
            if (PlayManager.Instance != pm || Me(pm) != pm.GameSession.FirstPlayer) yield break;
            yield return ChatOut.Send(Prefix + "Alphas needs " + MinPlayers + " to " + MaxPlayers + " players. This is a regular DEFAULT game.");
        }

        private static void StartExchange(PlayManager pm)
        {
            acked.Clear();
            lastStart = Time.time;
            if (routine != null) Plugin.Instance.StopCoroutine(routine);
            routine = Plugin.Instance.StartCoroutine(Run(pm));
        }

        private static bool Alive(PlayManager pm) => active && pm != null && PlayManager.Instance == pm;

        private static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        private static IEnumerator Run(PlayManager pm)
        {
            float t0 = Time.time;
            int me = Me(pm);
            if (me < 0) yield break;
            // deja distribue par quelqu'un d'autre (relance) : on attend son message, et on confirmera
            if (mask >= 0 && distributor != me) { routine = null; yield break; }
            if (mask < 0)
            {
                // Le joueur 1 distribue. S'il n'a pas le mod, le suivant qui l'a prend le relais (3,5 s par rang).
                int rank = InNumberOrder(pm).Select(g => g.Slot).ToList().IndexOf(me);
                float myTurn = rank <= 0 ? Rand(0.3f, 0.6f) : 3.5f * rank;
                while (mask < 0 && Time.time < t0 + myTurn) { if (!Alive(pm)) yield break; yield return null; }
                if (mask >= 0) { routine = null; yield break; }
                mask = Draw(pm);
                distributor = me;
                Plugin.Log.LogInfo($"Alphas: you hand out the alignments (rank {rank}).");
            }
            yield return ChatOut.Send(codec.Encode((byte)Kind.Assign, (byte)(mask & 0xFF), (byte)((mask >> 8) & 0xFF)));
            RefreshUi(pm);

            // les autres confirment ; au plus 4 secondes
            float until = Time.time + 4f;
            while (Time.time < until && !AllAcked(pm)) { if (!Alive(pm)) yield break; yield return null; }
            yield return new WaitForSeconds(0.4f);
            if (!Alive(pm)) yield break;
            yield return ChatOut.Send(ReadyText());
            routine = null;
        }

        /// <summary>Tirage : on melange les sieges, puis les Alphas surs, les Betas surs, et pile ou face pour le reste.</summary>
        private static int Draw(PlayManager pm)
        {
            var slots = pm.GuysList.Where(g => g != null).Select(g => g.Slot).OrderBy(_ => rng.Next()).ToList();
            var c = Composition(slots.Count) ?? new[] { slots.Count / 2, slots.Count / 2, slots.Count % 2 };
            int m = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                bool alpha = i < c[0] || (i >= c[0] + c[1] && rng.Next(2) == 0);
                if (alpha) m |= 1 << slots[i];
            }
            return m;
        }

        private static bool AllAcked(PlayManager pm) =>
            mask >= 0 && pm.GuysList.Where(g => g != null).All(g => g.Slot == distributor || acked.Contains(g.Slot));

        /// <summary>Annonce en clair de celui qui a distribue (140 caracteres au plus).</summary>
        public static string ReadyText()
        {
            var pm = PlayManager.Instance;
            if (pm == null || mask < 0) return Prefix + "Alphas mode is not ready: nobody handed out the alignments. Type " + RetryCommand + " to retry.";
            var missing = InNumberOrder(pm).Where(g => g.Slot != distributor && !acked.Contains(g.Slot)).Select(g => g.Username).ToList();
            if (missing.Count == 0) return Prefix + "Alphas mode is ready: " + CompositionText(pm.GuysList.Count, false) + ".";
            return ChatOut.Fit(Prefix + "Alphas mode is not ready. No answer from ", "", missing, " (no More Gamemodes mod?). Type " + RetryCommand + " to retry.");
        }

        /// <summary>"!alphas" (ou "/alphas") : relance la distribution. Sans effet si elle a reussi.</summary>
        private static void Retry()
        {
            var pm = PlayManager.Instance;
            if (!DefaultCustom(pm) || !CountOk(pm) || (active && AllAcked(pm)) || Time.time - lastStart < 8f) return;
            if (!active)
            {
                // ce joueur avait rate l'annonce du lobby : il rejoint la distribution
                active = true;
                gameKey = PayloadGame.KeyOf(pm);
                mask = distributor = ackedMask = -1;
            }
            ackedMask = -1;
            Plugin.Log.LogInfo("Alphas: retrying the distribution.");
            StartExchange(pm);
        }

        // ------------------------------------------------------------------ reception

        public static void OnChat(ReceiveChatPacket packet)
        {
            if (packet?.Message == null) return;
            if (packet.Message.Trim().Equals(RetryCommand, System.StringComparison.OrdinalIgnoreCase))
            {
                Retry();
                return;
            }
            if (!active || !codec.Decode(packet.Message, out byte k, out byte d0, out byte d1)) return;
            var pm = PlayManager.Instance;
            int data = d0 | (d1 << 8);
            switch ((Kind)k)
            {
                case Kind.Assign:
                    if (mask >= 0 && distributor != packet.Slot && distributor >= 0) return; // une distribution a deja eu lieu
                    mask = data;
                    distributor = packet.Slot;
                    if (pm != null && packet.Slot != Me(pm) && ackedMask != mask)
                    {
                        ackedMask = mask;
                        Plugin.Instance.StartCoroutine(AckLater(pm, mask));
                    }
                    RefreshUi(pm);
                    break;
                case Kind.Ack:
                    if (data == mask) acked.Add(packet.Slot);
                    break;
                case Kind.Converted:
                    declared.Add(packet.Slot);
                    RefreshUi(pm);
                    break;
            }
        }

        private static IEnumerator AckLater(PlayManager pm, int m)
        {
            yield return new WaitForSeconds(Rand(0.2f, 0.8f));
            if (!Alive(pm) || mask != m) yield break;
            yield return ChatOut.Send(codec.Encode((byte)Kind.Ack, (byte)(m & 0xFF), (byte)((m >> 8) & 0xFF)));
        }

        /// <summary>Message code d'un bot de la partie de test (mod QualityOfLife).</summary>
        public static string EncodeFor(Kind kind, int data) => codec.Encode((byte)kind, (byte)(data & 0xFF), (byte)((data >> 8) & 0xFF));

        public static int Mask => mask;

        // ------------------------------------------------------------------ mission : boutons interdits

        /// <summary>
        /// Apres que le jeu a prepare les boutons d'un hacker : on bloque celui que son alignement interdit
        /// (croix noire, infobulle). Rien en dehors d'une partie Alphas.
        /// </summary>
        public static void OnHackerPanel(MissionPhasePanel panel)
        {
            ClearBlocks(panel);
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || panel == null || pm == null || !pm.IsHacker) return;
            int me = Me(pm);
            int align = AlignmentOf(me);
            if (align == Alpha)
                Block(panel.btnSecure, "You are " + AlphaArt.Word(true) + ": Alpha hackers must hack every node they are on.");
            else if (align == Beta && pm.missionsSucceeded < BetaMayHackAt)
                Block(panel.btnHack, "You are " + AlphaArt.Word(false) + ": Beta hackers must secure. Once " + BetaMayHackAt
                    + " nodes are secured you may hack, and you become " + AlphaArt.Word(true) + " for the rest of the game.");
            else if (align == Beta)
                Tip(panel.btnHack, "2 nodes are secured: you may hack, but you become " + AlphaArt.Word(true) + " for the rest of the game.");
        }

        private static readonly List<TooltipTrigger> addedTips = new List<TooltipTrigger>();

        public static void ClearBlocks(MissionPhasePanel panel)
        {
            if (panel == null) return;
            foreach (var b in new[] { panel.btnSecure, panel.btnHack })
            {
                if (b == null) continue;
                var t = b.transform.Find("MgBlock");
                if (t != null) t.gameObject.SetActive(false);
            }
            foreach (var tt in addedTips) if (tt != null) Object.Destroy(tt);
            addedTips.Clear();
        }

        private static void Block(ButtonFill button, string why)
        {
            if (button == null) return;
            button.interactable = false;
            var img = Overlay(button, "MgBlock", AlphaArt.Cross(), Color.white);
            img.preserveAspect = true;
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0.06f, 0.06f);
            rt.anchorMax = new Vector2(0.94f, 0.94f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            SetTip(img.gameObject, why);
        }

        /// <summary>Infobulle sur l'image du bouton, qui reste cliquable (retiree a la mission suivante).</summary>
        private static void Tip(ButtonFill button, string text)
        {
            var target = button != null && button.imageButton != null ? button.imageButton.gameObject : null;
            if (target == null || target.GetComponent<TooltipTrigger>() != null) return;
            var tt = target.AddComponent<TooltipTrigger>();
            tt.tooltipString = text;
            addedTips.Add(tt);
        }

        private static Image Overlay(ButtonFill button, string name, Sprite sprite, Color color)
        {
            var t = button.transform.Find(name);
            Image img;
            if (t == null)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(button.transform, false);
                img = go.GetComponent<Image>();
            }
            else img = t.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = true;
            img.transform.SetAsLastSibling();
            img.gameObject.SetActive(true);
            return img;
        }

        private static void SetTip(GameObject go, string text)
        {
            var tt = go.GetComponent<TooltipTrigger>() ?? go.AddComponent<TooltipTrigger>();
            tt.tooltipString = text;
        }

        /// <summary>Le joueur hacke : s'il etait Beta, il devient Alpha pour le reste de la partie.</summary>
        public static void OnLocalHack()
        {
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || pm == null || !pm.IsHacker) return;
            int me = Me(pm);
            if (AlignmentOf(me) != Beta) return;
            declared.Add(me);
            ChatOut.System(Prefix + "You hacked as a " + AlphaArt.Word(false) + ": you are now " + AlphaArt.Word(true) + " for the rest of the game.");
            RefreshUi(pm);
        }

        // ------------------------------------------------------------------ deduction des Beta devenus Alpha

        /// <summary>
        /// Noeud par noeud : un hacker Alpha hacke forcement, donc les hacks en trop viennent de hackers Beta. Si tous les
        /// Beta de l'equipe ont du hacker, ils sont devenus Alpha. On ne regarde que les hackers connus (les siens
        /// pendant la partie, tous a la fin).
        /// </summary>
        private static void Deduce(PlayManager pm, ICollection<int> hackers)
        {
            var hist = pm?.GameSession?.MatchHistory;
            if (hist == null || hackers == null || mask < 0) return;
            deduced.Clear();
            foreach (var node in hist.NodeHistory)
            {
                if (node.State != Mindnight.NodeState.Secured && node.State != Mindnight.NodeState.Hacked) continue;
                var team = node.LastCompleteProposal?.ProposedPlayers;
                if (team == null) continue;
                var hs = team.Where(g => g != null && hackers.Contains(g.Slot)).Select(g => g.Slot).ToList();
                var alphas = hs.Where(s => InitialAlpha(s) || deduced.Contains(s)).ToList();
                var betas = hs.Except(alphas).ToList();
                int extra = node.NumHacks - alphas.Count;
                if (extra <= 0 || betas.Count == 0) continue;
                if (extra >= betas.Count) foreach (int s in betas) deduced.Add(s);
                else
                {
                    var told = betas.Where(declared.Contains).ToList();
                    if (told.Count == extra) foreach (int s in told) deduced.Add(s);
                }
            }
        }

        // ------------------------------------------------------------------ interface

        private static void ResetUi()
        {
            icons.Clear();
            roleTexts.Clear();
            compositionLine = null;
            introPanelDone = null;
        }

        public static void Tick()
        {
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || pm == null || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.25f;
            if (!gameEnded && pm.IsHacker && Time.unscaledTime >= nextDeduce)
            {
                nextDeduce = Time.unscaledTime + 1f;
                Deduce(pm, pm.GameSession.KnownHackers);
            }
            RefreshUi(pm);
        }

        public static void RefreshUi(PlayManager pm)
        {
            if (!IsAlphasGame || pm == null) return;
            foreach (var g in pm.GuysList) if (g != null) UpdateIcon(g, KnownAlignment(g.Slot));
            UpdatePlayerInfo(pm);
            UpdateCompositionLine(pm);
            if (!shownIntro && mask >= 0 && !gameEnded)
            {
                shownIntro = true;
                ShowIntro(pm);
            }
        }

        private const float IconSize = 56f;      // 4 pixels ecran par pixel de la lettre (beta : 14 de haut)
        private const float IconSideOffset = 70f; // du centre du personnage au centre de la lettre

        /// <summary>
        /// Grande lettre grecque a cote du personnage, a mi-hauteur, du cote interieur de l'ecran (le marteau de
        /// QualityOfLife est du cote exterieur). Placee dans le repere de l'icone de vote du jeu, qui suit le personnage.
        /// </summary>
        private static void UpdateIcon(Guy g, int align)
        {
            if (g.VoteImage == null) return;
            if (!icons.TryGetValue(g.Slot, out var img) || img == null)
            {
                if (align == 0) return;
                var vote = g.VoteImage.rectTransform;
                var go = new GameObject("MgAlign", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(vote.parent, false);
                img = go.GetComponent<Image>();
                img.raycastTarget = true; // pour l'infobulle
                img.preserveAspect = true;
                go.AddComponent<TooltipTrigger>();
                var rt = img.rectTransform;
                rt.anchorMin = vote.anchorMin;
                rt.anchorMax = vote.anchorMax;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(IconSize, IconSize);
                rt.anchoredPosition = vote.anchoredPosition;
                icons[g.Slot] = img;
            }
            bool show = align != 0;
            if (img.gameObject.activeSelf != show) img.gameObject.SetActive(show);
            if (!show) return;
            img.sprite = AlphaArt.Symbol(align == Alpha);
            var tip = img.GetComponent<TooltipTrigger>();
            if (tip != null) tip.tooltipString = IconTip(g, align == Alpha);
            PlaceBesideBody(g, img.rectTransform);
        }

        /// <summary>Infobulle de la lettre grecque : son alignement et ce qu'il impose.</summary>
        private static string IconTip(Guy g, bool alpha)
        {
            var pm = PlayManager.Instance;
            string word = AlphaArt.Word(alpha);
            string rule = alpha ? "Alpha hackers must hack every node they are on."
                : "Beta hackers must secure. Once 2 nodes are secured, a Beta may hack, and becomes Alpha for the rest of the game.";
            bool turned = alpha && !InitialAlpha(g.Slot);
            if (gameEnded)
                return g.Username + " was " + word + (turned ? " (turned Alpha by hacking during the game)." : ".");
            if (pm != null && g.Slot == Me(pm))
                return "You are " + word + (turned ? " (you hacked as a Beta)" : "") + ". "
                    + (pm.IsHacker ? rule : "As an agent you always secure: alignments only bind hackers. " + rule);
            return "Your hacker teammate " + g.Username + " is " + word + (turned ? " (turned Alpha by hacking)" : "") + ". " + rule;
        }

        private static void PlaceBesideBody(Guy g, RectTransform rt)
        {
            var body = Body(g);
            var parent = rt.parent as RectTransform;
            if (body == null || parent == null) return;
            Vector3 center = parent.InverseTransformPoint(body.TransformPoint(body.rect.center));
            // cote interieur : vers le milieu de la table (moyenne des positions des joueurs)
            var pm = PlayManager.Instance;
            float mid = 0f;
            int n = 0;
            if (pm != null) foreach (var o in pm.GuysList) if (o != null) { mid += o.transform.position.x; n++; }
            mid = n > 0 ? mid / n : 0f;
            float side = g.transform.position.x < mid ? 1f : -1f;
            float flip = parent.lossyScale.x < 0f ? -1f : 1f;
            rt.localPosition = new Vector3(center.x + side * flip * IconSideOffset, center.y, 0f);
            // la lettre ne doit pas etre a l'envers quand le personnage est retourne
            float sx = rt.parent.lossyScale.x < 0f ? -1f : 1f;
            if (!Mathf.Approximately(rt.localScale.x, sx)) rt.localScale = new Vector3(sx, 1f, 1f);
        }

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

        /// <summary>En haut a gauche : "Agent  Alpha" pour soi, et l'alignement des coequipiers hackers.</summary>
        private static void UpdatePlayerInfo(PlayManager pm)
        {
            var panel = pm.ui?.pnlPlayerInfo;
            if (panel?.Items == null || panel.Items.Count == 0) return;
            int me = Me(pm);
            SetRole(panel.Items[0], KnownAlignment(me));
            if (pm.IsHacker && pm.GameSession.KnownHackers != null)
            {
                var mates = pm.GameSession.KnownHackers.Where(s => s != me).ToList();
                for (int i = 0; i < mates.Count && i + 1 < panel.Items.Count; i++) SetRole(panel.Items[i + 1], KnownAlignment(mates[i]));
            }
        }

        private static void SetRole(PlayerInfoItem item, int align)
        {
            if (item == null || item.txtRole == null || align == 0) return;
            if (!roleTexts.TryGetValue(item, out var original)) roleTexts[item] = original = item.txtRole.text;
            string text = original + "  " + AlphaArt.Word(align == Alpha);
            if (item.txtRole.text != text)
            {
                item.txtRole.supportRichText = true;
                item.txtRole.text = text;
            }
        }

        /// <summary>Sous "N HACKERS IN THE GAME" : combien d'Alphas, de Betas et de joueurs tires au hasard.</summary>
        private static void UpdateCompositionLine(PlayManager pm)
        {
            var src = pm.ui?.txtHackersInSystem;
            if (src == null) return;
            if (compositionLine == null)
            {
                compositionLine = Object.Instantiate(src, src.transform.parent, false);
                compositionLine.name = "MgComposition";
                compositionLine.supportRichText = true;
                compositionLine.color = new Color(0.78f, 0.78f, 0.78f, 1f);
                compositionLine.fontSize = Mathf.RoundToInt(src.fontSize * 0.8f);
                var tip = compositionLine.GetComponent<TooltipTrigger>() ?? compositionLine.gameObject.AddComponent<TooltipTrigger>();
                tip.tooltipString = "Alphas mode: every player is Alpha or Beta. Alpha hackers must hack, Beta hackers must secure "
                    + "(a Beta may hack once 2 nodes are secured, and turns Alpha). Hackers know their teammates' alignment.";
            }
            string text = CompositionText(pm.GuysList.Count, true).ToUpperInvariant();
            text = Regex.Replace(text, "<COLOR=#([0-9A-F]{6})>", "<color=#$1>").Replace("</COLOR>", "</color>");
            if (compositionLine.text != text) compositionLine.text = text;
            int idx = src.transform.GetSiblingIndex() + 1;
            if (compositionLine.transform.GetSiblingIndex() != idx) compositionLine.transform.SetSiblingIndex(idx);
            if (compositionLine.gameObject.activeSelf != src.gameObject.activeSelf) compositionLine.gameObject.SetActive(src.gameObject.activeSelf);
        }

        /// <summary>
        /// Panneau d'introduction du role, complete avec l'alignement (et celui des coequipiers pour un hacker), et
        /// reaffiche si le joueur l'avait deja ferme.
        /// </summary>
        private static void ShowIntro(PlayManager pm)
        {
            int me = Me(pm);
            int align = AlignmentOf(me);
            if (align == 0) return;
            bool alpha = align == Alpha;
            // line : message complet dans le chat. shortLine : version courte ajoutee au panneau d'intro (place limitee).
            string line, shortLine;
            if (!pm.IsHacker)
            {
                line = "Your alignment: " + AlphaArt.Word(alpha) + ". As an agent you always secure, but the hackers have one too: "
                    + "Alpha hackers must hack, Beta hackers must secure.";
                shortLine = "Your alignment: " + AlphaArt.Word(alpha) + " (it only binds hackers).";
            }
            else if (alpha)
                line = shortLine = "You are " + AlphaArt.Word(true) + ": hack every node you are on.";
            else
            {
                line = "You are " + AlphaArt.Word(false) + ": you must secure. Once 2 nodes are secured you may hack, "
                    + "and you become " + AlphaArt.Word(true) + " for the rest of the game.";
                shortLine = "You are " + AlphaArt.Word(false) + ": secure. Once 2 nodes are secured you may hack and turn " + AlphaArt.Word(true) + ".";
            }
            if (pm.IsHacker && pm.GameSession.KnownHackers != null)
            {
                var mates = pm.GameSession.KnownHackers.Where(s => s != me).Select(s => pm.GuyArray[s]).Where(g => g != null).ToList();
                if (mates.Count > 0)
                {
                    string list = "\nTeammates: " + string.Join(", ", mates.Select(g => PlainColoredName(g) + " (" + AlphaArt.Word(AlignmentOf(g.Slot) == Alpha) + ")").ToArray()) + ".";
                    line += list;
                    shortLine += list;
                }
            }
            ChatOut.System(Prefix + line);
            line = shortLine;

            var intro = pm.IsHacker ? pm.ui?.pnlIntroBad : pm.ui?.pnlIntroGood;
            if (intro == null || intro.txtMain == null) return;
            if (introPanelDone != intro)
            {
                introPanelDone = intro;
                intro.txtMain.supportRichText = true;
                intro.txtMain.text = intro.txtMain.text.TrimEnd() + "\n\n" + line;
            }
            var area = intro.txtMain.transform.parent as RectTransform;
            if (area != null && area.rect.height < 666f) area.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 666f);
            var other = pm.IsHacker ? pm.ui.pnlIntroGood : pm.ui.pnlIntroBad;
            if (other != null) other.gameObject.SetActive(false);
            intro.gameObject.SetActive(true);
            intro.transform.parent.gameObject.SetActive(true);
        }

        private static string PlainColoredName(Guy g) => PlayerColors.GuyName(g).Replace("<noparse>", "").Replace("</noparse>", "");

        // ------------------------------------------------------------------ fin de partie

        public static void BeforeGameEnd()
        {
            if (!active) return;
            gameEnded = true;
            var pm = PlayManager.Instance;
            foreach (var intro in new[] { pm?.ui?.pnlIntroGood, pm?.ui?.pnlIntroBad })
                if (intro != null && intro.transform.parent.gameObject.activeSelf) intro.transform.parent.gameObject.SetActive(false);
        }

        /// <summary>Fin : tous les alignements sont reveles (lettre grecque sur chaque joueur, et un message local).</summary>
        public static void OnGameEnd(GameEndPacket packet)
        {
            var pm = PlayManager.Instance;
            if (!active || pm == null || mask < 0) return;
            gameEnded = true;
            int me = Me(pm);
            // un Beta devenu Alpha le dit (la partie est finie, plus rien a cacher)
            if (declared.Contains(me) && !InitialAlpha(me))
                Plugin.Instance.StartCoroutine(ChatOut.Send(codec.Encode((byte)Kind.Converted, (byte)me, 0)));
            Deduce(pm, packet?.Hackers ?? new int[0]);
            RefreshUi(pm);
            Plugin.Instance.StartCoroutine(Summary(pm));
        }

        private static IEnumerator Summary(PlayManager pm)
        {
            yield return new WaitForSeconds(1.5f); // laisse arriver les messages "devenu Alpha"
            if (PlayManager.Instance != pm) yield break;
            var guys = InNumberOrder(pm).ToList();
            string Names(bool alpha) => string.Join(", ", guys.Where(g => (AlignmentOf(g.Slot) == Alpha) == alpha).Select(g => PlayerColors.GuyName(g)).ToArray());
            var turned = guys.Where(g => !InitialAlpha(g.Slot) && AlignmentOf(g.Slot) == Alpha).Select(g => PlayerColors.GuyName(g)).ToList();
            string text = Prefix + AlphaArt.Word(true, true) + ": " + Names(true) + ". " + AlphaArt.Word(false, true) + ": " + Names(false) + ".";
            if (turned.Count > 0) text += " Turned Alpha: " + string.Join(", ", turned.ToArray()) + ".";
            ChatOut.System(text);
            RefreshUi(pm);
        }

        public static void OnExit()
        {
            if (routine != null && Plugin.Instance != null) Plugin.Instance.StopCoroutine(routine);
            routine = null;
            ResetUi();
        }
    }

    // ------------------------------------------------------------------ patches propres au mode Alphas

    [HarmonyPatch(typeof(MissionPhasePanel), nameof(MissionPhasePanel.SetHacker))]
    internal static class Patch_AlphasHackerButtons
    {
        private static void Postfix(MissionPhasePanel __instance) => Plugin.Safe("alphas buttons", () => AlphasGame.OnHackerPanel(__instance));
    }

    [HarmonyPatch(typeof(MissionPhasePanel), nameof(MissionPhasePanel.SetAgent))]
    internal static class Patch_AlphasAgentButtons
    {
        private static void Postfix(MissionPhasePanel __instance) => Plugin.Safe("alphas buttons clear", () => AlphasGame.ClearBlocks(__instance));
    }

    [HarmonyPatch(typeof(MissionPhasePanel), nameof(MissionPhasePanel.SetBystander))]
    internal static class Patch_AlphasBystanderButtons
    {
        private static void Postfix(MissionPhasePanel __instance) => Plugin.Safe("alphas buttons clear", () => AlphasGame.ClearBlocks(__instance));
    }

    [HarmonyPatch(typeof(MissionPhase), "SendMissionActionFail")]
    internal static class Patch_AlphasLocalHack
    {
        private static void Prefix() => Plugin.Safe("alphas hack", AlphasGame.OnLocalHack);
    }
}
