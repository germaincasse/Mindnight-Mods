using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace QualityOfLife
{
    /// <summary>
    /// Partie de test hors ligne : coupe la connexion, bloque tout envoi vers le serveur et injecte
    /// de faux paquets serveur dans NetworkManager.OnMessage (meme chemin qu'une vraie partie).
    /// Sert a voir les fonctionnalites du mod sans trouver 5 joueurs. F9 termine la partie.
    /// </summary>
    internal static class Sandbox
    {
        public const int MinPlayers = 5;
        public const int MaxPlayers = 10;

        public static bool Active;

        private const int LocalSlot = 0;
        private static readonly string[] BotNames = { "Hannes", "Kogsworth", "NightOwl", "Vex", "Moira", "Basil", "Juniper", "Ozzie", "Tamsin" };
        private static readonly Queue<IPacket> pending = new Queue<IPacket>();
        private static bool ended;
        private static float startedAt;
        private static int players = 7;
        private static string[] names;
        private static int[] hackers;

        public static bool CanStart => !Active && !Game.Active && NetworkManager.Instance != null
            && NetworkManager.Instance.CurrentState != NetworkState.InGame;

        /// <summary>Lance la partie de test (passer par SandboxDialog pour la confirmation).</summary>
        public static void Start(int playerCount)
        {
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
            Plugin.Log.LogInfo($"Sandbox: starting an offline test game with {players} players (nothing is sent to the server).");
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
            pending.Clear();
            if (NetworkManager.Instance != null) NetworkManager.Instance.Close();
            Plugin.Log.LogInfo("Sandbox: ended, the game will reconnect normally.");
        }

        /// <summary>Filet de securite si la scene de jeu disparait sans passer par LeaveGame.</summary>
        public static void OnGameExit() => Disconnect();

        public static void Tick()
        {
            if (!Active && Input.GetKeyDown(KeyCode.F9) && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && !InputGuard.Typing)
            {
                SandboxDialog.Open();
                return;
            }
            if (!Active || NetworkManager.Instance == null) return;
            NetworkManager.Instance.lastKeepAlive = Time.time;
            while (pending.Count > 0) Inject(pending.Dequeue());
            if (Game.Active && !ended && Time.time - startedAt > 10f && Input.GetKeyDown(KeyCode.F9) && !InputGuard.Typing) EndGame();
        }

        /// <summary>Appele a la place de NetworkManager.Send : renvoie en echo ce qui doit l'etre.</summary>
        public static void OnSend(IPacket msg)
        {
            if (msg is SendChatPacket chat)
                pending.Enqueue(new ReceiveChatPacket { Slot = LocalSlot, Message = chat.Message });
            else if (msg is RequestAnimationPacket anim)
                pending.Enqueue(new PlayAnimationPacket { Player = LocalSlot, AnimationName = anim.AnimationName });
        }

        private static void Inject(IPacket packet)
        {
            if (NetworkManager.Instance == null) return;
            NetworkManager.Instance.OnMessage(JsonUtility.ToJson(packet));
        }

        private static void Chat(int slot, string text)
        {
            if (slot > 0 && slot < players) Inject(new ReceiveChatPacket { Slot = slot, Message = text });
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

        /// <summary>Equipe de "size" joueurs consecutifs a partir de "start" (dans l'ordre des sieges).</summary>
        private static int[] Team(int start, int size) => Enumerable.Range(0, size).Select(i => (start + i) % players).ToArray();

        private static int[] Others(int[] team) => Enumerable.Range(0, players).Where(s => !team.Contains(s)).ToArray();

        private static IEnumerator Run()
        {
            int n = players;
            names = new string[n];
            names[0] = LocalName();
            for (int i = 1; i < n; i++) names[i] = BotNames[(i - 1) % BotNames.Length];
            int hc = HackerCount(n);
            hackers = Enumerable.Range(0, hc).Select(i => n - 1 - 2 * i).Where(s => s > 0).Concat(new[] { 1 }).Distinct().Take(hc).ToArray();
            var sizes = MissionSizes(n);

            Inject(new GameFoundPacket
            {
                PlayerNumber = n,
                Hacker = false,
                GuyRole = GuyRole.Agent,
                HackersAmount = hc,
                MissionInfo = sizes,
                MissionMinhacks = new[] { 1, 1, 1, n >= 7 ? 2 : 1, 1 },
                Hackers = new int[0],
                FirstPlayer = 0,
                MatchType = MatchType.Custom,
                Map = Map.SubwayNormal,
                Options = new GameOptions { MaxPlayers = n },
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
                    Skin = "skin_default",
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

            var pm = Game.PM;
            yield return new WaitForSeconds(2.5f);
            if (pm == null) yield break;
            pm.ui.pnlIntroGood.transform.parent.gameObject.SetActive(false);
            pm.ui.topDashboard.ShowStartGameState();
            pm.ui.txtStatus.text = "OFFLINE TEST GAME - chat works, F9 ends the game";
            Toast.Show("Offline test game: right-click players, try the chat, F9 ends the game.", 8f);

            Chat(1, "hi all, gl hf");
            yield return new WaitForSeconds(1.2f);
            Chat(3, "hello! who wants node 1?");
            yield return new WaitForSeconds(1.5f);
            Chat(2, names[0] + " propose me pls");
            yield return new WaitForSeconds(2f);

            // Noeud 1 : securise (propose par le joueur 1)
            var team1 = Team(0, sizes[0]);
            Node(pm, 1, 0, team1, Others(new[] { n - 1 }), new[] { n - 1 }, failed: false, hacks: 0);
            yield return new WaitForSeconds(1.5f);
            Chat(4, "clean node, nice");
            yield return new WaitForSeconds(2f);
            Chat(n - 2, "I want to go on 2");

            // Noeud 2 : une proposition refusee, puis hacke
            yield return new WaitForSeconds(2f);
            var rejected = Team(1, sizes[1]);
            Proposal(pm, 2, 1, rejected, rejected.Take(2).ToArray(), Others(rejected.Take(2).ToArray()));
            yield return new WaitForSeconds(1.5f);
            Chat(n - 1, "no " + names[2] + " on 2, sorry");
            yield return new WaitForSeconds(2f);
            var team2 = Team(2, sizes[1]).Where(s => s != hackers[0]).Take(sizes[1] - 1).Concat(new[] { hackers[0] }).ToArray();
            Node(pm, 2, 2, team2, Others(new[] { 0, 3 }), new[] { 0, 3 }, failed: true, hacks: 1);
            yield return new WaitForSeconds(1.5f);
            Chat(2, "it wasn't me!!");
            yield return new WaitForSeconds(1.5f);
            Chat(4, names[hackers[0]] + "?");

            // Noeud 3 : securise
            yield return new WaitForSeconds(3f);
            var team3 = Team(3, sizes[2]).Where(s => !hackers.Contains(s)).Concat(Team(0, n).Where(s => !hackers.Contains(s))).Distinct().Take(sizes[2]).ToArray();
            Node(pm, 3, 3, team3, Others(hackers), hackers, failed: false, hacks: 0);
            yield return new WaitForSeconds(1.5f);
            Chat(3, "2-1 for us");
        }

        private static void Proposal(PlayManager pm, int node, int proposer, int[] team, int[] votesFor, int[] votesAgainst)
        {
            if (pm == null) return;
            pm.currentMission = node;
            Inject(new SelectPhaseEndPacket { Proposer = proposer, SelectedTeam = team, Passed = false });
            Inject(new VotePhaseEndPacket { VotesFor = votesFor, VotesAgainst = votesAgainst, Passed = votesFor.Length > votesAgainst.Length });
        }

        private static void Node(PlayManager pm, int node, int proposer, int[] team, int[] votesFor, int[] votesAgainst, bool failed, int hacks)
        {
            if (pm == null) return;
            Proposal(pm, node, proposer, team, votesFor, votesAgainst);
            Inject(new MissionPhaseEndPacket { Mission = node, Failed = failed, NumHacks = hacks, Proposer = proposer });
        }

        public static void EndGameNow()
        {
            if (Active && Game.Active && !ended) EndGame();
        }

        private static void EndGame()
        {
            ended = true;
            var roles = Enumerable.Range(0, players)
                .Select(i => new SlotRole { Slot = i, Role = hackers.Contains(i) ? GuyRole.Hacker : GuyRole.Agent })
                .ToArray();
            Inject(new GameEndPacket
            {
                Hacked = true,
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
}
