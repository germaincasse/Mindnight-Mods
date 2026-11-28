using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Deroulement d'une partie MAINFRAME custom avec le role Payload. Tous les joueurs doivent avoir le mod.
    ///   1. Au debut de la partie, chaque mod tire une paire de cles et publie sa cle publique (SecretChannel).
    ///   2. Chaque mod envoie ensuite un message "[PAYLOAD] xxxx" avec un champ chiffre pour chaque siege, que seul ce
    ///      siege peut lire. L'Admin (il connait les hackers, donc les agents simples) choisit le Payload et lui ecrit
    ///      "je suis l'Admin" ; le leurre (Scriptie a partir de 7 joueurs, Nuker en dessous) ecrit "je suis le leurre"
    ///      a tous ceux qui ne sont pas ses coequipiers connus (il ne sait pas qui est le Payload) ; les autres champs ne
    ///      disent rien. Tous les messages ont la meme forme : on ne voit pas qui a ecrit quoi.
    ///   3. Le joueur numero 1 (premier proposeur) annonce en clair que le mode est pret, ou quels mods n'ont pas repondu.
    /// Le Payload voit en haut a gauche son role (icone verte) puis les deux joueurs en "Admin or Scriptie" (il ne sait
    /// pas qui est qui), comme le jeu affiche les roles connus. A la fin, l'Admin et le Payload disent qui etait le Payload.
    /// Limite connue : le message du leurre va a tout le monde (il ne connait pas le Payload), un mod modifie peut le lire.
    /// </summary>
    internal static class PayloadGame
    {
        public const string Prefix = "[PAYLOAD] ";
        /// <summary>Relance de la distribution (tape tel quel, ou "/payload"). Sans effet si elle a reussi.</summary>
        public const string RetryCommand = "!payload";
        /// <summary>Le Payload voit l'Admin et le Scriptie, ou le Nuker en dessous de 7 joueurs (pas de Scriptie).</summary>
        public const int MinPlayers = 5, ScriptieFrom = 7;

        /// <summary>Messages de fin de partie, plus rien a cacher (cle commune) : qui etait le Payload.</summary>
        public enum Kind : byte { Reveal = 1 }

        /// <summary>Donnee du champ chiffre pour chaque siege.</summary>
        public const byte DataNone = 0, DataAdmin = 1, DataDecoy = 2;
        /// <summary>Type du message aux champs chiffres (le type 1 est l'annonce de cle).</summary>
        public const byte TypeRoles = 2;

        public static MatchType LastMatchType = MatchType.Custom;

        // Attente des cles des autres, puis limite pour l'annonce du joueur 1 (secondes apres le debut)
        public const float KeyWait = 3f, AnnounceBy = 6f;

        private static readonly SecretChannel channel = new SecretChannel(Prefix, "MINDNIGHT/MoreGamemodes/Payload/v2");

        private static bool active;
        // Partie pour laquelle le mode a ete lance : l'etat garde apres la fin (pour une reconnexion) ne doit pas
        // s'appliquer a la partie suivante, entre le chargement de sa scene et son debut.
        private static PlayManager startedFor;
        private static string gameKey;
        // Ce que notre mod sait : l'Admin et le leurre (si on est le Payload), le Payload (si on est l'Admin ou le Payload)
        private static int adminSlot = -1, decoySlot = -1, payloadSlot = -1;
        private static bool uiShown, gameEnded, revealed;
        private static int chosenPayload = -1;   // choix de l'Admin, garde si on relance la distribution
        private static readonly HashSet<int> heardFrom = new HashSet<int>(); // joueurs dont le mod a envoye ses champs
        private static float lastStart = -100f;
        private static Coroutine routine;
        private static readonly System.Random rng = new System.Random();

        /// <summary>Partie custom en mode MAINFRAME.</summary>
        private static bool MainframeCustom(PlayManager pm) =>
            pm != null && pm.GameSession?.Options != null && pm.GameSession.Options.GameMode == GameMode.Mainframe
            && LastMatchType == MatchType.Custom;

        /// <summary>Lobby en mode "Payload" (choisi par l'hote), ou partie de test de QualityOfLife en mode PAYLOAD.</summary>
        private static bool Applies(PlayManager pm) => MainframeCustom(pm) && (Lobby.Current == Lobby.Mode.Payload || SandboxBridge.PayloadSelected);

        private static bool EnoughPlayers(PlayManager pm) => pm.GuysList.Count >= MinPlayers;

        /// <summary>Le leurre que voit le Payload : Scriptie a partir de 7 joueurs, Nuker en dessous.</summary>
        public static GuyRole DecoyRole(int players) => players >= ScriptieFrom ? GuyRole.Scriptie : GuyRole.Nuker;

        private static string DecoyName(PlayManager pm) => DecoyRole(pm.GuysList.Count) == GuyRole.Scriptie ? "Scriptie" : "Nuker";

        private static int Seats(PlayManager pm) => pm.GuysList.Count == 0 ? 0 : pm.GuysList.Max(g => g.Slot) + 1;

        /// <summary>Le mod de chaque joueur a envoye ses champs (alors le Payload a forcement recu les siens).</summary>
        private static bool AllHeard(PlayManager pm) => pm != null && pm.GuysList.All(g => heardFrom.Contains(g.Slot));

        /// <summary>Distribution reussie : chaque mod a envoye ses champs chiffres.</summary>
        public static bool Ready => On(PlayManager.Instance) && AllHeard(PlayManager.Instance);

        /// <summary>Siege du Payload, s'il est connu de ce mod (Admin, Payload, ou fin de partie) ; -1 sinon.</summary>
        public static int PayloadSlot => payloadSlot;

        /// <summary>Partie Payload en cours (pour PayloadApi).</summary>
        public static bool IsPayloadGame => On(PlayManager.Instance);

        /// <summary>Mode Payload lance pour cette partie-la (pas pour une partie precedente).</summary>
        private static bool On(PlayManager pm) => active && pm != null && pm == startedFor;

        internal static string KeyOf(PlayManager pm) =>
            pm.GameSession.Map + "|" + string.Join("|", pm.GuysList.OrderBy(g => g.Slot).Select(g => g.Slot + ":" + g.Username).ToArray());

        // ------------------------------------------------------------------ deroulement

        public static void OnGameStart()
        {
            var pm = PlayManager.Instance;
            if (!Applies(pm)) { active = false; return; }
            if (!EnoughPlayers(pm))
            {
                // pas de Scriptie en dessous de 7 joueurs : partie MAINFRAME normale, le joueur 1 le dit
                active = false;
                Plugin.Instance.StartCoroutine(TooFewPlayers(pm));
                return;
            }
            string key = KeyOf(pm);
            uiShown = false;
            if (active && key == gameKey && !gameEnded)
            {
                // Reconnexion a la meme partie (pas finie) : on garde ce qui a deja ete echange, sans rien renvoyer.
                startedFor = pm;
                ShowUi();
                return;
            }
            Begin(pm, key);
            StartExchange(pm);
            if (SandboxBridge.PayloadSelected) Plugin.Instance.StartCoroutine(SandboxBridge.PlayBots(pm));
            Plugin.Log.LogInfo("Payload: Payload game, starting the exchange.");
        }

        private static IEnumerator TooFewPlayers(PlayManager pm)
        {
            yield return new WaitForSeconds(1.5f);
            if (PlayManager.Instance != pm || pm.localGuy == null || pm.localGuy.Slot != pm.GameSession.FirstPlayer) yield break;
            yield return ChatOut.Send(Prefix + "Payload needs at least " + MinPlayers + " players. This is a regular MAINFRAME game.");
        }

        /// <summary>Nouvelle partie Payload : on repart de zero (rien de la partie precedente).</summary>
        private static void Begin(PlayManager pm, string key)
        {
            active = true;
            startedFor = pm;
            gameKey = key;
            chosenPayload = -1;
            gameEnded = false;
            revealed = false;
            uiShown = false;
        }

        private static void StartExchange(PlayManager pm)
        {
            adminSlot = decoySlot = payloadSlot = -1;
            heardFrom.Clear();
            channel.Reset();
            lastStart = Time.time;
            if (routine != null) Plugin.Instance.StopCoroutine(routine);
            routine = Plugin.Instance.StartCoroutine(Run(pm));
        }

        // Partie ou le mod d'un autre joueur a parle (pour qui a rate l'annonce du lobby)
        private static PlayManager heardIn;

        /// <summary>Est-ce une partie Payload ? (lobby en mode Payload, ou mod d'un autre joueur qui distribue)</summary>
        public static bool CanRetry
        {
            get
            {
                var pm = PlayManager.Instance;
                return pm != null && MainframeCustom(pm) && (On(pm) || Applies(pm) || heardIn == pm);
            }
        }

        /// <summary>
        /// "!payload" (ou "/payload") : chaque mod relance la distribution. Aucun effet hors partie Payload, ni si elle a
        /// deja reussi, pour qu'on ne puisse pas perturber une partie en cours.
        /// </summary>
        private static void Retry()
        {
            var pm = PlayManager.Instance;
            if (!CanRetry || !EnoughPlayers(pm) || (On(pm) && AllHeard(pm)) || Time.time - lastStart < 8f) return;
            // ce joueur avait rate l'annonce du lobby : il rejoint la distribution
            if (!On(pm)) Begin(pm, KeyOf(pm));
            Plugin.Log.LogInfo("Payload: retrying the distribution.");
            StartExchange(pm);
        }

        private static IEnumerator Run(PlayManager pm)
        {
            float t0 = Time.time;
            int me = pm.localGuy != null ? pm.localGuy.Slot : -1;

            // 1. chacun publie sa cle, dans le desordre (tout de suite)
            yield return new WaitForSeconds(Rand(0.1f, 0.4f));
            if (!Alive(pm)) yield break;
            yield return ChatOut.Send(channel.KeyMessage());

            // 2. une fois les cles de tous recues (au plus 3 s) : un champ chiffre pour chaque siege
            while (!pm.GuysList.All(g => channel.HasKey(g.Slot)) && Time.time < t0 + KeyWait) { if (!Alive(pm)) yield break; yield return null; }
            yield return new WaitForSeconds(Rand(0.05f, 0.3f));
            if (!Alive(pm) || me < 0) yield break;
            var role = pm.GameSession.LocalGuyRole;
            var hackers = new HashSet<int>(pm.GameSession.KnownHackers ?? new int[0]);
            System.Func<int, byte> data = r => DataNone;
            if (role == GuyRole.Admin)
            {
                var agents = pm.GuysList.Select(g => g.Slot).Where(s => s != me && !hackers.Contains(s)).ToList();
                if (chosenPayload < 0 && agents.Count > 0) chosenPayload = agents[rng.Next(agents.Count)];
                adminSlot = me;
                payloadSlot = chosenPayload;
                data = r => r == chosenPayload ? DataAdmin : DataNone;
            }
            else if (role == DecoyRole(pm.GuysList.Count))
            {
                // le leurre ne sait pas qui est le Payload : il ecrit a tous ceux qui ne sont pas ses coequipiers connus
                decoySlot = me;
                data = r => hackers.Contains(r) ? DataNone : DataDecoy;
            }
            yield return ChatOut.Send(channel.Vector(TypeRoles, me, Seats(pm), data));

            // 3. le joueur numero 1 (premier proposeur) annonce le resultat
            while (!AllHeard(pm) && Time.time < t0 + AnnounceBy) { if (!Alive(pm)) yield break; yield return null; }
            yield return new WaitForSeconds(0.3f);
            if (!Alive(pm)) yield break;
            if (me == pm.GameSession.FirstPlayer) yield return ChatOut.Send(ReadyText());
            routine = null;
        }

        /// <summary>
        /// Annonce en clair du joueur numero 1 (le chat du jeu limite les messages a 140 caracteres). Un joueur dont le
        /// mod n'a envoye aucun message n'a pas le mod Payload : on le nomme.
        /// </summary>
        public static string ReadyText()
        {
            var pm = PlayManager.Instance;
            var missing = pm == null ? new List<string>()
                : pm.GuysList.Where(g => !heardFrom.Contains(g.Slot)).OrderBy(g => g.Slot).Select(g => g.Username).ToList();
            if (missing.Count == 0) return Prefix + "Payload mode is ready.";
            return ChatOut.Fit(Prefix + "The Payload role may not be handed out. No answer from ", "", missing, " (no More Game Modes mod?). Type " + RetryCommand + " to retry.");
        }

        private static bool Alive(PlayManager pm) => On(pm) && PlayManager.Instance == pm;

        private static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);


        // ------------------------------------------------------------------ reception

        public static void OnChat(ReceiveChatPacket packet)
        {
            if (packet?.Message == null) return;
            if (packet.Message.Trim().Equals(RetryCommand, StringComparison.OrdinalIgnoreCase))
            {
                Retry();
                return;
            }
            var pm = PlayManager.Instance;
            if (pm == null || !packet.Message.StartsWith(Prefix)) return;
            if (codec.Decode(packet.Message, out byte k, out byte d0, out _))
            {
                if (k == (byte)Kind.Reveal && On(pm)) OnReveal(pm, d0);
                return;
            }
            var got = channel.Read(packet.Slot, pm.localGuy != null ? pm.localGuy.Slot : -1, packet.Message);
            if (got.Type == 0) return;
            heardIn = pm;
            if (!On(pm) || got.Type != TypeRoles) return;
            heardFrom.Add(packet.Slot);
            if (!got.HasField) return;
            int me = pm.localGuy.Slot;
            if (got.Data == DataAdmin)
            {
                // l'Admin nous a choisis : on est le Payload
                adminSlot = packet.Slot;
                payloadSlot = me;
            }
            else if (got.Data == DataDecoy) decoySlot = packet.Slot; // ne sert que si on est le Payload
            ShowUi();
        }

        /// <summary>Fin de partie : l'Admin ou le Payload dit qui etait le Payload ; son icone apparait.</summary>
        private static void OnReveal(PlayManager pm, int slot)
        {
            if (slot >= pm.GuyArray.Length) return;
            payloadSlot = slot;
            var g = Guy(pm, slot);
            if (gameEnded && g != null && g.teamLogo != null && g.teamLogo.gameObject.activeInHierarchy) g.teamLogo.sprite = Icons.Payload();
        }

        /// <summary>Debut de la fin de partie (avant que le jeu n'affiche les roles) : on ferme aussi l'intro si elle est ouverte.</summary>
        public static void BeforeGameEnd()
        {
            var pm = PlayManager.Instance;
            if (!On(pm)) return;
            gameEnded = true;
            var intro = pm.ui?.pnlIntroGood;
            if (intro != null && intro.transform.parent.gameObject.activeSelf) intro.transform.parent.gameObject.SetActive(false);
        }

        /// <summary>Nom colore pour un texte Unity classique (les noms du jeu contiennent des balises propres a TextMeshPro).</summary>
        private static string PlainColoredName(Guy g) => PlayerColors.GuyName(g).Replace("<noparse>", "").Replace("</noparse>", "");

        /// <summary>Ecran de fin : le Payload a son icone a la place de celle des agents.</summary>
        public static void OnTeamLogo(Guy g, GuyRole role, bool show)
        {
            if (!IsPayloadGame || !gameEnded || !show || role != GuyRole.Agent || g == null || g.Slot != payloadSlot || g.teamLogo == null) return;
            g.teamLogo.sprite = Icons.Payload();
        }

        /// <summary>
        /// Fin de partie : l'Admin et le Payload disent qui etait le Payload (les autres ne le savaient pas), son icone
        /// remplace alors celle des agents.
        /// </summary>
        public static void OnGameEnd()
        {
            var pm = PlayManager.Instance;
            if (On(pm) && SandboxBridge.PayloadSelected) SandboxBridge.RevealPayloadBots();
            if (!On(pm) || revealed || pm.localGuy == null || payloadSlot < 0) return;
            int me = pm.localGuy.Slot;
            if (me != payloadSlot && me != adminSlot) return;
            revealed = true;
            Plugin.Instance.StartCoroutine(ChatOut.Send(codec.Encode((byte)Kind.Reveal, (byte)payloadSlot, 0)));
        }

        public static void OnExit()
        {
            if (routine != null && Plugin.Instance != null) Plugin.Instance.StopCoroutine(routine);
            routine = null;
            uiShown = false;
        }

        private static Guy Guy(PlayManager pm, int slot) => slot >= 0 && slot < pm.GuyArray.Length ? pm.GuyArray[slot] : null;

        private static string Name(PlayManager pm, int slot)
        {
            var g = Guy(pm, slot);
            return g != null ? PlayerColors.GuyName(g) : "?";
        }

        // ------------------------------------------------------------------ interface du Payload

        /// <summary>
        /// En haut a gauche, comme les roles connus du jeu : notre ligne devient "Payload" (icone verte), puis les deux
        /// joueurs en "Admin or Scriptie", dans l'ordre des sieges : le Payload ne doit pas savoir qui est qui.
        /// </summary>
        private static void ShowUi()
        {
            var pm = PlayManager.Instance;
            if (uiShown || gameEnded || pm == null || pm.localGuy == null || payloadSlot != pm.localGuy.Slot) return;
            if (adminSlot < 0 || decoySlot < 0) return;
            var panel = pm.ui?.pnlPlayerInfo;
            if (panel == null || panel.Items == null || panel.Items.Count == 0) return;
            uiShown = true;

            var self = panel.Items[0];
            self.imgIcon.sprite = Icons.Payload();
            self.txtRole.text = "Payload";
            var tip = self.GetComponent<TooltipTrigger>();
            string decoy = DecoyName(pm), pair = "Admin or " + decoy;
            if (tip != null) tip.tooltipString = "You are the Payload: an agent who knows two names. One is the Admin, the other is the " + decoy + ".";

            var prefab = panel.PlayerInfoPanelPrefab;
            bool scriptie = DecoyRole(pm.GuysList.Count) == GuyRole.Scriptie;
            var icon = Icons.AdminOr(prefab != null ? prefab.AdminSprite : null, prefab == null ? null : scriptie ? prefab.ScriptieSprite : prefab.NukerSprite, scriptie ? "scriptie" : "nuker");
            int n = pm.GuysList.Count, first = pm.GameSession.FirstPlayer;
            var both = new[] { Guy(pm, adminSlot), Guy(pm, decoySlot) }
                .Where(g => g != null)
                .OrderBy(g => n > 0 ? ((g.Slot - first) % n + n) % n : g.Slot); // ordre des numeros "1 - Nom"
            foreach (var g in both)
            {
                var item = panel.CreatePlayerInfoItem(GuyRole.Admin, PlayerColors.GuyName(g), pair + ": one of these two players is the Admin, the other is the " + decoy + ".");
                if (icon != null) item.imgIcon.sprite = icon;
                item.txtRole.text = pair;
                panel.Items.Add(item);
            }
            if (pm.ui.txtHackersInSystem != null) pm.ui.txtHackersInSystem.transform.SetAsLastSibling();
            ShowIntro(pm, both.ToArray(), decoy);
            Plugin.Log.LogInfo("Payload: you are the Payload.");
        }

        /// <summary>
        /// Panneau d'introduction du role (celui qui dit "Agent") remplace par sa version Payload, et reaffiche
        /// si le joueur l'avait deja ferme avec OK.
        /// </summary>
        private static void ShowIntro(PlayManager pm, Guy[] names, string decoy)
        {
            var intro = pm.ui.pnlIntroGood;
            if (intro == null) return;
            string description = "You are an agent who also knows two names: one is the Admin, the other is the " + decoy + ". You don't know which is which.\n\n"
                + "Admin or " + decoy + ": " + string.Join(", ", names.Select(PlainColoredName).ToArray()) + "\n\n"
                + "Help the agents secure 3 nodes, and keep the Admin's true identity hidden from the hackers.";
            if (!string.IsNullOrEmpty(intro.sContentTemplate) && intro.txtMain != null)
            {
                // "You are an <color>$ROLE</color>" : "a Payload" (le modele du jeu est ecrit pour "an Agent")
                string template = Regex.Replace(intro.sContentTemplate, @"\b[Aa]n(\s+(?:<[^>]+>\s*)*)\$ROLE", m => (m.Value[0] == 'A' ? "A" : "a") + m.Groups[1].Value + "$ROLE");
                intro.txtMain.text = template.Replace("$ROLE", "Payload").Replace("$DescriptionRole", description);
                intro.SetHackerNumber(pm.GameSession.HackersAmount);
                var area = intro.txtMain.transform.parent as RectTransform;
                if (area != null) area.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 666f);
            }
            if (pm.ui.pnlIntroBad != null) pm.ui.pnlIntroBad.gameObject.SetActive(false);
            intro.gameObject.SetActive(true);
            intro.transform.parent.gameObject.SetActive(true);
        }

        // ------------------------------------------------------------------ messages

        /// <summary>Messages de fin de partie (cle commune : rien de secret).</summary>
        private static readonly Codec codec = new Codec(Prefix, Secrets.Payload, (byte)Kind.Reveal);

        /// <summary>Pour les bots de la partie de test : meme canal, chacun avec sa propre paire de cles.</summary>
        internal static SecretChannel Channel => channel;

        internal static string RevealFor(int payload) => codec.Encode((byte)Kind.Reveal, (byte)payload, 0);
    }

    // ------------------------------------------------------------------ patches

    [HarmonyPatch(typeof(GameSession), nameof(GameSession.Load))]
    internal static class Patch_GameFound
    {
        private static void Prefix(GameFoundPacket gameFoundPacket)
        {
            if (gameFoundPacket != null) PayloadGame.LastMatchType = gameFoundPacket.MatchType;
            Plugin.Safe("custom maps game", () => CustomMaps.OnGameFound(gameFoundPacket));
        }
    }

    [HarmonyPatch(typeof(GameSession), "OnGameStart")]
    internal static class Patch_GameStart
    {
        private static void Postfix()
        {
            Plugin.Safe("payload start", PayloadGame.OnGameStart);
            Plugin.Safe("alphas start", AlphasGame.OnGameStart);
        }
    }

    [HarmonyPatch(typeof(PlayManager), "OnChatReceived")]
    internal static class Patch_Chat
    {
        /// <summary>Les mods lisent le message ; un message code arrive apres l'initialisation du mode n'est pas affiche.</summary>
        private static bool Prefix(ReceiveChatPacket chatPacket)
        {
            Plugin.Safe("payload chat", () => PayloadGame.OnChat(chatPacket));
            Plugin.Safe("alphas chat", () => AlphasGame.OnChat(chatPacket));
            Plugin.Safe("seat chat", () => SeatMove.OnChat(chatPacket));
            bool hide = false;
            Plugin.Safe("coded chat", () => hide = CodedChat.ShouldHide(chatPacket?.Message));
            return !hide;
        }
    }

    [HarmonyPatch(typeof(PlayManager), "OnGameEnd")]
    internal static class Patch_GameEnd
    {
        private static void Prefix()
        {
            Plugin.Safe("payload end start", PayloadGame.BeforeGameEnd);
            Plugin.Safe("alphas end start", AlphasGame.BeforeGameEnd);
        }

        private static void Postfix(GameEndPacket gameEnd)
        {
            Plugin.Safe("payload end", PayloadGame.OnGameEnd);
            Plugin.Safe("alphas end", () => AlphasGame.OnGameEnd(gameEnd));
        }
    }

    [HarmonyPatch(typeof(Guy), nameof(Guy.ShowTeamLogo))]
    internal static class Patch_TeamLogo
    {
        private static void Postfix(Guy __instance, GuyRole role, bool show) =>
            Plugin.Safe("payload logo", () => PayloadGame.OnTeamLogo(__instance, role, show));
    }

    [HarmonyPatch(typeof(PlayManager), "OnDestroy")]
    internal static class Patch_Exit
    {
        private static void Prefix()
        {
            Plugin.Safe("payload exit", PayloadGame.OnExit);
            Plugin.Safe("alphas exit", AlphasGame.OnExit);
        }
    }
}
