using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Tags Alpha / Beta (mode Alphas du mod More Game Modes) : la lettre grecque seule, avec un contour sombre,
    /// en degrade (or vers orange pour alpha, bleu clair vers bleu pour beta).
    /// </summary>
    internal static class AlignArt
    {
        public const int None = 0, Alpha = 1, Beta = 2;

        private static readonly string[] AlphaGlyph =
        {
            ".##..#.",
            "#..#.#.",
            "#...#..",
            "#..#.#.",
            ".##...#",
        };

        private static readonly string[] BetaGlyph =
        {
            ".##.",
            "#..#",
            "#..#",
            "###.",
            "#..#",
            "#..#",
            "###.",
            "#...",
        };

        public static readonly Color32 AlphaTop = new Color32(0xFF, 0xE8, 0x84, 0xFF);
        public static readonly Color32 AlphaBottom = new Color32(0xE8, 0x7A, 0x22, 0xFF);
        public static readonly Color32 BetaTop = new Color32(0xDC, 0xF7, 0xFF, 0xFF);
        public static readonly Color32 BetaBottom = new Color32(0x3F, 0xA6, 0xEE, 0xFF);

        private static Sprite alpha, beta;

        public static Sprite Badge(bool isAlpha)
        {
            if (isAlpha) return alpha ?? (alpha = Build(AlphaGlyph, AlphaTop, AlphaBottom, "qol_align_alpha"));
            return beta ?? (beta = Build(BetaGlyph, BetaTop, BetaBottom, "qol_align_beta"));
        }

        /// <summary>Lettre en degrade avec un contour sombre de 1 pixel, sans cadre (fond transparent).</summary>
        private static Sprite Build(string[] glyph, Color32 top, Color32 bottom, string name)
        {
            var outline = new Color32(0x0A, 0x0A, 0x0A, 0xFF);
            int gw = glyph[0].Length, gh = glyph.Length;
            int w = gw + 2, h = gh + 2;
            bool On(int x, int y) => x >= 0 && y >= 0 && x < gw && y < gh && glyph[y][x] == '#';
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int gx = x - 1, gy = y - 1;
                    Color32 c = new Color32(0, 0, 0, 0);
                    if (On(gx, gy)) c = Color32.Lerp(top, bottom, gh > 1 ? gy / (float)(gh - 1) : 0f);
                    else
                        for (int dy = -1; dy <= 1 && c.a == 0; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (On(gx + dx, gy + dy)) { c = outline; break; }
                    px[(h - 1 - y) * w + x] = c; // la texture a son origine en bas
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
                name = name,
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return s;
        }

        /// <summary>Mot en degrade, une couleur par lettre (texte riche).</summary>
        public static string Word(bool isAlpha) =>
            isAlpha ? Gradient("ALPHA", AlphaTop, AlphaBottom) : Gradient("BETA", BetaTop, BetaBottom);

        /// <summary>N'importe quel mot en degrade de a vers b, une couleur par lettre.</summary>
        public static string Gradient(string word, Color32 a, Color32 b)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                var c = Color32.Lerp(a, b, word.Length > 1 ? i / (float)(word.Length - 1) : 0f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(word[i]).Append("</color>");
            }
            return sb.ToString();
        }
    }
}
