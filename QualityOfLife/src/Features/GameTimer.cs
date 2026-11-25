using System;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Chrono de partie sous le numero de noeud, calcule depuis l'heure de debut stockee (horloge du PC). Quand l'hote a mis
    /// une limite de temps (TimeLimit), il montre aussi le temps total et une barre de progression, clignote en rouge toutes
    /// les 30 minutes, passe sur fond rouge pour les 5 dernieres minutes et clignote pour la derniere.
    /// </summary>
    internal static class GameTimer
    {
        private static readonly Color Back = Theme.Hex("#302E2C"), BackRed = Theme.Hex("#9E1B1B");
        private static readonly Color Gray = Theme.Hex("#808080"), TotalGray = Theme.Hex("#A8A8A8"), OnRed = Theme.Hex("#E8C4C4");

        private static RectTransform root, head, bar, fill;
        private static Image background;
        private static Text text, total, title;
        private static string lastText;
        private static int shownLimit;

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
            background = UIKit.Image(dash.transform, "QolGameTimer", Theme.GameSprite("whitepixel"), Back, true);
            root = background.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(x, 0f), new Vector2(150f, h));

            head = UIKit.Rect("Head", root).Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(140f, 22f));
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
            title = UIKit.Text(head, "Label", "GAME TIME", 20, Gray, TextAnchor.MiddleLeft);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;

            text = UIKit.Text(root, "Text", "--:--", 32, Theme.White, TextAnchor.MiddleCenter);
            text.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(150f, 38f));
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            total = UIKit.Text(root, "Total", "", 16, TotalGray, TextAnchor.MiddleCenter);
            total.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 7f), new Vector2(150f, 16f));
            bar = UIKit.Image(root, "Bar", null, Theme.Hex("#141312")).rectTransform;
            bar.anchorMin = Vector2.zero;
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.sizeDelta = new Vector2(0f, 5f);
            bar.anchoredPosition = Vector2.zero;
            fill = UIKit.Image(bar, "Fill", null, Theme.White).rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.offsetMin = fill.offsetMax = Vector2.zero;

            lastText = null;
            shownLimit = -1;
        }

        public static void Detach()
        {
            root = null;
            text = null;
        }

        /// <summary>Place du temps : un peu plus haut et plus petit quand la limite s'affiche en dessous.</summary>
        private static void Layout(int limit)
        {
            bool on = limit > 0;
            shownLimit = limit;
            head.anchoredPosition = new Vector2(0f, on ? -4f : -8f);
            text.fontSize = on ? 28 : 32;
            text.rectTransform.anchoredPosition = new Vector2(0f, on ? 21f : 8f);
            text.rectTransform.sizeDelta = new Vector2(150f, on ? 32f : 38f);
            total.gameObject.SetActive(on);
            bar.gameObject.SetActive(on);
            if (on) total.text = "/ " + Format(TimeSpan.FromMinutes(limit));
            else
            {
                text.color = Theme.White;
                background.color = Back;
                title.color = Gray;
            }
            UIKit.Tooltip(root.gameObject, on ? "Total game time, and the time limit set by the host. Nothing stops the game when the time runs out." : "Total game time.");
        }

        /// <summary>Couleurs et barre de la limite de temps. Tout se lit sur l'horloge : rien a retenir d'une image a l'autre.</summary>
        private static void ShowLimit(int limit)
        {
            Seconds(out double elapsed);
            double left = limit * 60.0 - elapsed;
            bool playing = Game.S.StartUtcTicks != 0 && !Game.S.Ended;

            fill.anchorMax = new Vector2(Mathf.Clamp01((float)(elapsed / (limit * 60.0))), 1f);

            bool red = left <= 300;
            if (red && playing && left > 0 && left <= 60) red = elapsed % 1.0 < 0.5; // derniere minute
            background.color = red ? BackRed : Back;
            title.color = red ? OnRed : Gray;
            total.color = red ? OnRed : TotalGray;

            // toutes les 30 minutes jouees, pendant 4 secondes
            bool blink = playing && left > 300 && elapsed >= 1800 && elapsed % 1800 < 4 && elapsed % 0.8 < 0.4;
            text.color = blink ? Theme.Hacker : Theme.White;
        }

        public static void Tick()
        {
            if (root == null || text == null) return;
            bool show = Settings.GameTimer.Value && Game.Active;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            int limit = TimeLimit.Minutes;
            if (limit != shownLimit) Layout(limit);
            if (limit > 0) ShowLimit(limit);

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
            Seconds(out double seconds);
            return Format(TimeSpan.FromSeconds(seconds));
        }

        /// <summary>Duree de la partie courante en secondes. Faux si elle n'a pas commence.</summary>
        public static bool Seconds(out double seconds)
        {
            seconds = 0;
            var s = Game.S;
            if (s == null || s.StartUtcTicks == 0) return false;
            long end = s.Ended && s.EndUtcTicks > 0 ? s.EndUtcTicks : DateTime.UtcNow.Ticks;
            seconds = Math.Max(0, end - s.StartUtcTicks) / (double)TimeSpan.TicksPerSecond;
            return true;
        }

        public static string Format(TimeSpan t)
        {
            return t.TotalHours >= 1
                ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
                : $"{t.Minutes:00}:{t.Seconds:00}";
        }
    }
}
