using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.PlayStates;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace QualityOfLife
{
    /// <summary>
    /// Partie de test hors ligne : coupe la connexion, bloque tout envoi vers le serveur et injecte
    /// de faux paquets serveur dans NetworkManager.OnMessage (meme chemin qu'une vraie partie).
    /// Les bots jouent toutes les phases (discussion, propositions, votes, missions). F9 termine la partie.
    /// </summary>
    internal static class Sandbox
    {
        public const int MinPlayers = 5;
        public const int MaxPlayers = 10;

        public static bool Active;

        /// <summary>Map de la partie de test (commande de test "testmap N").</summary>
        public static Map TestMap = Map.SubwayNormal;

        // Modes proposes dans la fenetre de la partie de test (PAYLOAD : seulement avec le mod More Game Modes, 5 joueurs et plus)
        public const string ModeDefault = "DEFAULT", ModeBlind = "BLIND HACKER", ModeMainframe = "MAINFRAME", ModePayload = "PAYLOAD", ModeAlphas = "ALPHAS";
        public const int PayloadMinPlayers = 5, ScriptieMinPlayers = 7;
        public const int AlphasMinPlayers = 5, AlphasMaxPlayers = 7;
        /// <summary>Modes du mod More Game Modes (proposes seulement s'il est installe).</summary>
        public static bool IsModdedMode(string m) => m == ModePayload || m == ModeAlphas;

        // Role du joueur dans la partie de test (choisi dans la fenetre, ou au hasard)
        public const string RoleRandom = "RANDOM", RoleAgent = "AGENT", RoleHacker = "HACKER", RoleAdmin = "ADMIN",
            RoleNuker = "NUKER", RoleScriptie = "SCRIPTIE", RolePayload = "PAYLOAD";
        public static string LocalRole = RoleRandom;

        /// <summary>Roles proposes pour un mode (RANDOM en premier).</summary>
        public static string[] RolesFor(string mode)
        {
            if (mode == ModeMainframe) return new[] { RoleRandom, RoleAgent, RoleAdmin, RoleHacker, RoleNuker, RoleScriptie };
            if (mode == ModePayload) return new[] { RoleRandom, RolePayload, RoleAgent, RoleAdmin, RoleHacker, RoleNuker, RoleScriptie };
            return new[] { RoleRandom, RoleAgent, RoleHacker };
        }

        /// <summary>Le Scriptie n'existe qu'a partir de 7 joueurs.</summary>
        public static bool RoleAllowed(string mode, string role, int n) =>
            RolesFor(mode).Contains(role) && (role != RoleScriptie || n >= ScriptieMinPlayers);
        public static string Mode = ModeDefault;

        // Comme en vraie partie : le premier proposeur est le siege 0 (en haut a gauche), notre place est tiree au hasard.
        private const int FirstSlot = 0;
        private static int LocalSlot;
        private static readonly string[] BotNames = { "Hannes", "Kogsworth", "NightOwl", "Vex", "Moira", "Basil", "Juniper", "Ozzie", "Tamsin" };
        private static readonly Queue<IPacket> pending = new Queue<IPacket>();
        private static bool ended;
        private static float startedAt;
        private static int players = 7;
        private static string[] names;
        private static int[] hackers;
        // Roles MAINFRAME (partie de test en MAINFRAME ou PAYLOAD) : -1 si absent
        private static int adminSeat = -1, scriptieSeat = -1, nukerSeat = -1;

        public static bool CanStart => !Active && !Game.Active && NetworkManager.Instance != null
            && NetworkManager.Instance.CurrentState != NetworkState.InGame;

        /// <summary>Lance la partie de test (passer par SandboxDialog pour la confirmation).</summary>
        /// <summary>Test (commande "sandbox 1") : autorise une partie de 1 a 4 joueurs, hors des regles du jeu.</summary>
        internal static bool AllowSmall;

        public static void Start(int playerCount, string mode = ModeDefault)
        {
            Mode = IsModdedMode(mode) && !SandboxBridge.MoreGamemodesAvailable ? (mode == ModePayload ? ModeMainframe : ModeDefault) : mode;
            if (Mode == ModePayload) playerCount = Mathf.Max(playerCount, PayloadMinPlayers);
            if (Mode == ModeAlphas) playerCount = Mathf.Clamp(playerCount, AlphasMinPlayers, AlphasMaxPlayers);
            if (!CanStart)
            {
                Toast.Show("The offline test game can only be started from the main menu.");
                return;
            }
            players = Mathf.Clamp(playerCount, AllowSmall ? 1 : MinPlayers, MaxPlayers);
            AllowSmall = false;
            Active = true;
            ended = false;
            startedAt = Time.time;
            pending.Clear();
            SettingsPanel.Close();
            Plugin.Log.LogInfo($"Sandbox: starting an offline {Mode} test game with {players} players (nothing is sent to the server).");
            NetworkManager.Instance.Close();
            Plugin.Instance.StartCoroutine(Run());
        }

        /// <summary>
        /// Fin de la partie de test. Appele depuis LeaveGame (avant le chargement du menu) : l'etat reseau
        /// repasse a NotConnected, donc l'ecran de connexion du menu relance une connexion normale.
        /// Le faire apres le chargement creerait une course avec ce meme ecran (blocage sur "Authorizing").
        /// </summary>
        public static void Disconnect()
        {
            if (!Active) return;
            Active = false;
            Quiet = false;
            pending.Clear();
            if (NetworkManager.Instance != null) NetworkManager.Instance.Close();
            Plugin.Log.LogInfo("Sandbox: ended, the game will reconnect normally.");
        }

        /// <summary>Filet de securite si la scene de jeu disparait sans passer par LeaveGame.</summary>
        public static void OnGameExit() => Disconnect();

        public static void Tick()
        {
            if (!Active || NetworkManager.Instance == null) return;
            NetworkManager.Instance.lastKeepAlive = Time.time;
            while (pending.Count > 0) Inject(pending.Dequeue());
            if (Game.Active && !ended && Time.time - startedAt > 10f && Input.GetKeyDown(KeyCode.F9) && !InputGuard.Typing) EndGame(true);
        }

        /// <summary>Appele a la place de NetworkManager.Send : echo du chat, et actions du joueur local pendant les phases.</summary>
        public static void OnSend(IPacket msg)
        {
            if (msg is SendChatPacket chat)
            {
                pending.Enqueue(new ReceiveChatPacket { Slot = LocalSlot, Message = chat.Message });
                OnLocalChat(chat.Message);
            }
            else if (msg is RequestAnimationPacket anim)
                pending.Enqueue(new PlayAnimationPacket { Player = LocalSlot, AnimationName = anim.AnimationName });
            else if (msg is TalkPhaseSkipPacket)
                localSkip = true;
            else if (msg is UpdateSelectPacket sel && sel.Submit)
            {
                localPassed = sel.Pass;
                localTeam = sel.Slots ?? new int[0];
                localSubmitted = true;
            }
            else if (msg is VotePacket vote)
                localVote = vote.Action == VoteAction.Accept ? 1 : 2;
            else if (msg is MissionActionPacket action)
                localMission = action.MissionAction == MissionAction.Hack ? 2 : 1;
            else if (msg is NukeUpdateSelectPacket nuke && nuke.Submit && nuke.Slots != null && nuke.Slots.Length > 0)
                localNukeTarget = nuke.Slots[0];
        }

        private static void Inject(IPacket packet)
        {
            if (NetworkManager.Instance == null) return;
            NetworkManager.Instance.OnMessage(JsonUtility.ToJson(packet));
        }

        private static void Chat(int slot, string text)
        {
            if (slot >= 0 && slot < players && slot != LocalSlot) Inject(new ReceiveChatPacket { Slot = slot, Message = text });
        }

        private static string LocalName()
        {
            try
            {
                string n = SteamFriends.GetPersonaName();
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch { }
            return "You";
        }

        // Repartition des noeuds selon le nombre de joueurs (comme une vraie partie)
        private static int[] MissionSizes(int n)
        {
            switch (n)
            {
                case 5: return new[] { 2, 3, 2, 3, 3 };
                case 6: return new[] { 2, 3, 4, 3, 4 };
                case 7: return new[] { 2, 3, 3, 4, 4 };
                default:
                    // test a moins de 5 : noeuds de 1 (seul) ou 2 joueurs
                    if (n < 5) return Enumerable.Repeat(n <= 2 ? 1 : 2, 5).ToArray();
                    return new[] { 3, 4, 4, 5, 5 };
            }
        }

        private static int HackerCount(int n) => n < 3 ? 0 : n < 5 ? 1 : n <= 6 ? 2 : n <= 9 ? 3 : 4;

        // ------------------------------------------------------------------ deroulement d'une partie simulee

        private static readonly System.Random rng = new System.Random();
        private static bool localSkip, localSubmitted, localPassed;
        private static int[] localTeam;
        private static int localVote, localMission;

        private static bool Alive => Active && Game.Active && !ended;

        private static WaitUntil Wait(float seconds, System.Func<bool> done = null)
        {
            float end = Time.time + seconds;
            return new WaitUntil(() => !Alive || Time.time >= end || (done != null && done()));
        }

        // ------------------------------------------------------------------ acces pour SandboxBridge (autres mods)

        internal static int LocalSeat => LocalSlot;
        internal static int FirstSeat => FirstSlot;
        internal static int[] HackerSeats => hackers ?? new int[0];
        internal static int AdminSeat => adminSeat;
        internal static int ScriptieSeat => scriptieSeat;
        internal static int NukerSeat => nukerSeat;
        internal static int[] BotSeats => Active ? BotSlots().ToArray() : new int[0];
        internal static void BotChat(int slot, string text) => Chat(slot, text);

        private static IEnumerable<int> BotSlots() => Enumerable.Range(0, players).Where(s => s != LocalSlot);

        private static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        private static bool Chance(double p) => rng.NextDouble() < p;
        private static int Bot(params int[] exclude)
        {
            var pool = BotSlots().Where(s => !exclude.Contains(s)).ToList();
            // sans aucun bot (test a 1 joueur) : le joueur lui-meme, que les messages ignorent
            if (pool.Count == 0) return BotSlots().Any() ? BotSlots().First() : LocalSlot;
            return pool[rng.Next(pool.Count)];
        }

        private static readonly string[] TalkLines =
        {
            "hi all, gl hf", "who wants node 1?", "I'm agent, trust me", "propose me pls", "{p} you're quiet",
            "I can go on this one", "not {p} please", "let's keep the same team", "{p} is clean for me",
            "hammer is coming, think about it", "sus", "I don't like this", "trust", "where is {p}'s vote from?",
        };
        private static readonly string[] SecuredLines = { "clean node, nice", "ez", "told you", "good team" };
        private static readonly string[] HackedLines = { "it wasn't me!!", "{p}?", "who hacked", "I knew it", "wow" };

        /// <summary>Test : les bots ne bavardent pas (les messages des autres mods, ex. Payload, passent toujours).</summary>
        internal static bool Quiet;
        /// <summary>Test : le joueur est hacker dans la prochaine partie de test ALPHAS (commande "sandbox 5 alphas hacker").</summary>
        internal static bool ForceLocalHacker;

        // Memes de la communaute MINDNIGHT
        private static readonly string[] DeduceMeme = { "passed on props", "and votign patterns", "I have deduced that Braetonix", "is agent", "my level is 30 rank 23" };
        private const string QuietMeme = "stop saying i'm quiet, i'm not quiet I just don't talk";
        private static bool deduceSaid;

        private static void BotSays(string[] lines, int exclude = -1)
        {
            if (Quiet) return;
            int who = Bot(exclude);
            int target = Bot(who);
            string template = lines[rng.Next(lines.Length)];
            Chat(who, template.Replace("{p}", names[target]));
            // "X you're quiet" : X (si c'est un bot) repond le meme
            if (template == "{p} you're quiet" && target != LocalSlot)
                Plugin.Instance.StartCoroutine(SayLater(target, Rand(1.5f, 2.5f), QuietMeme));
        }

        private static IEnumerator SayLater(int slot, float delay, params string[] lines)
        {
            yield return Wait(delay);
            foreach (var line in lines)
            {
                if (!Alive || Quiet) yield break;
                Chat(slot, line);
                yield return Wait(1f); // une seconde entre chaque message
            }
        }

        // ---- petites phrases. {p} : un autre bot, {me} : le joueur, {mate} : un coequipier, {enemy} : un adversaire.
        private static readonly string[] HammerLines =
        {
            "HAMMER. think before you click", "if this fails we all go home", "no pressure but it's hammer",
            "{p} don't you dare", "accept or I uninstall", "I can't watch",
        };
        private static readonly string[] RejectedLines =
        {
            "who rejected that??", "democracy is broken", "ok who's the comedian", "{p} explain your vote",
            "we'll be here all night", "reject reject reject, classic",
        };
        private static readonly string[] LocalHackedLines =
        {
            "{me} explain", "it was {me}, calling it now", "{me} on a hacked node, what a surprise", "{me} I trusted you",
            "{me} why are you sweating", "never trusting {me} again",
        };
        private static readonly string[] LocalSecuredLines = { "{me} clean", "{me} confirmed agent (for now)", "ok {me} is cool" };
        private static readonly string[] ReplyLines =
        {
            "that's exactly what a hacker would say", "source?", "sus", "true", "lol", "{me} hacker confirmed",
            "least suspicious {me} message", "ok", "noted", "who asked", "agreed", "{me} is cooking",
        };
        private static readonly string[] QuestionReplies = { "idk", "yes", "no", "maybe", "ask {p}", "why are you asking me", "trust me" };
        private static readonly string[] NukeLines =
        {
            "it's me, I'm the Admin, nuke me", "nuke {p}, Admin for sure", "please not me I have a family",
            "eeny meeny miny moe", "{p} is sweating", "the suspense is killing me",
        };
        private static readonly string[] AgentWinLines =
        {
            "gg wp", "gg ez", "{enemy} you were SO obvious", "{mate} MVP", "agents diff", "clean game", "never doubted us",
        };
        private static readonly string[] AgentLoseLines =
        {
            "{mate} noob", "gg go next", "{mate} why did you accept that", "I SAID {enemy} was sus. nobody listens",
            "uninstalling", "this is why I play solo", "worst agents I've ever seen", "next time listen to me",
            "how did nobody see {enemy}", "my teammates are bots. oh wait", "{mate} you're on my list now",
        };
        private static readonly string[] HackerWinLines =
        {
            "gg ez", "hackers diff", "{enemy} trusted me lol", "sorry {enemy} :)", "{mate} MVP", "too easy", "thanks for the trust {enemy}",
        };
        private static readonly string[] HackerLoseLines =
        {
            "{mate} you had ONE job", "{mate} noob", "{mate} too obvious bro", "we were so close", "gg go next",
            "I hacked, who didn't hack??", "my teammates are bots. oh wait", "next time I hack alone",
        };

        private static string Pick(string[] lines) => lines[rng.Next(lines.Length)];

        private static string Fill(string text, int who, int mate = -1, int enemy = -1)
        {
            if (text.Contains("{p}")) text = text.Replace("{p}", names[Bot(who)]);
            text = text.Replace("{me}", names[LocalSlot]);
            if (mate >= 0) text = text.Replace("{mate}", names[mate]);
            if (enemy >= 0) text = text.Replace("{enemy}", names[enemy]);
            return text;
        }

        /// <summary>Un bot (pas forcement au hasard : who) dit une des phrases, apres un petit delai.</summary>
        private static void Banter(string[] lines, float delay, int who = -1)
        {
            if (Quiet) return;
            if (who < 0) who = Bot();
            Plugin.Instance.StartCoroutine(SayLater(who, delay, Fill(Pick(lines), who)));
        }

        private static float lastReplyAt = -100f;

        /// <summary>Le joueur parle : un bot lui repond de temps en temps (et "gg" en fin de partie).</summary>
        private static void OnLocalChat(string message)
        {
            if (Quiet || !Active || !Game.Active || string.IsNullOrEmpty(message)) return;
            string m = message.ToLowerInvariant();
            if (ended)
            {
                if (m.Contains("gg"))
                    foreach (int bot in BotSlots().OrderBy(_ => rng.Next()).Take(rng.Next(1, 3)))
                        Plugin.Instance.StartCoroutine(SayAfterGame(bot, Rand(0.8f, 2.5f), Chance(0.5) ? "gg" : "gg wp"));
                return;
            }
            if (Time.time - lastReplyAt < 8f || !Chance(0.35)) return;
            lastReplyAt = Time.time;
            Banter(m.Contains("?") ? QuestionReplies : ReplyLines, Rand(1.2f, 2.5f));
        }

        private static IEnumerator SayAfterGame(int slot, float delay, string line)
        {
            yield return new WaitForSeconds(delay);
            if (Active && Game.Active && !Quiet) Chat(slot, line);
        }

        /// <summary>Fin de partie : les gagnants chambrent, les perdants s'en prennent a leur equipe (le joueur compris).</summary>
        private static void PostGameBanter(bool hackersWon, int nuked)
        {
            var agents = Enumerable.Range(0, players).Where(s => !IsHacker(s)).ToList();
            var winners = hackersWon ? hackers.ToList() : agents;
            var losers = hackersWon ? agents : hackers.ToList();
            var said = new List<string>();
            float t = Rand(1.5f, 2.5f);

            // Le Nuker et sa cible commentent d'abord
            if (nuked >= 0 && nukerSeat >= 0)
            {
                bool hit = nuked == adminSeat;
                Plugin.Instance.StartCoroutine(SayAfterGame(nukerSeat, t, hit ? "found you " + names[nuked] + " :)" : "oops"));
                t += Rand(1f, 2f);
                if (nuked != LocalSlot)
                    Plugin.Instance.StartCoroutine(SayAfterGame(nuked, t, hit ? "how??" : "why me?? I'm flattered"));
                else
                    Plugin.Instance.StartCoroutine(SayAfterGame(Bot(nukerSeat), t, "nice nuke " + names[nukerSeat] + " lmao"));
                t += Rand(1f, 2f);
            }

            foreach (var side in new[] { winners, losers })
            {
                bool win = side == winners;
                bool hackerSide = side != agents;
                var lines = hackerSide ? (win ? HackerWinLines : HackerLoseLines) : (win ? AgentWinLines : AgentLoseLines);
                var bots = side.Where(s => s != LocalSlot).OrderBy(_ => rng.Next()).Take(rng.Next(1, 3)).ToList();
                var others = win ? losers : winners;
                foreach (int bot in bots)
                {
                    string line = Pick(lines);
                    if (said.Contains(line)) continue;
                    said.Add(line);
                    // les perdants visent volontiers le joueur s'il est dans leur equipe
                    var mates = side.Where(s => s != bot).ToList();
                    int mate = !win && mates.Contains(LocalSlot) && Chance(0.5) ? LocalSlot
                        : mates.Count > 0 ? mates[rng.Next(mates.Count)] : -1;
                    int enemy = others.Count > 0 ? others[rng.Next(others.Count)] : -1;
                    if ((mate < 0 && line.Contains("{mate}")) || (enemy < 0 && line.Contains("{enemy}"))) continue;
                    Plugin.Instance.StartCoroutine(SayAfterGame(bot, t, Fill(line, bot, mate, enemy)));
                    t += Rand(1f, 2.5f);
                }
            }
        }

        /// <summary>De temps en temps (une fois par partie au plus), un bot sort le meme "passed on props".</summary>
        private static void MaybeDeduceMeme(int node)
        {
            if (Quiet || deduceSaid || node < 2 || !Chance(node >= 4 ? 0.6 : 0.3)) return;
            deduceSaid = true;
            Plugin.Instance.StartCoroutine(SayLater(Bot(), Rand(1f, 4f), DeduceMeme));
        }

        // ---- ce que savent les bots

        /// <summary>Soupcon public : +1 par noeud hacke ou le joueur etait, -0,4 par noeud securise.</summary>
        private static readonly Dictionary<int, float> suspicion = new Dictionary<int, float>();
        /// <summary>
        /// Ce que le Nuker retient de chaque joueur pour trouver l'Admin (qui connait les hackers) : refuser les equipes
        /// avec un hacker et proposer des equipes propres le trahit ; accepter ou proposer un hacker l'innocente.
        /// </summary>
        private static readonly Dictionary<int, float> adminScore = new Dictionary<int, float>();
        private static void AddAdminScore(int slot, float v) => adminScore[slot] = (adminScore.TryGetValue(slot, out var s) ? s : 0f) + v;

        /// <summary>Test (commande "nuke") : la partie passe a la phase de nuke a la fin du noeud en cours.</summary>
        internal static bool ForceNuke;

        private static float Sus(int slot) => suspicion.TryGetValue(slot, out var v) ? v : 0f;
        private static bool IsHacker(int slot) => hackers.Contains(slot);

        /// <summary>Hackers connus d'un joueur, selon son role et le mode de jeu.</summary>
        private static HashSet<int> KnownHackers(int slot)
        {
            var set = new HashSet<int>();
            if (slot == adminSeat) { foreach (int h in hackers) set.Add(h); return set; }
            if (!IsHacker(slot)) return set;
            set.Add(slot);
            if (Mode == ModeBlind || slot == scriptieSeat) return set; // seuls, ils ne connaissent personne
            foreach (int h in hackers) if (h != scriptieSeat) set.Add(h);
            return set;
        }

        /// <summary>
        /// Equipe proposee par un bot, selon son role : l'Admin ne prend que des agents, un hacker se met dedans
        /// (avec un complice si le noeud demande 2 hacks) et complete avec des joueurs qui ont l'air surs,
        /// un agent prend lui-meme et les joueurs les moins suspects.
        /// </summary>
        private static int[] BotTeam(int proposer, int size, int hacksNeeded = 1)
        {
            var team = new List<int> { proposer };
            var others = Enumerable.Range(0, players).Where(s => s != proposer).ToList();
            if (proposer == adminSeat)
            {
                team.AddRange(others.Where(s => !IsHacker(s)).OrderBy(s => Sus(s) + Rand(0f, 0.6f)).Take(size - 1));
            }
            else if (IsHacker(proposer))
            {
                var known = KnownHackers(proposer);
                if (hacksNeeded >= 2)
                {
                    var mates = known.Where(h => h != proposer).ToList();
                    if (mates.Count > 0) team.Add(mates[rng.Next(mates.Count)]);
                }
                team.AddRange(others.Where(s => !team.Contains(s) && !known.Contains(s)).OrderBy(s => Sus(s) + Rand(0f, 0.8f)).Take(size - team.Count));
            }
            else
            {
                team.AddRange(others.OrderBy(s => Sus(s) + Rand(0f, 0.5f)).Take(size - 1));
            }
            // pas assez de candidats (rare) : on complete avec les moins suspects
            if (team.Count < size) team.AddRange(others.Where(s => !team.Contains(s)).OrderBy(s => Sus(s)).Take(size - team.Count));
            return team.Take(size).ToArray();
        }

        /// <summary>Vote d'un bot : l'Admin refuse toute equipe avec un hacker, un hacker veut un des siens dedans,
        /// un agent refuse les joueurs passes par un noeud hacke. Le hammer est toujours accepte.</summary>
        private static bool BotVote(int bot, int[] team, bool hammer)
        {
            // au hammer, les bots acceptent n'importe quelle equipe ; sinon, rarement une equipe dont ils ne sont pas
            if (hammer) return true;
            bool onTeam = team.Contains(bot);
            if (bot == adminSeat) return !team.Any(IsHacker) && (onTeam || Chance(0.6));
            if (IsHacker(bot))
            {
                var known = KnownHackers(bot);
                if (team.Any(s => s != bot && known.Contains(s))) return Chance(0.9);
                return onTeam ? Chance(0.85) : Chance(0.15);
            }
            if (team.Max(s => Sus(s)) >= 1f) return Chance(0.1);
            return onTeam ? Chance(0.9) : Chance(0.2);
        }

        // ---- skins

        /// <summary>Skin equipe par le joueur.</summary>
        private static string LocalSkin()
        {
            try
            {
                string random = FavoriteSkins.SandboxSkin(); // "Random Favorite" coche
                if (!string.IsNullOrEmpty(random)) return random;
                var item = AccountControl.Instance != null ? AccountControl.Instance.GetCurrentSkin() : null;
                if (item != null && !string.IsNullOrEmpty(item.InternalName)) return item.InternalName;
            }
            catch { }
            return "skin_default";
        }

        /// <summary>Skins que le joueur possede (les bots en portent un au hasard).</summary>
        private static List<string> OwnedSkins()
        {
            var list = new List<string>();
            try
            {
                var ac = AccountControl.Instance;
                var claimed = ac.Stats.ClaimedItems ?? new int[0];
                foreach (var item in ac.SkinDataList.Items)
                {
                    if (item == null || string.IsNullOrEmpty(item.InternalName)) continue;
                    if (claimed.Contains(item.DatabaseAttributes.ItemId) || item.InternalName == "skin_default") list.Add(item.InternalName);
                }
            }
            catch { }
            if (list.Count == 0) list.Add("skin_default");
            return list;
        }

        private static IEnumerator Run()
        {
            int n = players;
            names = new string[n];
            LocalSlot = rng.Next(n);
            var botNames = BotNames.OrderBy(_ => rng.Next()).ToArray();
            int b = 0;
            // "BOT " devant chaque bot : on ne les confond pas avec de vrais joueurs (captures, chat exporte...)
            for (int i = 0; i < n; i++) names[i] = i == LocalSlot ? LocalName() : "BOT " + botNames[b++ % botNames.Length];
            int hc = HackerCount(n);
            // Role du joueur : celui choisi dans la fenetre, ou tire comme dans une vraie partie
            localRole = ResolveRole(n, hc);
            localHacker = localRole == RoleHacker || localRole == RoleNuker || localRole == RoleScriptie;
            hackers = (localHacker ? new[] { LocalSlot }.Concat(BotSlots().OrderBy(_ => rng.Next()).Take(hc - 1)) : BotSlots().OrderBy(_ => rng.Next()).Take(hc))
                .OrderBy(s => s).ToArray();
            turnedAlpha.Clear();
            adminSeat = scriptieSeat = nukerSeat = payloadSeat = -1;
            localNukeTarget = -1;
            if (Mode == ModeMainframe || Mode == ModePayload)
            {
                // un Admin parmi les agents, un Nuker parmi les hackers, un Scriptie a partir de 7 joueurs
                var agentBots = BotSlots().Where(s => !hackers.Contains(s)).OrderBy(_ => rng.Next()).ToList();
                var hackerBots = hackers.Where(s => s != LocalSlot).OrderBy(_ => rng.Next()).ToList();
                adminSeat = localRole == RoleAdmin ? LocalSlot : agentBots.Count > 0 ? agentBots[0] : -1;
                nukerSeat = localRole == RoleNuker ? LocalSlot : hackerBots.Count > 0 ? hackerBots[0] : -1;
                var others = hackerBots.Where(s => s != nukerSeat).ToList();
                if (n >= ScriptieMinPlayers) scriptieSeat = localRole == RoleScriptie ? LocalSlot : others.Count > 0 ? others[0] : -1;
                // PAYLOAD : un agent qui n'est pas l'Admin. Si l'Admin est un bot, on le choisit ici ; un Admin joueur
                // le choisit lui-meme (par le mod More Game Modes).
                if (Mode == ModePayload && adminSeat != LocalSlot)
                {
                    if (localRole == RolePayload) payloadSeat = LocalSlot;
                    else
                    {
                        var plain = Enumerable.Range(0, n).Where(s => !hackers.Contains(s) && s != adminSeat && s != LocalSlot).ToList();
                        if (plain.Count > 0) payloadSeat = plain[rng.Next(plain.Count)];
                    }
                }
                Plugin.Log.LogInfo($"Sandbox MAINFRAME roles: Admin slot {adminSeat}, Nuker slot {nukerSeat}, Scriptie slot {scriptieSeat}, Payload slot {payloadSeat}.");
            }
            Plugin.Log.LogInfo($"Sandbox: you are slot {LocalSlot}, role {localRole}.");
            var sizes = MissionSizes(n);
            var minHacks = new[] { 1, 1, 1, n >= 7 ? 2 : 1, 1 };
            int first = FirstSlot;
            suspicion.Clear();
            adminScore.Clear();
            ForceNuke = false;
            deduceSaid = false;
            lastNuked = -1;
            var skins = OwnedSkins();

            Inject(new GameFoundPacket
            {
                PlayerNumber = n,
                Hacker = localHacker,
                GuyRole = localRole == RoleAdmin ? GuyRole.Admin : localRole == RoleNuker ? GuyRole.Nuker
                    : localRole == RoleScriptie ? GuyRole.Scriptie : localHacker ? GuyRole.Hacker : GuyRole.Agent,
                HackersAmount = hc,
                MissionInfo = sizes,
                MissionMinhacks = minHacks,
                Hackers = KnownHackers(LocalSlot).OrderBy(s => s).ToArray(),
                FirstPlayer = first,
                MatchType = MatchType.Custom,
                Map = TestMap,
                Options = new GameOptions
                {
                    MaxPlayers = n, HammerEnabled = true, SkipTalkingPhaseEnabled = true,
                    GameMode = Mode == ModeBlind ? GameMode.BlindHacker
                        : Mode == ModeMainframe || Mode == ModePayload ? GameMode.Mainframe : GameMode.Default,
                },
                VoiceChat = false,
            });
            bool extra = n > 8 && ExtraColors.Ensure();
            for (int i = 0; i < n; i++)
            {
                // le jeu n'a que 8 couleurs : a 9 et 10 joueurs, on ajoute le blanc et le rouge (ExtraColors). Un skin sans palette pour la
                // couleur ferait planter l'apparition du joueur, y compris avec les 8 couleurs du jeu : certaines versions
                // femmes (skin_girlscout) n'ont aucune palette. On tire alors un autre skin, sinon on se rabat sur du sur.
                int color = extra ? i % ExtraColors.Count : i % 8;
                bool female = i % 2 == 1;
                string skin = i == LocalSlot ? LocalSkin() : skins[rng.Next(skins.Count)];
                if (!ExtraColors.Supports(skin, female, color))
                {
                    if (i == LocalSlot)
                    {
                        if (ExtraColors.Supports(skin, false, color)) female = false;
                        else color = i % 8;
                    }
                    else
                    {
                        var ok = skins.Where(s => ExtraColors.Supports(s, female, color)).ToList();
                        if (ok.Count > 0) skin = ok[rng.Next(ok.Count)];
                        else { skin = "skin_default"; female = false; color = i % 8; }
                    }
                }
                Inject(new SpawnPlayerPacket
                {
                    Slot = i,
                    Color = color,
                    Username = names[i],
                    Female = female,
                    IsLocal = i == LocalSlot,
                    Skin = skin,
                });
            }

            // Le Matchmaking du menu charge la scene de jeu ; sinon on la charge nous-memes.
            yield return new WaitForSeconds(3f);
            if (!SceneManager.GetSceneByName(Scenes.PLAY).isLoaded && !SceneManager.GetSceneByName(Scenes.LOADING).isLoaded)
                SceneLoader.LoadViaLoadingScene(Scenes.PLAY);

            float t0 = Time.time;
            while (!Game.Active)
            {
                if (Time.time - t0 > 60f || !Active)
                {
                    Plugin.Log.LogWarning("Sandbox: the game scene did not initialize.");
                    yield break;
                }
                yield return null;
            }

            yield return new WaitForSeconds(0.5f);
            Inject(new GameStartPacket { Disconnected = new int[0], AFK = new int[0] });

            // Drapeaux au hasard pour les bots (ils n'ont pas de compte Steam)
            var available = new HashSet<string>(CountryFlags.Codes());
            var countries = BotCountries.Where(available.Contains).OrderBy(_ => rng.Next()).ToList();
            int c = 0;
            foreach (int i in BotSlots()) if (countries.Count > 0) CountryFlags.SetFakeCountry(i, countries[c++ % countries.Count]);

            var pm = Game.PM;
            yield return Wait(2.5f);
            if (!Alive || pm == null) yield break;
            // en mode PAYLOAD, on laisse le panneau d'intro ouvert (le mod Payload l'adapte) : on le ferme avec OK
            if (!IsModdedMode(Mode)) pm.ui.pnlIntroGood.transform.parent.gameObject.SetActive(false);
            pm.ui.topDashboard.ShowStartGameState();
            Toast.Show("Offline test game: the bots play every phase with you. F9 ends the game.", 8f);

            int proposer = first, secured = 0, hacked = 0;
            for (int node = 1; node <= 5 && secured < 3 && hacked < 3 && !ForceNuke; node++)
            {
                // ---- discussion
                localSkip = false;
                float talk = node == 1 ? 20f : 12f;
                Inject(new TalkPhaseStartPacket { Duration = (int)(talk * 1000) });
                yield return Wait(Rand(2f, 4f), () => localSkip);
                if (!localSkip) BotSays(TalkLines);
                yield return Wait(Rand(3f, 5f), () => localSkip);
                if (!localSkip) BotSays(TalkLines);
                if (!localSkip) MaybeDeduceMeme(node);
                yield return Wait(talk, () => localSkip);
                if (!Alive) yield break;
                Inject(new TalkPhaseEndPacket());
                yield return Wait(0.5f);

                // ---- propositions et votes jusqu'a ce qu'une equipe passe
                int fails = 0;
                int[] team;
                while (true)
                {
                    int next = (proposer + 1) % n;
                    bool hammer = fails >= 4;
                    localSubmitted = false;
                    localPassed = false;
                    localTeam = null;
                    float selectTime = proposer == LocalSlot ? 60f : 30f;
                    Inject(new SelectPhaseStartPacket { Player = proposer, NextPlayer = next, Amount = sizes[node - 1], Duration = (int)(selectTime * 1000), Mission = node });

                    bool passed;
                    if (proposer == LocalSlot)
                    {
                        yield return Wait(selectTime, () => localSubmitted);
                        if (!Alive) yield break;
                        passed = !localSubmitted ? !hammer : localPassed;
                        team = localSubmitted && !localPassed && localTeam != null && localTeam.Length == sizes[node - 1]
                            ? localTeam
                            : BotTeam(LocalSlot, sizes[node - 1], minHacks[node - 1]);
                    }
                    else
                    {
                        // les bots choisissent leur equipe (ou passent) tout de suite ; une frame pour que l'ecran l'affiche
                        passed = !hammer && Chance(0.12);
                        team = BotTeam(proposer, sizes[node - 1], minHacks[node - 1]);
                        if (!passed) Inject(new UpdateSelectPacket { Slots = team, Submit = false });
                        yield return null;
                        if (!Alive) yield break;
                    }

                    if (passed)
                    {
                        Inject(new SelectPhaseEndPacket { Proposer = proposer, SelectedTeam = new int[0], Passed = true });
                        proposer = next;
                        yield return Wait(1f);
                        continue;
                    }

                    Inject(new SelectPhaseEndPacket { Proposer = proposer, SelectedTeam = team, Passed = false });
                    AddAdminScore(proposer, team.Any(IsHacker) ? -3f : 1.5f);
                    localVote = 0;
                    Inject(new VotePhaseStartPacket { Players = team, Duration = 30000, Proposer = proposer });
                    if (hammer && Chance(0.7)) Banter(HammerLines, Rand(0.5f, 1.5f));

                    // les bots votent tous tout de suite : on n'attend plus que le joueur
                    var votes = new Dictionary<int, bool>();
                    float voteEnd = Time.time + 30f;
                    foreach (int bot in BotSlots())
                    {
                        votes[bot] = BotVote(bot, team, hammer);
                        Inject(new VoteMadePacket { Slot = bot });
                    }
                    yield return new WaitUntil(() => !Alive || localVote != 0 || Time.time >= voteEnd);
                    yield return Wait(0.3f);
                    if (!Alive) yield break;
                    votes[LocalSlot] = localVote != 2;
                    bool dirty = team.Any(IsHacker);
                    foreach (var kv in votes)
                        AddAdminScore(kv.Key, dirty ? (kv.Value ? -2f : 2f) : (kv.Value ? 0.5f : -0.5f));

                    var votesFor = votes.Where(kv => kv.Value).Select(kv => kv.Key).OrderBy(s => s).ToArray();
                    var votesAgainst = votes.Where(kv => !kv.Value).Select(kv => kv.Key).OrderBy(s => s).ToArray();
                    bool accepted = votesFor.Length > votesAgainst.Length || hammer;
                    Inject(new VotePhaseEndPacket { VotesFor = votesFor, VotesAgainst = votesAgainst, Passed = accepted });
                    if (!accepted && Chance(0.3)) Banter(RejectedLines, Rand(0.8f, 2f));
                    yield return Wait(3f);
                    if (!Alive) yield break;
                    if (accepted) break;
                    fails++;
                    proposer = next;
                }

                // ---- mission
                localMission = 0;
                bool localOnTeam = team.Contains(LocalSlot);
                Inject(new MissionPhaseStartPacket { Mission = node, Players = team, Duration = 20000 });
                if (localOnTeam) yield return Wait(20f, () => localMission != 0);
                else yield return Wait(Rand(3f, 5f));
                if (!Alive) yield break;
                // les hackers hackent tous les noeuds, sauf de temps en temps un noeud a 2 joueurs (pour gagner la confiance)
                bool betaHacked = false; // ALPHAS : un seul Beta hacke un noeud (ils se mettent d'accord)
                int hacks = team.Count(s => IsHacker(s) && s != LocalSlot && BotHacks(s, team, secured, ref betaHacked));
                if (localMission == 2) hacks++;
                bool failed = hacks >= minHacks[node - 1];
                Inject(new MissionPhaseEndPacket { Mission = node, Failed = failed, NumHacks = hacks, Proposer = proposer });
                if (failed) hacked++; else secured++;
                foreach (int m in team) suspicion[m] = Sus(m) + (failed ? 1f : -0.4f);
                lastNode = node;
                proposer = (proposer + 1) % n;

                yield return Wait(Rand(4f, 5f));
                if (!Alive) yield break;
                // le joueur etait sur le noeud : on le lui fait remarquer
                if (localOnTeam && Chance(failed ? 0.5 : 0.3)) Banter(failed ? LocalHackedLines : LocalSecuredLines, 0f, Bot(team));
                else BotSays(failed ? HackedLines : SecuredLines);
                yield return Wait(2.5f);
                if (!Alive) yield break;
            }

            yield return Wait(1.5f);
            if (!Alive) yield break;
            if ((secured >= 3 || ForceNuke) && (Mode == ModeMainframe || Mode == ModePayload) && nukerSeat >= 0)
            {
                // MAINFRAME : les agents ont gagne, le Nuker a une chance de trouver l'Admin
                var nukeable = Enumerable.Range(0, players).Where(s => !IsHacker(s)).ToArray();
                Inject(new NukePhaseStartPacket { Nuker = nukerSeat, Amount = 1, Duration = 30000, Nukeable = nukeable, NodeNumber = lastNode });
                if (Chance(0.7)) Banter(NukeLines, Rand(0.5f, 2f), Bot(hackers));
                int target;
                if (nukerSeat == LocalSlot)
                {
                    // le joueur est le Nuker : on attend son choix (au hasard s'il ne choisit pas)
                    localNukeTarget = -1;
                    yield return Wait(30f, () => localNukeTarget >= 0);
                    if (!Alive) yield break;
                    target = localNukeTarget >= 0 ? localNukeTarget : nukeable[rng.Next(nukeable.Length)];
                }
                else
                {
                    yield return Wait(Rand(4f, 7f));
                    if (!Alive) yield break;
                    // le joueur qui se comporte le plus comme l'Admin (le plus souvent), sinon le deuxieme, parfois au hasard
                    var ranked = nukeable.OrderByDescending(s => adminScore.TryGetValue(s, out var v) ? v : 0f).ThenBy(_ => rng.Next()).ToArray();
                    double roll = rng.NextDouble();
                    target = roll < 0.7 || ranked.Length < 2 ? ranked[0] : roll < 0.9 ? ranked[1] : nukeable[rng.Next(nukeable.Length)];
                    Plugin.Log.LogInfo("Sandbox nuke scores: " + string.Join(", ", ranked.Select(s => $"{names[s]} {(adminScore.TryGetValue(s, out var v) ? v : 0f):0.#}{(s == adminSeat ? " (Admin)" : "")}").ToArray()));
                    // il hesite un peu entre ses suspects avant de choisir, comme un joueur
                    foreach (int look in ranked.Take(2).Reverse().Concat(new[] { target }))
                    {
                        Inject(new NukeUpdateSelectPacket { Slots = new[] { look }, Submit = false });
                        yield return Wait(Rand(1f, 1.8f));
                        if (!Alive) yield break;
                    }
                }
                Inject(new NukePhaseEndPacket { Nuker = nukerSeat, SelectedAgent = target, NodeNumber = lastNode });
                lastNuked = target;
                Plugin.Log.LogInfo($"Sandbox nuke: {names[nukerSeat]} nuked {names[target]} ({(target == adminSeat ? "the Admin" : "not the Admin")}).");
                yield return Wait(3f);
                if (Alive) EndGame(target == adminSeat);
                yield break;
            }
            EndGame(hacked >= 3);
        }

        private static int lastNode = 1;
        private static bool localHacker;
        private static string localRole = RoleAgent;
        private static int payloadSeat = -1, localNukeTarget = -1;
        internal static int PayloadSeat => payloadSeat;

        /// <summary>
        /// Role du joueur : celui choisi (s'il existe dans ce mode), sinon tire comme dans une vraie partie
        /// (hacker avec une chance hackers / joueurs, puis un des roles de son camp).
        /// </summary>
        private static string ResolveRole(int n, int hc)
        {
            if (ForceLocalHacker) { ForceLocalHacker = false; return RoleHacker; }
            if (LocalRole != RoleRandom && RoleAllowed(Mode, LocalRole, n)) return LocalRole;
            bool mainframe = Mode == ModeMainframe || Mode == ModePayload;
            if (rng.Next(n) < hc)
            {
                if (!mainframe) return RoleHacker;
                int r = rng.Next(hc);
                return r == 0 ? RoleNuker : r == 1 && n >= ScriptieMinPlayers ? RoleScriptie : RoleHacker;
            }
            if (!mainframe) return RoleAgent;
            int a = rng.Next(n - hc);
            return a == 0 ? RoleAdmin : a == 1 && Mode == ModePayload ? RolePayload : RoleAgent;
        }
        private static readonly HashSet<int> turnedAlpha = new HashSet<int>();

        /// <summary>Alignement d'un siege donne par le mod More Game Modes (1 Alpha, 2 Beta, 0 inconnu).</summary>
        private static int Alignment(int slot)
        {
            if (turnedAlpha.Contains(slot)) return 1;
            try
            {
                var m = HarmonyLib.AccessTools.TypeByName("MoreGamemodes.Api")?.GetMethod("Alignment");
                return m != null ? (int)m.Invoke(null, new object[] { slot }) : 0;
            }
            catch { return 0; }
        }

        /// <summary>
        /// Un bot hacker hacke-t-il ce noeud ? Hors ALPHAS : oui, sauf parfois sur un noeud a 2 (pour gagner la
        /// confiance). En ALPHAS : un Alpha hacke toujours. Un Beta securise si un Alpha est sur le noeud ; sinon il peut
        /// hacker un noeud de 3 joueurs ou plus, ou un noeud de 2 une fois 2 noeuds securises (une fois sur deux, un seul
        /// Beta par noeud), et il devient alors Alpha.
        /// </summary>
        private static bool BotHacks(int slot, int[] team, int securedSoFar, ref bool betaHacked)
        {
            if (Mode != ModeAlphas) return !(team.Length == 2 && Chance(0.35));
            int a = Alignment(slot);
            if (a == 1) return true;
            if (a == 2)
            {
                if (team.Any(o => o != slot && IsHacker(o) && Alignment(o) == 1)) return false;
                bool allowed = team.Length >= 3 || securedSoFar >= 2;
                if (!allowed || betaHacked || !Chance(0.5)) return false;
                betaHacked = true;
                turnedAlpha.Add(slot);
                return true;
            }
            return !(team.Length == 2 && Chance(0.35));
        }
        private static int lastNuked = -1;

        private static readonly string[] BotCountries =
        {
            "fr", "us", "de", "gb", "br", "es", "it", "ru", "pl", "se", "nl", "ca", "jp", "kr", "au", "mx", "ar", "tr", "ua", "ge",
        };

        public static void EndGameNow()
        {
            if (Active && Game.Active && !ended) EndGame(true);
        }

        private static GuyRole RoleOf(int slot) =>
            slot == adminSeat ? GuyRole.Admin : slot == nukerSeat ? GuyRole.Nuker : slot == scriptieSeat ? GuyRole.Scriptie
            : hackers.Contains(slot) ? GuyRole.Hacker : GuyRole.Agent;

        private static void EndGame(bool hackersWon)
        {
            ended = true;
            var roles = Enumerable.Range(0, players)
                .Select(i => new SlotRole { Slot = i, Role = RoleOf(i) })
                .ToArray();
            Inject(new GameEndPacket
            {
                Hacked = hackersWon,
                Canceled = false,
                Roles = roles,
                Hackers = hackers,
                Timeout = 60,
                PlayerIdentities = new PlayerIdentity[0],
                AfterGameLobby = "no-lobby",
            });
            if (!Quiet) PostGameBanter(hackersWon, lastNuked);
        }
    }

    // ------------------------------------------------------------------ patches du bac a sable

    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.Send))]
    internal static class Patch_SandboxSend
    {
        private static bool Prefix(IPacket msg)
        {
            if (Passing.Blocks(msg)) return false;
            if (Sandbox.Active)
            {
                Sandbox.OnSend(msg);
                return false;
            }
            return !AuthFix.Intercept(msg);
        }
    }

    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.LeaveGame))]
    internal static class Patch_SandboxLeave
    {
        private static bool Prefix()
        {
            if (!Sandbox.Active) return true;
            Features.Safe("sandbox leave", Sandbox.Disconnect);
            return false;
        }
    }

    [HarmonyPatch(typeof(DiscordController), nameof(DiscordController.SetPlaying), typeof(Map), typeof(MatchType))]
    internal static class Patch_SandboxDiscord
    {
        private static bool Prefix() => !Sandbox.Active;
    }

    /// <summary>
    /// Acces public au bac a sable pour d'autres mods (ex. le mod Payload, par reflexion) : demander une partie
    /// de test en mode MAINFRAME, connaitre les sieges et faire parler les bots.
    /// </summary>
    public static class SandboxBridge
    {
        /// <summary>Le mod Payload est charge : la fenetre de la partie de test propose le mode PAYLOAD.</summary>
        public static bool MoreGamemodesAvailable;

        public static bool Active => Sandbox.Active;
        /// <summary>Partie de test lancee en mode PAYLOAD.</summary>
        public static bool PayloadSelected => Sandbox.Active && Sandbox.Mode == Sandbox.ModePayload;
        /// <summary>Partie de test lancee en mode ALPHAS.</summary>
        public static bool AlphasSelected => Sandbox.Active && Sandbox.Mode == Sandbox.ModeAlphas;
        /// <summary>PAYLOAD : siege du Payload choisi par la partie de test (-1 : c'est le joueur, Admin, qui choisit).</summary>
        public static int PayloadSlot => Sandbox.PayloadSeat;
        public static int LocalSlot => Sandbox.LocalSeat;
        public static int FirstSlot => Sandbox.FirstSeat;
        public static int[] Hackers => Sandbox.HackerSeats;
        /// <summary>Roles MAINFRAME de la partie de test (-1 si absent).</summary>
        public static int AdminSlot => Sandbox.AdminSeat;
        public static int ScriptieSlot => Sandbox.ScriptieSeat;
        public static int NukerSlot => Sandbox.NukerSeat;
        public static int[] Bots => Sandbox.BotSeats;
        public static void BotChat(int slot, string text) => Sandbox.BotChat(slot, text);
    }
}
