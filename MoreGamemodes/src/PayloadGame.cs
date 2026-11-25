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
    ///   1. Au debut de la partie, chaque mod envoie un message "[PAYLOAD] xxxx" (illisible, meme taille pour tous) :
    ///      l'Admin dit "je suis l'Admin, le Payload est untel" (il connait les hackers, donc les agents simples),
    ///      le Scriptie dit "je suis le Scriptie", les autres ne disent rien de particulier.
    ///   2. Deux secondes plus tard, chacun renvoie un message : celui du Payload dit qu'il connait les 2 roles.
    ///   3. Le joueur numero 1 (premier proposeur) annonce en clair que le mode est pret, ou pourquoi il ne l'est pas.
    /// Le Payload voit en haut a gauche son role (icone verte) puis les deux joueurs en "Admin or Scriptie" (il ne sait
    /// pas qui est qui), comme le jeu affiche les roles connus. A la fin, chaque mod affiche qui etait le Payload.
    /// La cle est commune a tous les mods : le but est que les messages soient illisibles, pas incassables.
    /// </summary>
    internal static class PayloadGame
    {
        public const string Prefix = "[PAYLOAD] ";
        /// <summary>Relance de la distribution (tape tel quel, ou "/payload"). Sans effet si elle a reussi.</summary>
        public const string RetryCommand = "!payload";
        /// <summary>Le Scriptie n'existe qu'a partir de 7 joueurs en MAINFRAME : en dessous, pas de Payload.</summary>
        public const int MinPlayers = 7;

        public enum Kind : byte { Nothing = 0, Admin = 1, Scriptie = 2, PayloadReady = 3, PayloadMissing = 4 }

        public static MatchType LastMatchType = MatchType.Custom;

        // Debut des tours de messages, apres le debut de la partie (secondes)
        public const float Round2 = 1.5f, Round3 = 2.8f;

        private static bool active;
        // Partie pour laquelle le mode a ete lance : l'etat garde apres la fin (pour une reconnexion) ne doit pas
        // s'appliquer a la partie suivante, entre le chargement de sa scene et son debut.
        private static PlayManager startedFor;
        private static string gameKey;
        private static int adminSlot = -1, scriptieSlot = -1, payloadSlot = -1, ackSlot = -1;
        private static bool ackOk, uiShown, gameEnded;
        private static int chosenPayload = -1;   // choix de l'Admin, garde si on relance la distribution
        private static readonly HashSet<int> heardFrom = new HashSet<int>(); // joueurs dont le mod a parle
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

        /// <summary>Distribution reussie : le Payload a confirme qu'il connait l'Admin et le Scriptie.</summary>
        public static bool Ready => On(PlayManager.Instance) && ackSlot >= 0 && ackOk;

        /// <summary>Siege du Payload annonce par l'Admin (-1 tant qu'il n'a pas parle).</summary>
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
            yield return ChatOut.Send(Prefix + "Payload needs at least " + MinPlayers + " players (no Scriptie below " + MinPlayers + "). This is a regular MAINFRAME game.");
        }

        /// <summary>Nouvelle partie Payload : on repart de zero (rien de la partie precedente).</summary>
        private static void Begin(PlayManager pm, string key)
        {
            active = true;
            startedFor = pm;
            gameKey = key;
            chosenPayload = -1;
            gameEnded = false;
            uiShown = false;
        }

        private static void StartExchange(PlayManager pm)
        {
            adminSlot = scriptieSlot = payloadSlot = ackSlot = -1;
            ackOk = false;
            heardFrom.Clear();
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
            if (!CanRetry || !EnoughPlayers(pm) || (On(pm) && ackOk) || Time.time - lastStart < 8f) return;
            // ce joueur avait rate l'annonce du lobby : il rejoint la distribution
            if (!On(pm)) Begin(pm, KeyOf(pm));
            Plugin.Log.LogInfo("Payload: retrying the distribution.");
            StartExchange(pm);
        }

        private static IEnumerator Run(PlayManager pm)
        {
            float t0 = Time.time;
            int me = pm.localGuy != null ? pm.localGuy.Slot : -1;

            // 1. chacun dit ce qu'il est, dans le desordre (tout de suite)
            yield return new WaitForSeconds(Rand(0.2f, 0.5f));
            if (!Alive(pm)) yield break;
            var role = pm.GameSession.LocalGuyRole;
            if (role == GuyRole.Admin)
            {
                var hackers = new HashSet<int>(pm.GameSession.KnownHackers ?? new int[0]);
                var agents = pm.GuysList.Select(g => g.Slot).Where(s => s != me && !hackers.Contains(s)).ToList();
                if (chosenPayload < 0 && agents.Count > 0) chosenPayload = agents[rng.Next(agents.Count)];
                yield return ChatOut.Send(Encode(Kind.Admin, chosenPayload));
            }
            else if (role == GuyRole.Scriptie) yield return ChatOut.Send(Encode(Kind.Scriptie, -1));
            else yield return ChatOut.Send(Encode(Kind.Nothing, -1));

            // 2. une seconde apres le premier tour : le Payload confirme
            float round2 = t0 + Round2;
            while (Time.time < round2) { if (!Alive(pm)) yield break; yield return null; }
            if (me >= 0 && payloadSlot == me)
                yield return ChatOut.Send(Encode(adminSlot >= 0 && scriptieSlot >= 0 ? Kind.PayloadReady : Kind.PayloadMissing, -1));
            else yield return ChatOut.Send(Encode(Kind.Nothing, -1));

            // 3. le joueur numero 1 (premier proposeur) annonce le resultat
            float round3 = t0 + Round3;
            while (Time.time < round3) { if (!Alive(pm)) yield break; yield return null; }
            if (me >= 0 && me == pm.GameSession.FirstPlayer) yield return ChatOut.Send(ReadyText());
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
            if (ackSlot >= 0 && ackOk)
                return ChatOut.Fit(Prefix + "Payload mode is ready.", missing.Count > 0 ? " Without the More Game Modes mod: " : null, missing, ".");
            if (missing.Count > 0)
                return ChatOut.Fit(Prefix + "The Payload role was not handed out. No More Game Modes mod: ", "", missing, ". Type " + RetryCommand + " to retry.");
            string why = adminSlot < 0 ? "no answer from the Admin's mod"
                : scriptieSlot < 0 ? "no answer from the Scriptie's mod"
                : ackSlot < 0 ? "no answer from the Payload's mod"
                : "the Payload did not get both names";
            return Prefix + "The Payload role was not handed out correctly (" + why + "). Type " + RetryCommand + " to try again.";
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
            if (!Decode(packet.Message, out var kind, out int data)) return;
            heardIn = pm;
            if (!On(pm)) return;
            heardFrom.Add(packet.Slot);
            switch (kind)
            {
                case Kind.Admin:
                    adminSlot = packet.Slot;
                    payloadSlot = data;
                    break;
                case Kind.Scriptie:
                    scriptieSlot = packet.Slot;
                    break;
                case Kind.PayloadReady:
                case Kind.PayloadMissing:
                    ackSlot = packet.Slot;
                    ackOk = kind == Kind.PayloadReady;
                    break;
            }
            ShowUi();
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

        /// <summary>Fin de partie : l'icone du Payload remplace celle des agents (OnTeamLogo), pas de message dans le chat.</summary>
        public static void OnGameEnd()
        {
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
            if (uiShown || pm == null || pm.localGuy == null || payloadSlot != pm.localGuy.Slot) return;
            if (adminSlot < 0 || scriptieSlot < 0) return;
            var panel = pm.ui?.pnlPlayerInfo;
            if (panel == null || panel.Items == null || panel.Items.Count == 0) return;
            uiShown = true;

            var self = panel.Items[0];
            self.imgIcon.sprite = Icons.Payload();
            self.txtRole.text = "Payload";
            var tip = self.GetComponent<TooltipTrigger>();
            if (tip != null) tip.tooltipString = "You are the Payload: an agent who knows two names. One is the Admin, the other is the Scriptie.";

            var prefab = panel.PlayerInfoPanelPrefab;
            var icon = Icons.AdminOrScriptie(prefab != null ? prefab.AdminSprite : null, prefab != null ? prefab.ScriptieSprite : null);
            int n = pm.GuysList.Count, first = pm.GameSession.FirstPlayer;
            var both = new[] { Guy(pm, adminSlot), Guy(pm, scriptieSlot) }
                .Where(g => g != null)
                .OrderBy(g => n > 0 ? ((g.Slot - first) % n + n) % n : g.Slot); // ordre des numeros "1 - Nom"
            foreach (var g in both)
            {
                var item = panel.CreatePlayerInfoItem(GuyRole.Admin, PlayerColors.GuyName(g), "Admin or Scriptie: one of these two players is the Admin, the other is the Scriptie.");
                if (icon != null) item.imgIcon.sprite = icon;
                item.txtRole.text = "Admin or Scriptie";
                panel.Items.Add(item);
            }
            if (pm.ui.txtHackersInSystem != null) pm.ui.txtHackersInSystem.transform.SetAsLastSibling();
            ShowIntro(pm, both.ToArray());
            Plugin.Log.LogInfo("Payload: you are the Payload.");
        }

        /// <summary>
        /// Panneau d'introduction du role (celui qui dit "Agent") remplace par sa version Payload, et reaffiche
        /// si le joueur l'avait deja ferme avec OK.
        /// </summary>
        private static void ShowIntro(PlayManager pm, Guy[] names)
        {
            var intro = pm.ui.pnlIntroGood;
            if (intro == null) return;
            string description = "You are an agent who also knows two names: one is the Admin, the other is the Scriptie. You don't know which is which.\n\n"
                + "Admin or Scriptie: " + string.Join(", ", names.Select(PlainColoredName).ToArray()) + "\n\n"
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

        // ------------------------------------------------------------------ codage "[PAYLOAD] XXXXXXXXXXXXXXXX"

        private static readonly Codec codec = new Codec(Prefix, "REDACTED", (byte)Kind.PayloadMissing);

        public static string Encode(Kind kind, int data) =>
            codec.Encode((byte)kind, (byte)(data < 0 || data > 254 ? 255 : data), (byte)rng.Next(256));

        public static bool Decode(string message, out Kind kind, out int data)
        {
            kind = Kind.Nothing;
            data = -1;
            if (!codec.Decode(message, out byte k, out byte d0, out _)) return false;
            kind = (Kind)k;
            data = d0 == 255 ? -1 : d0;
            return true;
        }
    }

    // ------------------------------------------------------------------ patches

    [HarmonyPatch(typeof(GameSession), nameof(GameSession.Load))]
    internal static class Patch_GameFound
    {
        private static void Prefix(GameFoundPacket gameFoundPacket)
        {
            if (gameFoundPacket != null) PayloadGame.LastMatchType = gameFoundPacket.MatchType;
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
