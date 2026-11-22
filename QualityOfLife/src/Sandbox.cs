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

        // Modes proposes dans la fenetre de la partie de test (PAYLOAD : seulement avec le mod Payload, 7 joueurs et plus)
        public const string ModeDefault = "DEFAULT", ModeBlind = "BLIND HACKER", ModeMainframe = "MAINFRAME", ModePayload = "PAYLOAD";
        public const int PayloadMinPlayers = 7;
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
        public static void Start(int playerCount, string mode = ModeDefault)
        {
            Mode = mode == ModePayload && !SandboxBridge.PayloadAvailable ? ModeMainframe : mode;
            if (Mode == ModePayload) playerCount = Mathf.Max(playerCount, PayloadMinPlayers);
            if (!CanStart)
            {
                Toast.Show("The offline test game can only be started from the main menu.");
                return;
            }
            players = Mathf.Clamp(playerCount, MinPlayers, MaxPlayers);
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
                pending.Enqueue(new ReceiveChatPacket { Slot = LocalSlot, Message = chat.Message });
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
                default: return new[] { 3, 4, 4, 5, 5 };
            }
        }

        private static int HackerCount(int n) => n <= 6 ? 2 : n <= 9 ? 3 : 4;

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
        internal static int[] BotSeats => Active ? BotSlots().ToArray() : new int[0];
        internal static void BotChat(int slot, string text) => Chat(slot, text);

        private static IEnumerable<int> BotSlots() => Enumerable.Range(0, players).Where(s => s != LocalSlot);

        private static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        private static bool Chance(double p) => rng.NextDouble() < p;
        private static int Bot(params int[] exclude)
        {
            var pool = BotSlots().Where(s => !exclude.Contains(s)).ToList();
            return pool.Count == 0 ? BotSlots().First() : pool[rng.Next(pool.Count)];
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
        /// <summary>Combien de fois un joueur a refuse une equipe avec un hacker (le Nuker s'en sert pour trouver l'Admin).</summary>
        private static readonly Dictionary<int, int> refusedHackerTeams = new Dictionary<int, int>();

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
            if (hammer) return true;
            if (bot == adminSeat) return !team.Any(IsHacker);
            if (IsHacker(bot))
            {
                var known = KnownHackers(bot);
                return team.Any(known.Contains) || Chance(0.25);
            }
            if (team.Max(s => Sus(s)) >= 1f) return Chance(0.15);
            return team.Contains(bot) ? Chance(0.9) : Chance(0.65);
        }

        // ---- skins

        /// <summary>Skin equipe par le joueur.</summary>
        private static string LocalSkin()
        {
            try
            {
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
            for (int i = 0; i < n; i++) names[i] = i == LocalSlot ? LocalName() : botNames[b++ % botNames.Length];
            int hc = HackerCount(n);
            hackers = BotSlots().OrderBy(_ => rng.Next()).Take(hc).OrderBy(s => s).ToArray();
            adminSeat = scriptieSeat = nukerSeat = -1;
            if (Mode == ModeMainframe || Mode == ModePayload)
            {
                // un Admin parmi les agents (bots), un Nuker parmi les hackers, un Scriptie a partir de 7 joueurs
                var agentBots = BotSlots().Where(s => !hackers.Contains(s)).ToList();
                if (agentBots.Count > 0) adminSeat = agentBots[rng.Next(agentBots.Count)];
                var shuffled = hackers.OrderBy(_ => rng.Next()).ToList();
                if (shuffled.Count > 0) nukerSeat = shuffled[0];
                if (n >= PayloadMinPlayers && shuffled.Count > 1) scriptieSeat = shuffled[1];
                Plugin.Log.LogInfo($"Sandbox MAINFRAME roles: Admin slot {adminSeat}, Nuker slot {nukerSeat}, Scriptie slot {scriptieSeat}.");
            }
            var sizes = MissionSizes(n);
            var minHacks = new[] { 1, 1, 1, n >= 7 ? 2 : 1, 1 };
            int first = FirstSlot;
            suspicion.Clear();
            refusedHackerTeams.Clear();
            deduceSaid = false;
            var skins = OwnedSkins();

            Inject(new GameFoundPacket
            {
                PlayerNumber = n,
                Hacker = false,
                GuyRole = GuyRole.Agent,
                HackersAmount = hc,
                MissionInfo = sizes,
                MissionMinhacks = minHacks,
                Hackers = new int[0],
                FirstPlayer = first,
                MatchType = MatchType.Custom,
                Map = Map.SubwayNormal,
                Options = new GameOptions
                {
                    MaxPlayers = n, HammerEnabled = true, SkipTalkingPhaseEnabled = true,
                    GameMode = Mode == ModeBlind ? GameMode.BlindHacker
                        : Mode == ModeMainframe || Mode == ModePayload ? GameMode.Mainframe : GameMode.Default,
                },
                VoiceChat = false,
            });
            for (int i = 0; i < n; i++)
            {
                Inject(new SpawnPlayerPacket
                {
                    Slot = i,
                    Color = i % 8, // le jeu n'a que 8 couleurs de joueurs
                    Username = names[i],
                    Female = i % 2 == 1,
                    IsLocal = i == LocalSlot,
                    Skin = i == LocalSlot ? LocalSkin() : skins[rng.Next(skins.Count)],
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
            if (Mode != ModePayload) pm.ui.pnlIntroGood.transform.parent.gameObject.SetActive(false);
            pm.ui.topDashboard.ShowStartGameState();
            Toast.Show("Offline test game: the bots play every phase with you. F9 ends the game.", 8f);

            int proposer = first, secured = 0, hacked = 0;
            for (int node = 1; node <= 5 && secured < 3 && hacked < 3; node++)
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
                        passed = !localSubmitted ? !hammer : localPassed && !hammer;
                        team = localSubmitted && !localPassed && localTeam != null && localTeam.Length == sizes[node - 1]
                            ? localTeam
                            : BotTeam(LocalSlot, sizes[node - 1], minHacks[node - 1]);
                    }
                    else
                    {
                        passed = !hammer && Chance(0.12);
                        team = BotTeam(proposer, sizes[node - 1], minHacks[node - 1]);
                        if (!passed)
                        {
                            // selection visible petit a petit, comme un vrai joueur
                            for (int k = 1; k <= team.Length; k++)
                            {
                                yield return Wait(Rand(0.6f, 1.3f));
                                if (!Alive) yield break;
                                Inject(new UpdateSelectPacket { Slots = team.Take(k).ToArray(), Submit = false });
                            }
                        }
                        yield return Wait(Rand(1f, 2f));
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
                    localVote = 0;
                    Inject(new VotePhaseStartPacket { Players = team, Duration = 30000, Proposer = proposer });

                    var votes = new Dictionary<int, bool>();
                    var order = BotSlots().OrderBy(_ => rng.Next()).ToList();
                    float voteEnd = Time.time + 30f;
                    foreach (int bot in order)
                    {
                        yield return Wait(Rand(0.3f, 1.4f));
                        if (!Alive) yield break;
                        votes[bot] = BotVote(bot, team, hammer);
                        Inject(new VoteMadePacket { Slot = bot });
                    }
                    yield return new WaitUntil(() => !Alive || localVote != 0 || Time.time >= voteEnd);
                    yield return Wait(1f);
                    if (!Alive) yield break;
                    votes[LocalSlot] = localVote != 2;
                    if (team.Any(IsHacker))
                        foreach (var kv in votes)
                            if (!kv.Value) refusedHackerTeams[kv.Key] = (refusedHackerTeams.TryGetValue(kv.Key, out var r) ? r : 0) + 1;

                    var votesFor = votes.Where(kv => kv.Value).Select(kv => kv.Key).OrderBy(s => s).ToArray();
                    var votesAgainst = votes.Where(kv => !kv.Value).Select(kv => kv.Key).OrderBy(s => s).ToArray();
                    bool accepted = votesFor.Length > votesAgainst.Length || hammer;
                    Inject(new VotePhaseEndPacket { VotesFor = votesFor, VotesAgainst = votesAgainst, Passed = accepted });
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
                int hacks = team.Count(s => IsHacker(s) && s != LocalSlot && !(team.Length == 2 && Chance(0.35)));
                if (localMission == 2) hacks++;
                bool failed = hacks >= minHacks[node - 1];
                Inject(new MissionPhaseEndPacket { Mission = node, Failed = failed, NumHacks = hacks, Proposer = proposer });
                if (failed) hacked++; else secured++;
                foreach (int m in team) suspicion[m] = Sus(m) + (failed ? 1f : -0.4f);
                lastNode = node;
                proposer = (proposer + 1) % n;

                yield return Wait(Rand(4f, 5f));
                if (!Alive) yield break;
                BotSays(failed ? HackedLines : SecuredLines);
                yield return Wait(2.5f);
                if (!Alive) yield break;
            }

            yield return Wait(1.5f);
            if (!Alive) yield break;
            if (secured >= 3 && (Mode == ModeMainframe || Mode == ModePayload) && nukerSeat >= 0)
            {
                // MAINFRAME : les agents ont gagne, le Nuker a une chance de trouver l'Admin
                var nukeable = Enumerable.Range(0, players).Where(s => !IsHacker(s)).ToArray();
                Inject(new NukePhaseStartPacket { Nuker = nukerSeat, Amount = 1, Duration = 30000, Nukeable = nukeable, NodeNumber = lastNode });
                yield return Wait(Rand(4f, 7f));
                if (!Alive) yield break;
                // plutot celui qui a le plus refuse les equipes avec un hacker (c'est ce que ferait l'Admin)
                int target = Chance(0.7)
                    ? nukeable.OrderByDescending(s => refusedHackerTeams.TryGetValue(s, out var r) ? r : 0).ThenBy(_ => rng.Next()).First()
                    : nukeable[rng.Next(nukeable.Length)];
                Inject(new NukeUpdateSelectPacket { Slots = new[] { target }, Submit = false });
                yield return Wait(2f);
                if (!Alive) yield break;
                Inject(new NukePhaseEndPacket { Nuker = nukerSeat, SelectedAgent = target, NodeNumber = lastNode });
                Plugin.Log.LogInfo($"Sandbox nuke: {names[nukerSeat]} nuked {names[target]} ({(target == adminSeat ? "the Admin" : "not the Admin")}).");
                yield return Wait(3f);
                if (Alive) EndGame(target == adminSeat);
                yield break;
            }
            EndGame(hacked >= 3);
        }

        private static int lastNode = 1;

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
        }
    }

    // ------------------------------------------------------------------ patches du bac a sable

    [HarmonyPatch(typeof(NetworkManager), nameof(NetworkManager.Send))]
    internal static class Patch_SandboxSend
    {
        private static bool Prefix(IPacket msg)
        {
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
        public static bool PayloadAvailable;

        public static bool Active => Sandbox.Active;
        /// <summary>Partie de test lancee en mode PAYLOAD.</summary>
        public static bool PayloadSelected => Sandbox.Active && Sandbox.Mode == Sandbox.ModePayload;
        public static int LocalSlot => Sandbox.LocalSeat;
        public static int FirstSlot => Sandbox.FirstSeat;
        public static int[] Hackers => Sandbox.HackerSeats;
        /// <summary>Roles MAINFRAME de la partie de test (-1 si absent).</summary>
        public static int AdminSlot => Sandbox.AdminSeat;
        public static int ScriptieSlot => Sandbox.ScriptieSeat;
        public static int[] Bots => Sandbox.BotSeats;
        public static void BotChat(int slot, string text) => Sandbox.BotChat(slot, text);
    }
}
