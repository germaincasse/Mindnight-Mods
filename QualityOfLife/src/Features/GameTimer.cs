using System;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Chrono de partie sous le numero de noeud, calcule depuis l'heure de debut stockee.</summary>
    internal static class GameTimer
    {
        private static RectTransform root;
        private static Text text;
        private static string lastText;

        public static void Attach(PlayManager pm)
        {
            var dash = pm.ui.topDashboard;
            if (dash == null) return;

            // Encart colle a droite du panneau "NEXT PROPOSAL", meme fond que la barre du haut.
            float x = 330f, h = 77f;
            if (dash.right != null && dash.right.transform is RectTransform r)
            {
                x = r.anchoredPosition.x + r.sizeDelta.x * (1f - r.pivot.x) + 10f;
                h = r.sizeDelta.y;
            }
            var bg = UIKit.Image(dash.transform, "QolGameTimer", Theme.GameSprite("whitepixel"), Theme.Hex("#302E2C"), true);
            root = bg.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(x, 0f), new Vector2(150f, h));
            UIKit.Tooltip(bg.gameObject, "Total game time (kept across reconnections).");

            var head = UIKit.Rect("Head", root).Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(140f, 22f));
            var hl = head.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var icon = UIKit.Image(head, "Icon", PixelArt.ClockIcon(Theme.Hex("#808080")), Color.white);
            var le = icon.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 14;
            le.preferredHeight = 14;
            var label = UIKit.Text(head, "Label", "GAME TIME", 20, Theme.Hex("#808080"), TextAnchor.MiddleLeft);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            text = UIKit.Text(root, "Text", "--:--", 32, Theme.White, TextAnchor.MiddleCenter);
            text.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(150f, 38f));
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            lastText = null;
        }

        public static void Detach()
        {
            root = null;
            text = null;
        }

        public static void Tick()
        {
            if (root == null || text == null) return;
            bool show = Settings.GameTimer.Value && Game.Active;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            string s = Elapsed(out bool approx);
            if (approx) s = "~" + s;
            if (s != lastText)
            {
                text.text = s;
                lastText = s;
            }
        }

        /// <summary>Duree de la partie courante, formatee (h:mm:ss ou mm:ss).</summary>
        public static string Elapsed(out bool approx)
        {
            approx = false;
            var s = Game.S;
            if (s == null || s.StartUtcTicks == 0) return "--:--";
            approx = s.StartApprox;
            long end = s.Ended && s.EndUtcTicks > 0 ? s.EndUtcTicks : DateTime.UtcNow.Ticks;
            return Format(TimeSpan.FromTicks(Math.Max(0, end - s.StartUtcTicks)));
        }

        public static string Format(TimeSpan t)
        {
            return t.TotalHours >= 1
                ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
                : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }
}
