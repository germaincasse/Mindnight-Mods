using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.PlayStates;
using Mindnight.UI.Chat;
using Mindnight.UI.Screens;
using UnityEngine;

namespace QualityOfLife
{
    // ------------------------------------------------------------------ cycle de vie d'une partie

    [HarmonyPatch(typeof(InitGame), "StartInitGame")]
    internal static class Patch_InitGame
    {
        private static void Postfix() => Features.Safe("game init", () => Game.OnInit(PlayManager.Instance));
    }

    [HarmonyPatch(typeof(GameSession), "OnGameStart")]
    internal static class Patch_GameStart
    {
        private static void Postfix() => Features.Safe("game start", Game.OnGameStart);
    }

    [HarmonyPatch(typeof(GameSession), "OnMatchUpdate")]
    internal static class Patch_MatchUpdate
    {
        private static void Prefix(MatchUpdatePacket packet)
        {
            Features.Safe("replay rules", () => Tournament.OnMatchUpdate(packet));
            Features.Safe("replay begin", () => ChatFeature.BeginReplay(packet));
        }

        private static void Postfix(MatchUpdatePacket packet)
        {
            Features.Safe("replay end", ChatFeature.EndReplay);
            Features.Safe("match update", () => Game.OnMatchUpdate(packet));
            Features.Safe("hammer history", Hammer.FromHistory);
        }

        private static Exception Finalizer(Exception __exception)
        {
            ChatFeature.EndReplay();
            return __exception;
        }
    }

    [HarmonyPatch(typeof(PlayManager), "OnGameEnd")]
    internal static class Patch_GameEnd
    {
        private static void Postfix(GameEndPacket gameEnd)
        {
            Features.Safe("game end", () => Game.OnGameEnd(gameEnd));
            Features.Safe("time limit end", () => TimeLimit.OnGameEnd(gameEnd));
            Features.Safe("flags end", () => CountryFlags.OnGameEnd(gameEnd));
        }
    }

    [HarmonyPatch(typeof(PlayManager), "OnDestroy")]
    internal static class Patch_PlayManagerDestroy
    {
        private static void Prefix() => Features.Safe("game exit", Game.OnExit);

        private static void Postfix() => Features.Safe("sandbox exit", Sandbox.OnGameExit);
    }

    /// <summary>Partie abandonnee depuis le menu : on ne pourra plus y revenir, il n'en reste rien.</summary>
    [HarmonyPatch(typeof(Matchmaking), "AbandonMatch")]
    internal static class Patch_AbandonMatch
    {
        private static void Postfix() => Features.Safe("abandon", Store.DeleteFile);
    }

    // ------------------------------------------------------------------ hammer

    [HarmonyPatch(typeof(PlayManager), "OnSelectPhaseStart")]
    internal static class Patch_SelectPhaseStart
    {
        private static void Postfix(SelectPhaseStartPacket packet) => Features.Safe("hammer select", () => Hammer.OnSelectPhaseStart(packet));
    }

    [HarmonyPatch(typeof(PlayManager), "OnTalkingPhaseStart")]
    internal static class Patch_TalkingPhaseStart
    {
        private static void Postfix() => Features.Safe("hammer talk", Hammer.OnTalkingPhaseStart);
    }

    // ------------------------------------------------------------------ chat

    [HarmonyPatch(typeof(PlayManager), "OnChatReceived")]
    internal static class Patch_ChatReceived
    {
        /// <summary>Message code de QoL (regles de tournoi) : lu ici, jamais affiche.</summary>
        private static bool Prefix(ReceiveChatPacket chatPacket)
        {
            bool coded = false;
            Features.Safe("tournament chat", () => coded = Tournament.OnChat(chatPacket));
            if (coded) return false;
            ChatFeature.PendingSlot = chatPacket != null ? chatPacket.Slot : -1;
            return true;
        }

        private static Exception Finalizer(Exception __exception)
        {
            ChatFeature.PendingSlot = -1;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(ChatLog), nameof(ChatLog.Print))]
    internal static class Patch_ChatPrint
    {
        private static void Postfix(ChatLog __instance, string from, string message, RectTransform __result) =>
            Features.Safe("chat line", () => ChatFeature.OnPrint(__instance, from, message, __result));
    }

    // ------------------------------------------------------------------ noeuds

    [HarmonyPatch(typeof(NodeDisplay), nameof(NodeDisplay.LoadFromGameSession))]
    internal static class Patch_NodeDisplay
    {
        private static void Postfix()
        {
            Features.Safe("node pips", NodePips.Refresh);
            Features.Safe("popup nodes", NotesPopup.Refresh);
        }
    }

    // ------------------------------------------------------------------ menus

    [HarmonyPatch(typeof(MainMenuScreen), "Start")]
    internal static class Patch_MainMenu
    {
        private static void Postfix(MainMenuScreen __instance) => Features.Safe("main menu button", () => MenuButtons.InjectMainMenu(__instance));
    }

    // ------------------------------------------------------------------ raccourcis clavier du jeu

    /// <summary>Saute l'Update des scripts qui lisent le clavier quand on tape dans un champ du mod.</summary>
    [HarmonyPatch]
    internal static class Patch_InputGuard
    {
        private static readonly Type[] Targets =
        {
            typeof(PlayManager),
            typeof(ChatControl),
            typeof(MissionPhasePanel),
            typeof(TalkingPhase),
            typeof(ButtonOptionalFill),
            typeof(SettingsScreen),
            typeof(ExitPanel),
            typeof(MainMenuScreen),
            typeof(CustomGameScreen),
            typeof(HowToPlayScreen),
            typeof(JoinGamePopup),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var t in Targets)
            {
                var m = AccessTools.Method(t, "Update");
                if (m != null && m.DeclaringType == t) yield return m;
            }
        }

        private static bool Prefix(MonoBehaviour __instance) => !InputGuard.BlockGame(__instance);
    }
}
