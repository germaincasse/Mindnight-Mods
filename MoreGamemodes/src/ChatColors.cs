using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.UI.Chat;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Coloration automatique des chats, comme le jeu le fait pour "agent", "admin", "hacker" et les pseudos (dans
    /// toutes les parties, quel que soit le mode) : "Alpha(s)" en degrade or vers orange, "Beta(s)" en degrade bleu,
    /// "Payload(s)" en vert. Entre crochets, "[ALPHAS]" et "[PAYLOAD]" sont les prefixes des messages du mod (le nom du
    /// mode, comme un message systeme) : le mot en violet, les crochets en blanc.
    /// Chat de la partie et chat du lobby custom. Le jeu vide ses regles au debut de chaque partie : on remet les
    /// notres si besoin.
    /// </summary>
    internal static class ChatColors
    {
        private const string NotInBrackets = @"(?<!\[)";
        private const string NoBracketAfter = @"(?!\])";

        public const string ModeTagColor = "#A970FF";
        private static readonly Regex modeTag = new Regex(@"\[(ALPHAS|PAYLOAD)\]");

        private static FindReplacePair alpha, beta, payload, tag;

        /// <summary>Messages locaux du mod (pas passes par les regles du chat) : meme violet pour le nom du mode.</summary>
        public static string TagModes(string text) => modeTag.Replace(text, "[<color=" + ModeTagColor + ">$1</color>]");

        private static float next;

        public static void Tick()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            var pm = PlayManager.Instance;
            if (pm != null && pm.ui != null && pm.ui.ChatControl != null) EnsureAll(pm.ui.ChatControl);
            var lobby = Lobby.Screen;
            if (lobby != null && lobby.isActiveAndEnabled)
            {
                var chat = Traverse.Create(lobby).Field("lobbyChat").GetValue<ChatControl>();
                if (chat != null) EnsureAll(chat);
            }
        }

        private static void EnsureAll(ChatControl chat)
        {
            var pairs = Traverse.Create(chat).Field("priorityRegex").Field("findPairs").GetValue<List<FindReplacePair>>();
            if (pairs == null) return;
            // crochets compris dans le motif : le jeu reapplique la regle sur le seul texte trouve (un lookbehind y echouerait)
            Ensure(chat, pairs, tag ?? (tag = new FindReplacePair(@"\[(ALPHAS|PAYLOAD)\]", "[<color=" + ModeTagColor + ">$1</color>]", RegexOptions.None, 200)));
            Ensure(chat, pairs, alpha ?? (alpha = Gradient("alpha", AlphaArt.AlphaTop, AlphaArt.AlphaBottom)));
            Ensure(chat, pairs, beta ?? (beta = Gradient("beta", AlphaArt.BetaTop, AlphaArt.BetaBottom)));
            Ensure(chat, pairs, payload ?? (payload = new FindReplacePair(NotInBrackets + @"\bpayloads?\b" + NoBracketAfter,
                PriorityRegex.ColorReplacePatternHex("#1DA61D"), RegexOptions.IgnoreCase, 200)));
        }

        private static void Ensure(ChatControl chat, List<FindReplacePair> pairs, FindReplacePair pair)
        {
            if (!pairs.Contains(pair)) chat.AddFindReplacePattern(pair);
        }

        /// <summary>Un mot (et son pluriel) colore lettre par lettre, en gardant les majuscules tapees par le joueur.</summary>
        private static FindReplacePair Gradient(string word, Color32 top, Color32 bottom)
        {
            var find = new System.Text.StringBuilder(NotInBrackets + @"\b");
            var replace = new System.Text.StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                find.Append('(').Append(word[i]).Append(')');
                var c = Color32.Lerp(top, bottom, word.Length > 1 ? i / (float)(word.Length - 1) : 0f);
                replace.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append('$').Append(i + 1);
                if (i == word.Length - 1) replace.Append("${").Append(word.Length + 1).Append('}'); // le "s" du pluriel
                replace.Append("</color>");
            }
            find.Append(@"(s?)\b" + NoBracketAfter);
            return new FindReplacePair(find.ToString(), replace.ToString(), RegexOptions.IgnoreCase, 200);
        }
    }
}
