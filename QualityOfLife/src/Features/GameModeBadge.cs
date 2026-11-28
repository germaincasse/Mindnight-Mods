using System.Reflection;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Encart "GAME MODE" en haut de l'ecran, a droite du chrono : DEFAULT, BLIND HACKERS, MAINFRAME, ou PAYLOAD / ALPHAS
    /// quand le mod More Game Modes dit que la partie en est une (lu par reflexion : Quality Of Life marche sans lui).
    /// </summary>
    internal static class GameModeBadge
    {
        private static RectTransform root;
        private static Text text;
        private static float baseX;
        private static float nextCheck;

        public static void Attach(PlayManager pm)
        {
            var dash = pm.ui.topDashboard;
            if (dash == null) return;
            float x = 330f, h = 77f;
            if (dash.right != null && dash.right.transform is RectTransform r)
            {
                x = r.anchoredPosition.x + r.sizeDelta.x * (1f - r.pivot.x) + 10f;
                h = r.sizeDelta.y;
            }
            baseX = x;
            var bg = UIKit.Image(dash.transform, "QolGameMode", Theme.GameSprite("whitepixel"), Theme.Hex("#302E2C"), true);
            root = bg.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(x, 0f), new Vector2(190f, h));
            UIKit.Tooltip(bg.gameObject, "Game mode of this game.");

            var label = UIKit.Text(root, "Label", "GAME MODE", 20, Theme.Hex("#808080"), TextAnchor.MiddleCenter);
            label.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(180f, 22f));
            text = UIKit.Text(root, "Text", "", 28, Theme.White, TextAnchor.MiddleCenter);
            text.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(190f, 36f));
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            nextCheck = 0f;
            shownMode = null;
        }

        public static void Detach()
        {
            root = null;
            text = null;
            shownMode = null;
        }

        public static void Tick()
        {
            if (root == null || text == null) return;
            bool show = Settings.GameModeBadge.Value && Game.Active;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;

            // a droite du chrono s'il est affiche, sinon a sa place
            float x = Settings.GameTimer.Value ? baseX + 160f : baseX;
            if (!Mathf.Approximately(root.anchoredPosition.x, x)) root.anchoredPosition = new Vector2(x, 0f);

            string mode = ModeName(Game.PM);
            if (mode != shownMode)
            {
                shownMode = mode;
                text.supportRichText = true;
                text.text = Colored(mode);
                UIKit.Tooltip(root.gameObject, Rules(mode));
            }
        }

        private static string shownMode;

        /// <summary>
        /// Une couleur par mode : DEFAULT en blanc, BLIND HACKERS en rouge clair, MAINFRAME en jaune, PAYLOAD en violet
        /// clair, ALPHAS avec le degrade du mot Alpha (or vers orange).
        /// </summary>
        private static string Colored(string mode)
        {
            switch (mode)
            {
                case "BLIND HACKERS": return "<color=#FF7A7A>" + mode + "</color>";
                case "MAINFRAME": return "<color=#FFD84A>" + mode + "</color>";
                case "PAYLOAD": return "<color=#C9A0FF>" + mode + "</color>";
                case "ALPHAS": return AlignArt.Gradient(mode, AlignArt.AlphaTop, AlignArt.AlphaBottom);
                default: return mode;
            }
        }

        /// <summary>Rappel des regles du mode, dans l'infobulle de l'encart.</summary>
        private static string Rules(string mode)
        {
            const string basics = "Agents win by securing 3 nodes, hackers by hacking 3.";
            const string mainframe =
                "ADMIN (agent): knows every hacker, but not which one is the Scriptie.\n" +
                "NUKER (hacker): if the agents secure 3 nodes, nukes one agent. Nuking the Admin wins the game for the hackers.\n" +
                "SCRIPTIE (hacker, 7+ players): knows nobody, and the other hackers don't know them.";
            switch (mode)
            {
                case "DEFAULT":
                    return "DEFAULT\n" + basics + "\nHackers know each other, agents know nobody.";
                case "BLIND HACKERS":
                    return "BLIND HACKERS\n" + basics + "\nHackers don't know each other: every hacker plays alone.";
                case "MAINFRAME":
                    return "MAINFRAME\n" + basics + " Hackers know each other.\n" + mainframe;
                case "PAYLOAD":
                    return "PAYLOAD\nMAINFRAME with one more agent role.\n" +
                           "PAYLOAD (agent): sees the Admin and the Scriptie (the Nuker below 7 players), without knowing which is which.\n" +
                           basics + " Hackers know each other.\n" + mainframe;
                case "ALPHAS":
                    int n = Game.PM != null ? Game.PM.GuysList.Count : 0;
                    return "ALPHAS\nDEFAULT where every player is Alpha or Beta.\n" + basics + " Hackers know each other and each other's alignment.\n" +
                           "ALPHA hackers must hack every node they are on.\n" +
                           "BETA hackers secure. A Beta may hack only when no Alpha teammate is on the node: on a node of 3 or more players, or on a 2-player node once 2 nodes are secured. Hacking turns them Alpha for the rest of the game.\n" +
                           "Alignments are revealed at the end." + (n >= 5 && n <= 8 ? "\n" + n + " players: " + Composition(n) + "." : "");
                default:
                    return "Game mode of this game.";
            }
        }

        private static string Composition(int n) =>
            n == 5 ? "2 Alphas, 2 Betas, 1 random" : n == 6 ? "3 Alphas, 2 Betas, 1 random" : n == 7 ? "3 Alphas, 3 Betas, 1 random" : "3 Alphas, 3 Betas, 2 random";

        private static string ModeName(PlayManager pm)
        {
            var options = pm?.GameSession?.Options;
            if (options == null) return "?";
            string modded = MoreGamemodesLink.Mode;
            switch (options.GameMode)
            {
                case GameMode.BlindHacker: return "BLIND HACKERS";
                case GameMode.Mainframe: return modded == "PAYLOAD" ? "PAYLOAD" : "MAINFRAME";
                default: return modded == "ALPHAS" ? "ALPHAS" : "DEFAULT";
            }
        }
    }
}
