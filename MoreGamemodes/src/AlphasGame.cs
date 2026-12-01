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
    ///   1. Chaque mod tire une paire de cles et publie sa cle publique (SecretChannel).
    ///   2. Le joueur numero 1 tire les alignements et envoie a chacun le sien, dans un champ que lui seul peut lire
    ///      (si son mod reste muet, le joueur suivant qui a le mod prend le relais). Il est le seul a tout connaitre.
    ///   3. Chaque mod envoie ensuite son alignement a ses coequipiers hackers connus, champ par champ (les autres champs
    ///      ne disent rien) : ce message sert aussi de "bien recu".
    ///   4. Celui qui a distribue annonce en clair que le mode est pret, ou qui n'a pas repondu.
    /// Le mod bloque le bouton de mission interdit (croix noire). A la fin, chacun revele son alignement de depart.
    /// </summary>
    internal static class AlphasGame
    {
        public const string Prefix = "[ALPHAS] ";
        public const string RetryCommand = "!alphas";
        public const int MinPlayers = 5, MaxPlayers = 7;
        public const int Alpha = 1, Beta = 2;
        /// <summary>Un hacker Beta peut hacker a partir de ce nombre de noeuds securises (il devient Alpha).</summary>
        public const int BetaMayHackAt = 2;

        /// <summary>Message de fin de partie (cle commune : plus rien a cacher) : alignement de depart, devenu Alpha ou non.</summary>
        public enum Kind : byte { Reveal = 1 }
        private static readonly Codec codec = new Codec(Prefix, Secrets.Alphas, (byte)Kind.Reveal);

        /// <summary>Types des messages aux champs chiffres : distribution, puis partage entre coequipiers.</summary>
        public const byte TypeDeal = 2, TypeShare = 3;
        public const float KeyWait = 3f;
        private static readonly SecretChannel channel = new SecretChannel(Prefix, "MINDNIGHT/MoreGamemodes/Alphas/v2");

        private static bool active, gameEnded, shownIntro;
        // Partie pour laquelle le mode a ete lance : l'etat garde apres la fin (pour une reconnexion) ne doit pas
        // s'appliquer a la partie suivante, entre le chargement de sa scene et son debut.
        private static PlayManager startedFor;
        private static string gameKey;
        // Alignements de depart connus de notre mod : le notre, ceux de nos coequipiers, tous a la fin
        private static readonly Dictionary<int, int> initial = new Dictionary<int, int>();
        private static int fullMask = -1;      // celui qui distribue : bit par siege, 1 = Alpha au depart
        private static int distributor = -1;   // siege qui a tire les alignements
        private static bool sharedOnce;        // notre partage aux coequipiers est parti (pas de double reponse)
        private static float assignedAt;
        private static readonly HashSet<int> acked = new HashSet<int>(); // sieges dont le partage est arrive
        private static readonly HashSet<int> declared = new HashSet<int>(); // Beta devenus Alpha (dit par eux, ou nous)
        private static readonly HashSet<int> deduced = new HashSet<int>();  // Beta devenus Alpha (deduit des hacks)
        private static readonly Dictionary<int, int> turnedAt = new Dictionary<int, int>(); // noeud ou un Beta est devenu Alpha

        /// <summary>Marque du 4e octet de la revelation : le 3e est le noeud du passage Alpha (les versions 3.0 y mettent du hasard).</summary>
        private const byte NodeMark = 0xA7;
        private static float lastStart = -100f, nextTick, nextDeduce;
        private static Coroutine routine;
        private static readonly System.Random rng = new System.Random();

        private static readonly Dictionary<int, Image> icons = new Dictionary<int, Image>();
        private static readonly Dictionary<int, Image> formerIcons = new Dictionary<int, Image>(); // beta barre (Beta devenu Alpha)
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

        public static bool IsAlphasGame => On(PlayManager.Instance);

        /// <summary>Mode Alphas lance pour cette partie-la (pas pour une partie precedente).</summary>
        private static bool On(PlayManager pm) => active && pm != null && pm == startedFor;

        /// <summary>Distribution reussie : tout le monde a confirme les alignements recus.</summary>
        public static bool Ready => IsAlphasGame && Assigned(PlayManager.Instance) && AllAcked(PlayManager.Instance);

        private static int Me(PlayManager pm) => pm != null && pm.localGuy != null ? pm.localGuy.Slot : -1;

        private static bool InitialAlpha(int slot) => initial.TryGetValue(slot, out int a) && a == Alpha;

        /// <summary>Notre alignement est arrive.</summary>
        private static bool Assigned(PlayManager pm) => initial.ContainsKey(Me(pm));

        /// <summary>Alignement actuel d'un siege (Alpha / Beta), 0 si notre mod ne le connait pas.</summary>
        public static int AlignmentOf(int slot)
        {
            if (slot < 0 || !initial.ContainsKey(slot)) return 0;
            return InitialAlpha(slot) || declared.Contains(slot) || deduced.Contains(slot) ? Alpha : Beta;
        }

        /// <summary>Ce que le joueur a le droit de voir : lui-meme, ses coequipiers s'il est hacker, tout le monde a la fin.</summary>
        public static int KnownAlignment(int slot)
        {
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || initial.Count == 0 || pm == null) return 0;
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
            if (!SandboxBridge.AlphasSelected && Lobby.LastPublic && HasBots(pm))
            {
                // lobby public complete par des bots : ils ne peuvent pas repondre aux messages codes
                active = false;
                Plugin.Instance.StartCoroutine(Announce(pm, Prefix + "Alphas can't be played with bots (public lobby with fewer than 5 players). This is a regular DEFAULT game."));
                return;
            }
            string key = PayloadGame.KeyOf(pm);
            ResetUi();
            if (active && key == gameKey && !gameEnded)
            {
                // Reconnexion a la meme partie (pas finie) : on garde ce qui a ete echange, sans rien renvoyer.
                startedFor = pm;
                shownIntro = true;
                return;
            }
            Begin(pm, key);
            StartExchange(pm);
            if (SandboxBridge.AlphasSelected) Plugin.Instance.StartCoroutine(SandboxBridge.PlayAlphasBots(pm));
            Plugin.Log.LogInfo("Alphas: Alphas game, starting the exchange.");
        }

        /// <summary>Message du joueur 1, s'il a le mod.</summary>
        private static IEnumerator Announce(PlayManager pm, string text)
        {
            yield return new WaitForSeconds(1.5f);
            if (PlayManager.Instance != pm || Me(pm) != pm.GameSession.FirstPlayer) yield break;
            yield return ChatOut.Send(text);
        }

        private static IEnumerator WrongCount(PlayManager pm)
        {
            yield return new WaitForSeconds(1.5f);
            if (PlayManager.Instance != pm || Me(pm) != pm.GameSession.FirstPlayer) yield break;
            yield return ChatOut.Send(Prefix + "Alphas needs " + MinPlayers + " to " + MaxPlayers + " players. This is a regular DEFAULT game.");
        }

        /// <summary>Nouvelle partie Alphas : on repart de zero (rien de la partie precedente).</summary>
        private static void Begin(PlayManager pm, string key)
        {
            ResetUi();
            active = true;
            startedFor = pm;
            gameKey = key;
            fullMask = distributor = -1;
            initial.Clear();
            sharedOnce = false;
            declared.Clear();
            deduced.Clear();
            turnedAt.Clear();
            gameEnded = false;
            shownIntro = false;
        }

        private static void StartExchange(PlayManager pm)
        {
            acked.Clear();
            sharedOnce = false;
            channel.Reset();
            lastStart = Time.time;
            if (routine != null) Plugin.Instance.StopCoroutine(routine);
            routine = Plugin.Instance.StartCoroutine(Run(pm));
        }

        private static bool Alive(PlayManager pm) => On(pm) && PlayManager.Instance == pm;

        private static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        private static IEnumerator Run(PlayManager pm)
        {
            float t0 = Time.time;
            int me = Me(pm);
            if (me < 0) yield break;
            // 1. chacun publie sa cle (une relance en tire une nouvelle : l'ancienne distribution est renvoyee avec)
            yield return new WaitForSeconds(Rand(0.1f, 0.4f));
            if (!Alive(pm)) yield break;
            yield return ChatOut.Send(channel.KeyMessage());
            while (!pm.GuysList.All(g => channel.HasKey(g.Slot)) && Time.time < t0 + KeyWait) { if (!Alive(pm)) yield break; yield return null; }
            float t1 = Time.time;

            // 2. distribution, deja faite par quelqu'un d'autre (relance) : on attend son message
            if (distributor >= 0 && distributor != me) { routine = null; yield break; }
            if (fullMask < 0)
            {
                // Le joueur 1 distribue. S'il n'a pas le mod, le suivant qui l'a prend le relais (3,5 s par rang).
                int rank = InNumberOrder(pm).Select(g => g.Slot).ToList().IndexOf(me);
                float myTurn = rank <= 0 ? Rand(0.1f, 0.3f) : 3.5f * rank;
                while (distributor < 0 && Time.time < t1 + myTurn) { if (!Alive(pm)) yield break; yield return null; }
                if (distributor >= 0) { routine = null; yield break; }
                fullMask = Draw(pm);
                distributor = me;
                Plugin.Log.LogInfo($"Alphas: you hand out the alignments (rank {rank}).");
            }
            foreach (var g in pm.GuysList) if (g != null) initial[g.Slot] = ((fullMask >> g.Slot) & 1) == 1 ? Alpha : Beta;
            assignedAt = Time.time;
            yield return ChatOut.Send(channel.Vector(TypeDeal, me, Seats(pm), r => (byte)(((fullMask >> r) & 1) == 1 ? Alpha : Beta)));
            RefreshUi(pm);
            // 3. notre propre alignement, pour nos coequipiers
            yield return Share(pm);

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

        /// <summary>
        /// Tout le monde a confirme. Les bots ajoutes par le jeu (lobby de moins de 5 joueurs) n'ont pas de mod : on
        /// n'attend alors que les vrais joueurs du lobby.
        /// </summary>
        private static bool AllAcked(PlayManager pm)
        {
            if (distributor < 0 || pm == null) return false;
            var others = pm.GuysList.Where(g => g != null && g.Slot != distributor).ToList();
            if (others.All(g => acked.Contains(g.Slot))) return true;
            int humans = SandboxBridge.AlphasSelected ? 0 : Lobby.HumanCount;
            if (humans <= 0 || humans >= pm.GuysList.Count) return false;
            return others.Count(g => acked.Contains(g.Slot)) >= humans - 1;
        }

        private static bool HasBots(PlayManager pm) =>
            !SandboxBridge.AlphasSelected && Lobby.HumanCount > 0 && pm != null && Lobby.HumanCount < pm.GuysList.Count;

        /// <summary>Annonce en clair de celui qui a distribue (140 caracteres au plus).</summary>
        public static string ReadyText()
        {
            var pm = PlayManager.Instance;
            if (pm == null || distributor < 0) return Prefix + "Alphas mode is not ready: nobody handed out the alignments. Type " + RetryCommand + " to retry.";
            var missing = InNumberOrder(pm).Where(g => g.Slot != distributor && !acked.Contains(g.Slot)).Select(g => g.Username).ToList();
            if (AllAcked(pm))
                return Prefix + "Alphas mode is ready: " + CompositionText(pm.GuysList.Count, false) + "."
                    + (HasBots(pm) ? " Bots don't follow the alignment rules." : "");
            return ChatOut.Fit(Prefix + "Alphas mode is not ready. No answer from ", "", missing, " (no More Game Modes mod?). Type " + RetryCommand + " to retry.");
        }

        // Partie ou le mod d'un autre joueur a distribue des alignements (pour qui a rate l'annonce du lobby)
        private static PlayManager heardIn;

        /// <summary>Est-ce une partie Alphas ? (lobby en mode Alphas, ou mod d'un autre joueur qui a distribue)</summary>
        public static bool CanRetry
        {
            get
            {
                var pm = PlayManager.Instance;
                if (pm == null || !DefaultCustom(pm)) return false;
                if (!SandboxBridge.AlphasSelected && Lobby.LastPublic && HasBots(pm)) return false; // bots : mode refuse au debut
                return On(pm) || Applies(pm) || heardIn == pm;
            }
        }

        /// <summary>"!alphas" (ou "/alphas") : relance la distribution. Sans effet hors partie Alphas ou si elle a reussi.</summary>
        private static void Retry()
        {
            var pm = PlayManager.Instance;
            if (!CanRetry || !CountOk(pm) || (On(pm) && AllAcked(pm)) || Time.time - lastStart < 8f) return;
            // ce joueur avait rate l'annonce du lobby : il rejoint la distribution
            if (!On(pm)) Begin(pm, PayloadGame.KeyOf(pm));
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
            var pm = PlayManager.Instance;
            if (pm == null || packet.Message == null || !packet.Message.StartsWith(Prefix)) return;
            int me = Me(pm);
            if (codec.Decode(packet.Message, out byte k, out byte d0, out byte d1, out byte d2, out byte d3))
            {
                // fin de partie : chacun revele son alignement de depart (et le noeud ou il est devenu Alpha)
                if (k == (byte)Kind.Reveal && On(pm) && (d0 == Alpha || d0 == Beta))
                {
                    initial[packet.Slot] = d0;
                    if (d1 == 1) declared.Add(packet.Slot);
                    if (d1 == 1 && d3 == NodeMark && d2 >= 1 && d2 <= 5) turnedAt[packet.Slot] = d2;
                    RefreshUi(pm);
                }
                return;
            }
            var got = channel.Read(packet.Slot, me, packet.Message);
            if (got.Type == TypeDeal) heardIn = pm;
            if (!On(pm) || got.Type == 0) return;
            if (got.Type == TypeDeal)
            {
                if (packet.Slot == me) return;
                if (distributor >= 0 && distributor != packet.Slot) return; // une distribution a deja eu lieu
                distributor = packet.Slot;
                if (!got.HasField || (got.Data != Alpha && got.Data != Beta)) return; // notre cle ne lui est pas parvenue
                initial[me] = got.Data;
                assignedAt = Time.time;
                RefreshUi(pm);
                if (!sharedOnce) Plugin.Instance.StartCoroutine(ShareLater(pm));
            }
            else if (got.Type == TypeShare)
            {
                acked.Add(packet.Slot);
                // un coequipier connu nous donne son alignement
                if (got.HasField && IsKnownHacker(pm, packet.Slot) && (got.Data == Alpha || got.Data == Beta))
                {
                    initial[packet.Slot] = got.Data;
                    RefreshUi(pm);
                }
            }
        }

        private static IEnumerator ShareLater(PlayManager pm)
        {
            sharedOnce = true;
            yield return new WaitForSeconds(Rand(0.2f, 0.8f));
            if (!Alive(pm)) yield break;
            yield return Share(pm);
        }

        /// <summary>Notre alignement dans le champ de chaque coequipier hacker connu ; rien dans les autres.</summary>
        private static IEnumerator Share(PlayManager pm)
        {
            sharedOnce = true;
            int me = Me(pm);
            byte mine = (byte)(InitialAlpha(me) ? Alpha : Beta);
            bool hacker = pm.IsHacker;
            yield return ChatOut.Send(channel.Vector(TypeShare, me, Seats(pm), r => hacker && r != me && IsKnownHacker(pm, r) ? mine : (byte)0));
        }

        private static int Seats(PlayManager pm) => pm.GuysList.Count == 0 ? 0 : pm.GuysList.Max(g => g.Slot) + 1;

        /// <summary>Pour les bots de la partie de test : meme canal, chacun avec sa propre paire de cles.</summary>
        internal static SecretChannel Channel => channel;

        /// <summary>Tous les alignements, si c'est notre mod qui a distribue (-1 sinon).</summary>
        internal static int FullMask => fullMask;

        internal static string RevealFor(int alignment, bool converted, int node = 0) =>
            codec.Encode((byte)Kind.Reveal, (byte)alignment, (byte)(converted ? 1 : 0), (byte)node, NodeMark);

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
            {
                Block(panel.btnSecure, "You are " + AlphaArt.Word(true) + ": Alpha hackers must hack every node they are on.");
                return;
            }
            if (align != Beta) return;
            var team = pm.missionPhaseStartPacket?.Players ?? new int[0];
            string a = AlphaArt.Word(true), b = AlphaArt.Word(false);
            switch (BetaMayHack(me, team, pm.missionsSucceeded))
            {
                case BetaChoice.AlphaOnNode:
                    Block(panel.btnHack, "You are " + b + " and an " + a + " teammate is on this node: " + b + " hackers secure when an " + a + " is with them.");
                    break;
                case BetaChoice.TooEarly:
                    Block(panel.btnHack, "You are " + b + ": you can't hack a 2-player node before " + BetaMayHackAt + " nodes are secured.");
                    break;
                case BetaChoice.BigNode:
                    Tip(panel.btnHack, "No " + a + " on this node: you may hack it, and you become " + a + " for the rest of the game."
                        + (team.Count(s => s != me && IsKnownHacker(pm, s) && AlignmentOf(s) == Beta) > 0 ? " Another " + b + " is with you: only one of you should hack." : ""));
                    break;
                case BetaChoice.LateTwoNode:
                    Tip(panel.btnHack, BetaMayHackAt + " nodes are secured: you may hack this 2-player node, and you become " + a + " for the rest of the game.");
                    break;
            }
        }

        private enum BetaChoice { AlphaOnNode, TooEarly, BigNode, LateTwoNode }

        /// <summary>
        /// Regle des Beta (communaute) : un Beta securise toujours si un Alpha de son equipe est sur le noeud. Sinon il
        /// peut hacker un noeud de 3 joueurs ou plus, ou un noeud de 2 joueurs une fois 2 noeuds securises ; il devient
        /// alors Alpha pour le reste de la partie.
        /// </summary>
        private static BetaChoice BetaMayHack(int me, int[] team, int secured)
        {
            var pm = PlayManager.Instance;
            if (team.Any(s => s != me && IsKnownHacker(pm, s) && AlignmentOf(s) == Alpha)) return BetaChoice.AlphaOnNode;
            if (team.Length >= 3) return BetaChoice.BigNode;
            return secured >= BetaMayHackAt ? BetaChoice.LateTwoNode : BetaChoice.TooEarly;
        }

        private static bool IsKnownHacker(PlayManager pm, int slot) =>
            pm != null && pm.GameSession?.KnownHackers != null && pm.GameSession.KnownHackers.Contains(slot);

        /// <summary>Les alignements de tous nos coequipiers connus sont arrives.</summary>
        private static bool TeammatesKnown(PlayManager pm) =>
            pm?.GameSession?.KnownHackers == null || pm.GameSession.KnownHackers.All(s => s == Me(pm) || initial.ContainsKey(s));

        /// <summary>Texte de la regle des Beta, pour les infobulles et l'intro.</summary>
        public const string BetaRule = "Beta hackers secure. A Beta may hack only when no Alpha teammate is on the node: on a node of 3 or more players, "
            + "or on a 2-player node once 2 nodes are secured. Hacking turns them Alpha for the rest of the game.";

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

        /// <summary>Test (commande "turn N" de QualityOfLife) : ce siege devient Alpha, comme s'il avait hacke en Beta.</summary>
        internal static void DebugTurn(int slot)
        {
            if (!IsAlphasGame) return;
            declared.Add(slot);
            if (!turnedAt.ContainsKey(slot)) turnedAt[slot] = PlayManager.Instance != null ? PlayManager.Instance.currentMission : 1;
            RefreshUi(PlayManager.Instance);
        }

        /// <summary>Le joueur hacke : s'il etait Beta, il devient Alpha pour le reste de la partie.</summary>
        public static void OnLocalHack()
        {
            var pm = PlayManager.Instance;
            if (!IsAlphasGame || pm == null || !pm.IsHacker) return;
            int me = Me(pm);
            if (AlignmentOf(me) != Beta) return;
            declared.Add(me);
            if (!turnedAt.ContainsKey(me)) turnedAt[me] = pm.currentMission; // noeud en cours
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
            if (hist == null || hackers == null || initial.Count == 0) return;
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
                var turned = extra >= betas.Count ? betas : betas.Where(declared.Contains).ToList();
                if (extra < betas.Count && turned.Count != extra) continue;
                foreach (int s in turned)
                {
                    deduced.Add(s);
                    if (!turnedAt.ContainsKey(s)) turnedAt[s] = node.NodeNumber; // premier hack en Beta
                }
            }
        }

        // ------------------------------------------------------------------ interface

        /// <summary>
        /// Retire tout ce que le mode a ajoute a l'interface (lettres, ligne de composition, roles modifies), et pas
        /// seulement les references : sinon, dans la meme scene, une nouvelle distribution les afficherait en double.
        /// </summary>
        private static void ResetUi()
        {
            foreach (var img in icons.Values) if (img != null) Object.Destroy(img.gameObject);
            foreach (var img in formerIcons.Values) if (img != null) Object.Destroy(img.gameObject);
            foreach (var kv in roleTexts)
            {
                var txt = kv.Key != null ? kv.Key.txtRole : null;
                if (txt == null) continue;
                txt.text = kv.Value;
                var strike = txt.transform.Find("MgStrike");
                if (strike != null) strike.gameObject.SetActive(false);
            }
            if (compositionLine != null) Object.Destroy(compositionLine.gameObject);
            icons.Clear();
            formerIcons.Clear();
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
            // l'intro attend les alignements des coequipiers (au plus 3 s apres le notre)
            if (!shownIntro && Assigned(pm) && !gameEnded && (!pm.IsHacker || TeammatesKnown(pm) || Time.time > assignedAt + 3f))
            {
                shownIntro = true;
                ShowIntro(pm);
            }
        }

        private const float IconSize = 56f;      // 4 pixels ecran par pixel de la lettre (beta : 14 de haut)
        private const float IconSideOffset = 70f; // du centre du personnage au centre de la lettre
        private const float IconDrop = 40f;       // sous le milieu du personnage, vers ses jambes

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
            float outward = PlaceBesideBody(g, img.rectTransform);
            UpdateTurnLabel(g, img, align == Alpha && !InitialAlpha(g.Slot));

            // Beta devenu Alpha : un beta barre, plus petit, juste apres l'alpha (en s'eloignant du personnage)
            bool turned = align == Alpha && !InitialAlpha(g.Slot);
            formerIcons.TryGetValue(g.Slot, out var former);
            if (turned && former == null)
            {
                var go = new GameObject("MgAlignFormer", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(img.transform.parent, false);
                former = go.GetComponent<Image>();
                former.raycastTarget = true;
                former.preserveAspect = true;
                former.sprite = AlphaArt.StruckBeta();
                go.AddComponent<TooltipTrigger>();
                var frt = former.rectTransform;
                frt.anchorMin = img.rectTransform.anchorMin;
                frt.anchorMax = img.rectTransform.anchorMax;
                frt.pivot = new Vector2(0.5f, 0.5f);
                frt.sizeDelta = new Vector2(FormerSize, FormerSize);
                formerIcons[g.Slot] = former;
            }
            if (former == null) return;
            if (former.gameObject.activeSelf != turned) former.gameObject.SetActive(turned);
            if (!turned) return;
            var ftip = former.GetComponent<TooltipTrigger>();
            if (ftip != null) ftip.tooltipString = img.GetComponent<TooltipTrigger>()?.tooltipString;
            former.rectTransform.localPosition = img.rectTransform.localPosition + new Vector3(outward * (IconSize + FormerSize) / 2f, 0f, 0f);
            former.rectTransform.localScale = img.rectTransform.localScale;
        }

        private const float FormerSize = 40f;

        /// <summary>
        /// Fin de partie, Beta devenu Alpha : "n3" en blanc au-dessus de la lettre, le noeud ou il a hacke. Taille fixe,
        /// celle des pseudos (elle ne suit pas la taille du texte du chat).
        /// </summary>
        private static void UpdateTurnLabel(Guy g, Image img, bool turned)
        {
            var label = img.transform.Find("MgTurnNode")?.GetComponent<TMPro.TextMeshProUGUI>();
            bool show = turned && gameEnded && turnedAt.ContainsKey(g.Slot);
            if (!show)
            {
                if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
                return;
            }
            if (label == null)
            {
                var go = new GameObject("MgTurnNode", typeof(RectTransform));
                go.transform.SetParent(img.transform, false);
                label = go.AddComponent<TMPro.TextMeshProUGUI>();
                if (g.txtUsername != null) label.font = g.txtUsername.font;
                label.fontSize = g.txtUsername != null ? g.txtUsername.fontSize : 27f;
                label.enableAutoSizing = false;
                label.color = Color.white;
                label.alignment = TMPro.TextAlignmentOptions.Bottom;
                label.enableWordWrapping = false;
                label.raycastTarget = false;
                var rt = label.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, 2f);
                rt.sizeDelta = new Vector2(80f, 34f);
            }
            label.text = "n" + turnedAt[g.Slot];
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        }

        /// <summary>Infobulle de la lettre grecque : son alignement et ce qu'il impose.</summary>
        private static string IconTip(Guy g, bool alpha)
        {
            var pm = PlayManager.Instance;
            string word = AlphaArt.Word(alpha);
            string rule = alpha ? "Alpha hackers must hack every node they are on."
                : BetaRule;
            bool turned = alpha && !InitialAlpha(g.Slot);
            if (gameEnded)
                return g.Username + " was " + word + (turned ? " (turned Alpha by hacking during the game)." : ".");
            if (pm != null && g.Slot == Me(pm))
                return "You are " + word + (turned ? " (you hacked as a Beta)" : "") + ". "
                    + (pm.IsHacker ? rule : "As an agent you always secure: alignments only bind hackers. " + rule);
            return "Your hacker teammate " + g.Username + " is " + word + (turned ? " (turned Alpha by hacking)" : "") + ". " + rule;
        }

        /// <summary>Place la lettre ; rend le sens (local) qui s'eloigne du personnage.</summary>
        private static float PlaceBesideBody(Guy g, RectTransform rt)
        {
            var body = Body(g);
            var parent = rt.parent as RectTransform;
            if (body == null || parent == null) return 1f;
            Vector3 center = parent.InverseTransformPoint(body.TransformPoint(body.rect.center));
            // cote interieur : vers le milieu de la table (moyenne des positions des joueurs)
            var pm = PlayManager.Instance;
            float mid = 0f;
            int n = 0;
            if (pm != null) foreach (var o in pm.GuysList) if (o != null) { mid += o.transform.position.x; n++; }
            mid = n > 0 ? mid / n : 0f;
            float side = g.transform.position.x < mid ? 1f : -1f;
            float flip = parent.lossyScale.x < 0f ? -1f : 1f;
            rt.localPosition = new Vector3(center.x + side * flip * IconSideOffset, center.y - IconDrop, 0f);
            // la lettre ne doit pas etre a l'envers quand le personnage est retourne
            float sx = rt.parent.lossyScale.x < 0f ? -1f : 1f;
            if (!Mathf.Approximately(rt.localScale.x, sx)) rt.localScale = new Vector3(sx, 1f, 1f);
            return side * flip;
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
            SetRole(panel.Items[0], me);
            if (pm.IsHacker && pm.GameSession.KnownHackers != null)
            {
                var mates = pm.GameSession.KnownHackers.Where(s => s != me).ToList();
                for (int i = 0; i < mates.Count && i + 1 < panel.Items.Count; i++) SetRole(panel.Items[i + 1], mates[i]);
            }
        }

        /// <summary>"Hacker  Alpha", ou "Hacker  Beta Alpha" avec Beta barre pour un Beta devenu Alpha.</summary>
        private static void SetRole(PlayerInfoItem item, int slot)
        {
            int align = KnownAlignment(slot);
            if (item == null || item.txtRole == null || align == 0) return;
            var txt = item.txtRole;
            if (!roleTexts.TryGetValue(item, out var original)) roleTexts[item] = original = txt.text;
            bool turned = align == Alpha && !InitialAlpha(slot);
            string head = original + "  ";
            string text = head + (turned ? AlphaArt.Word(false) + " " + AlphaArt.Word(true) : AlphaArt.Word(align == Alpha));
            if (txt.text != text)
            {
                txt.supportRichText = true;
                txt.text = text;
            }
            var strike = txt.transform.Find("MgStrike");
            if (!turned)
            {
                if (strike != null) strike.gameObject.SetActive(false);
                return;
            }
            Image line;
            if (strike == null)
            {
                var go = new GameObject("MgStrike", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(txt.transform, false);
                line = go.GetComponent<Image>();
                line.raycastTarget = false;
                line.color = new Color32(0xED, 0x1C, 0x25, 0xFF);
            }
            else line = strike.GetComponent<Image>();
            line.gameObject.SetActive(true);
            // le mot "Beta" commence apres "Hacker  " et finit avant l'espace qui precede "Alpha"
            float x0 = TextWidth(txt, head), x1 = TextWidth(txt, head + AlphaArt.Word(false));
            float y = txt.alignment == TextAnchor.UpperLeft || txt.alignment == TextAnchor.UpperCenter || txt.alignment == TextAnchor.UpperRight ? 1f
                : txt.alignment == TextAnchor.LowerLeft || txt.alignment == TextAnchor.LowerCenter || txt.alignment == TextAnchor.LowerRight ? 0f : 0.5f;
            var rt = line.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, y);
            rt.pivot = new Vector2(0f, 0.5f);
            float lineH = txt.fontSize;
            rt.sizeDelta = new Vector2(Mathf.Max(2f, x1 - x0 + 2f), Mathf.Max(2f, Mathf.Round(txt.fontSize / 8f)));
            rt.anchoredPosition = new Vector2(x0 - 1f, y == 1f ? -lineH / 2f : y == 0f ? lineH / 2f : 0f);
        }

        /// <summary>Largeur d'un texte (balises comprises) dans la police et la taille du composant.</summary>
        private static float TextWidth(Text t, string s)
        {
            var settings = t.GetGenerationSettings(new Vector2(10000f, t.rectTransform.rect.height));
            settings.richText = true;
            return t.cachedTextGeneratorForLayout.GetPreferredWidth(s, settings) / t.pixelsPerUnit;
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
                tip.tooltipString = "Alphas mode: every player is Alpha or Beta. Alpha hackers must hack. " + BetaRule
                    + " Hackers know their teammates' alignment.";
            }
            string text = CompositionText(pm.GuysList.Count, true).ToUpperInvariant();
            text = Regex.Replace(text, "<COLOR=#([0-9A-F]{6})>", "<color=#$1>").Replace("</COLOR>", "</color>");
            if (compositionLine.text != text) compositionLine.text = text;
            int idx = src.transform.GetSiblingIndex() + 1;
            if (compositionLine.transform.GetSiblingIndex() != idx) compositionLine.transform.SetSiblingIndex(idx);
            // toujours visible, meme pour un hacker (le jeu lui cache la ligne des hackers) ; le panneau parent gere le reste
            if (!compositionLine.gameObject.activeSelf) compositionLine.gameObject.SetActive(true);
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
                line = "You are " + AlphaArt.Word(false) + ": you secure. With no " + AlphaArt.Word(true) + " teammate on the node, you may hack "
                    + "a node of 3 or more players, or a 2-player node once 2 nodes are secured, and you become " + AlphaArt.Word(true) + " for the rest of the game.";
                shortLine = "You are " + AlphaArt.Word(false) + ": secure. Without an " + AlphaArt.Word(true) + " on the node, you may hack 3+ nodes "
                    + "(2-player nodes once 2 are secured) and turn " + AlphaArt.Word(true) + ".";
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
            var pm = PlayManager.Instance;
            if (!On(pm)) return;
            gameEnded = true;
            foreach (var intro in new[] { pm?.ui?.pnlIntroGood, pm?.ui?.pnlIntroBad })
                if (intro != null && intro.transform.parent.gameObject.activeSelf) intro.transform.parent.gameObject.SetActive(false);
        }

        /// <summary>Fin : tous les alignements sont reveles (lettre grecque sur chaque joueur).</summary>
        public static void OnGameEnd(GameEndPacket packet)
        {
            var pm = PlayManager.Instance;
            if (!On(pm)) return;
            gameEnded = true;
            int me = Me(pm);
            // chacun revele son alignement de depart, et s'il est devenu Alpha (la partie est finie, plus rien a cacher)
            if (Assigned(pm))
                Plugin.Instance.StartCoroutine(ChatOut.Send(RevealFor(InitialAlpha(me) ? Alpha : Beta, declared.Contains(me) && !InitialAlpha(me),
                    turnedAt.TryGetValue(me, out int at) ? at : 0)));
            if (SandboxBridge.AlphasSelected) Plugin.Instance.StartCoroutine(SandboxBridge.RevealAlphasBots(pm));
            Deduce(pm, packet?.Hackers ?? new int[0]);
            RefreshUi(pm);
            Plugin.Instance.StartCoroutine(LateRefresh(pm));
        }

        /// <summary>Rafraichit les lettres apres les derniers messages "devenu Alpha" de fin de partie.</summary>
        private static IEnumerator LateRefresh(PlayManager pm)
        {
            yield return new WaitForSeconds(1.5f);
            if (PlayManager.Instance == pm) RefreshUi(pm);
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
