using System.Reflection;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Encart "GAME MODE" en haut de l'ecran, a droite du chrono : DEFAULT, BLIND HACKERS, MAINFRAME, ou PAYLOAD
    /// quand le mod Payload dit que la partie en est une (lu par reflexion : Quality Of Life marche sans lui).
    /// </summary>
    internal static class GameModeBadge
    {
        private static RectTransform root;
        private static Text text;
        private static float baseX;
        private static float nextCheck;
        private static PropertyInfo payloadProperty;
        private static bool payloadLooked;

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
        }

        public static void Detach()
        {
            root = null;
            text = null;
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
            if (text.text != mode) text.text = mode;
        }

        private static string ModeName(PlayManager pm)
        {
            var options = pm?.GameSession?.Options;
            if (options == null) return "?";
            switch (options.GameMode)
            {
                case GameMode.BlindHacker: return "BLIND HACKERS";
                case GameMode.Mainframe: return IsPayloadGame() ? "PAYLOAD" : "MAINFRAME";
                default: return "DEFAULT";
            }
        }

        private static bool IsPayloadGame()
        {
            if (!payloadLooked)
            {
                payloadLooked = true;
                payloadProperty = AccessTools.TypeByName("Payload.PayloadApi")?.GetProperty("IsPayloadGame", BindingFlags.Public | BindingFlags.Static);
            }
            try { return payloadProperty != null && (bool)payloadProperty.GetValue(null); }
            catch { return false; }
        }
    }
}
