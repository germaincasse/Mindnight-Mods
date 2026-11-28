using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Encadre dore a droite du menu principal, a la hauteur de COMMUNITY TOURNAMENT : la banniere du serveur Discord
    /// competitif (ses rangs), qui ouvre son invitation. Le jeu ne le montre plus.
    /// </summary>
    internal static class CompetitiveServer
    {
        public const string Invite = "https://discord.gg/ASjSASASqP";

        private static Sprite banner;

        public static void Inject(MainMenuScreen screen)
        {
            var player = screen.transform.Find("PlayerScreen");
            var left = player != null ? player.Find("pnlCommunity1") as RectTransform : null;
            if (left == null)
            {
                Plugin.Log.LogWarning("Competitive server: main menu panels not found (" + (player == null ? "no PlayerScreen" : "no pnlCommunity1") + ").");
                return;
            }
            if (player.Find("QolCompetitive") != null) return;
            var sprite = Banner();
            if (sprite == null)
            {
                Plugin.Log.LogWarning("Competitive server: banner image missing.");
                return;
            }

            // le meme cadre que les panneaux du jeu a gauche, en miroir
            var box = UIKit.Rect("QolCompetitive", player);
            box.anchorMin = box.anchorMax = left.anchorMin;
            box.pivot = left.pivot;
            box.sizeDelta = left.sizeDelta;
            box.localScale = left.localScale;
            // en miroir du panneau de gauche, a chaque image : quand le jeu le fait glisser depuis la gauche a l'ouverture
            // du menu, le notre arrive de la droite, en meme temps et a la meme vitesse
            box.anchoredPosition = new Vector2(-left.anchoredPosition.x, left.anchoredPosition.y);
            var mirror = box.gameObject.AddComponent<QolMirrorX>();
            mirror.Source = left;

            var title = UIKit.Text(box, "Title", "COMPETITIVE SERVER", 32, Theme.Hex("#FFD24A"), TextAnchor.MiddleLeft);
            title.rectTransform.Place(new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(246f, -36f), new Vector2(491f, 24f));
            title.horizontalOverflow = HorizontalWrapMode.Overflow;

            var frame = UIKit.Image(box, "Frame", PixelArt.Frame(Theme.Hex("#8A6414"), Theme.Hex("#FFE08A"), Theme.Hex("#6B4A0C")), Color.white, true);
            frame.rectTransform.Place(new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(246f, -131f), new Vector2(499f, 148f));
            var img = UIKit.Image(frame.transform, "Banner", sprite, Color.white);
            img.rectTransform.Stretch(4f, 4f, 4f, 4f);

            var b = frame.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(1.15f, 1.12f, 1f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            cb.colorMultiplier = 1.2f;
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => Application.OpenURL(Invite));
            UIKit.Tooltip(frame.gameObject, "Ranked games and tournaments");
            frame.gameObject.AddComponent<QolGoldPulse>().Target = frame;
            Plugin.Log.LogInfo("Competitive server banner added.");
        }

        private static Sprite Banner()
        {
            if (banner != null) return banner;
            using (var s = typeof(CompetitiveServer).Assembly.GetManifestResourceStream("competitive.png"))
            {
                if (s == null) return null;
                var data = new byte[s.Length];
                s.Read(data, 0, data.Length);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                ImageConversion.LoadImage(tex, data);
                tex.filterMode = FilterMode.Bilinear;
                banner = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                banner.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            return banner;
        }
    }

    /// <summary>Suit le panneau source en miroir horizontal (sa glissade d'ouverture devient la notre, depuis l'autre bord).</summary>
    public class QolMirrorX : MonoBehaviour
    {
        public RectTransform Source;

        private void LateUpdate()
        {
            if (Source == null) return;
            var rt = (RectTransform)transform;
            var p = new Vector2(-Source.anchoredPosition.x, Source.anchoredPosition.y);
            if (rt.anchoredPosition != p) rt.anchoredPosition = p;
        }
    }

    /// <summary>Le cadre dore brille doucement, pour attirer l'oeil sans clignoter.</summary>
    public class QolGoldPulse : MonoBehaviour
    {
        public Image Target;

        private void Update()
        {
            if (Target == null) return;
            float t = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.2f);
            Target.color = Color.Lerp(new Color(0.85f, 0.8f, 0.7f, 1f), Color.white, t);
        }
    }
}
