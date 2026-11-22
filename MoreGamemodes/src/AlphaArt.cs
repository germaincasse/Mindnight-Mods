using System.Text;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Pixel art du mode Alphas : lettres grecques minuscules alpha (or vers orange) et beta (bleu clair vers bleu),
    /// en degrade vertical avec un contour sombre, et la croix noire qui bloque un bouton de mission.
    /// Les mots "Alpha" et "Beta" ont le meme degrade, lettre par lettre (texte riche).
    /// </summary>
    internal static class AlphaArt
    {
        // Traits de 2 pixels pour rester lisible en petit. '#' = lettre.
        private static readonly string[] AlphaGlyph =
        {
            "..####...##.",
            ".##..##..##.",
            "##....##.##.",
            "##.....###..",
            "##.....###..",
            "##....##.##.",
            ".##..##..##.",
            "..####....##",
        };

        private static readonly string[] BetaGlyph =
        {
            "..####..",
            ".##..##.",
            ".##..##.",
            ".##.##..",
            ".####...",
            ".##.##..",
            ".##..##.",
            ".##..##.",
            ".##.##..",
            ".####...",
            ".##.....",
            ".##.....",
        };

        public static readonly Color32 AlphaTop = new Color32(0xFF, 0xE8, 0x84, 0xFF);
        public static readonly Color32 AlphaBottom = new Color32(0xE8, 0x7A, 0x22, 0xFF);
        public static readonly Color32 BetaTop = new Color32(0xDC, 0xF7, 0xFF, 0xFF);
        public static readonly Color32 BetaBottom = new Color32(0x3F, 0xA6, 0xEE, 0xFF);
        private static readonly Color32 AlphaEdge = new Color32(0x2A, 0x16, 0x06, 0xFF);
        private static readonly Color32 BetaEdge = new Color32(0x08, 0x1C, 0x2E, 0xFF);

        private static Sprite alpha, beta, cross;

        public static Sprite Symbol(bool isAlpha)
        {
            if (isAlpha) return alpha ?? (alpha = Build(AlphaGlyph, AlphaTop, AlphaBottom, AlphaEdge, "alpha_symbol"));
            return beta ?? (beta = Build(BetaGlyph, BetaTop, BetaBottom, BetaEdge, "beta_symbol"));
        }

        /// <summary>Lettre en degrade vertical, entouree d'un contour de 1 pixel (8 voisins).</summary>
        private static Sprite Build(string[] glyph, Color32 top, Color32 bottom, Color32 edge, string name)
        {
            int gh = glyph.Length, gw = glyph[0].Length;
            int w = gw + 2, h = gh + 2;
            var px = new Color32[w * h];
            bool On(int x, int y) => x >= 0 && y >= 0 && x < gw && y < gh && glyph[y][x] == '#';
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int gx = x - 1, gy = y - 1;
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (On(gx, gy))
                    {
                        float t = gh > 1 ? gy / (float)(gh - 1) : 0f;
                        c = Color32.Lerp(top, bottom, t);
                        // petit reflet : le haut de chaque trait est un peu plus clair
                        if (!On(gx, gy - 1)) c = Color32.Lerp(c, new Color32(255, 255, 255, 255), 0.25f);
                    }
                    else
                    {
                        for (int dy = -1; dy <= 1 && c.a == 0; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (On(gx + dx, gy + dy)) { c = edge; break; }
                    }
                    px[(h - 1 - y) * w + x] = c; // la texture a son origine en bas
                }
            return Sprite(px, w, h, name);
        }

        private static Sprite struckBeta;

        /// <summary>Beta passe (Beta devenu Alpha) : la lettre beta assombrie, barree d'un trait rouge.</summary>
        public static Sprite StruckBeta()
        {
            if (struckBeta != null) return struckBeta;
            var src = Symbol(false).texture;
            int w = src.width, h = src.height;
            var px = src.GetPixels32();
            for (int i = 0; i < px.Length; i++)
                if (px[i].a > 0) px[i] = new Color32((byte)(px[i].r * 0.55f), (byte)(px[i].g * 0.55f), (byte)(px[i].b * 0.55f), px[i].a);
            var red = new Color32(0xED, 0x1C, 0x25, 0xFF);
            var dark = new Color32(0x2A, 0x06, 0x06, 0xFF);
            int mid = h / 2; // lignes de la texture, origine en bas
            for (int x = 0; x < w; x++)
            {
                px[(mid - 2) * w + x] = dark;
                px[(mid - 1) * w + x] = red;
                px[mid * w + x] = red;
                px[(mid + 1) * w + x] = dark;
            }
            return struckBeta = Sprite(px, w, h, "beta_struck");
        }

        /// <summary>Grosse croix noire (traits de 5 pixels) avec un lisere gris pour se detacher des boutons sombres.</summary>
        public static Sprite Cross()
        {
            if (cross != null) return cross;
            const int n = 20;
            var px = new Color32[n * n];
            var core = new Color32(0, 0, 0, 255);
            var rim = new Color32(0x5A, 0x5A, 0x5A, 255);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int d1 = Mathf.Abs(x - y), d2 = Mathf.Abs(x - (n - 1 - y));
                    int d = Mathf.Min(d1, d2);
                    bool inside = x >= 1 && y >= 1 && x <= n - 2 && y <= n - 2;
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (inside && d <= 2) c = core;
                    else if (d <= 3) c = rim;
                    px[y * n + x] = c;
                }
            return cross = Sprite(px, n, n, "mission_block_cross");
        }

        private static Sprite Sprite(Color32[] px, int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
                name = name,
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            var s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return s;
        }

        /// <summary>"Alpha" / "Beta" en texte riche, une couleur par lettre (degrade). plural : "Alphas" / "Betas".</summary>
        public static string Word(bool isAlpha, bool plural = false)
        {
            string word = (isAlpha ? "Alpha" : "Beta") + (plural ? "s" : "");
            Color32 a = isAlpha ? AlphaTop : BetaTop, b = isAlpha ? AlphaBottom : BetaBottom;
            var sb = new StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                var c = Color32.Lerp(a, b, word.Length > 1 ? i / (float)(word.Length - 1) : 0f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(word[i]).Append("</color>");
            }
            return sb.ToString();
        }

        /// <summary>N'importe quel texte en degrade de a vers b, une couleur par lettre (texte riche).</summary>
        public static string Gradient(string word, Color32 a, Color32 b)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                var c = Color32.Lerp(a, b, word.Length > 1 ? i / (float)(word.Length - 1) : 0f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(word[i]).Append("</color>");
            }
            return sb.ToString();
        }

        public static string Upper(bool isAlpha, bool plural = false)
        {
            string word = (isAlpha ? "ALPHA" : "BETA") + (plural ? "S" : "");
            Color32 a = isAlpha ? AlphaTop : BetaTop, b = isAlpha ? AlphaBottom : BetaBottom;
            var sb = new StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                var c = Color32.Lerp(a, b, word.Length > 1 ? i / (float)(word.Length - 1) : 0f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(word[i]).Append("</color>");
            }
            return sb.ToString();
        }
    }
}
