using System.Collections.Generic;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Icones posees sur les joueurs, en 18 x 18 (affichees 2 fois plus grandes) : opinion (fond du rouge au vert), traits
    /// (dessin en couleur sur fond ardoise) et feuille de notes. AGENT et HACKER prennent les icones du jeu.
    /// </summary>
    internal static class TagArt
    {
        /// <summary>Taille d'affichage d'une icone (2 fois ses 18 pixels).</summary>
        public const float Size = 36f;

        private const int N = 18, Glyph = 14;
        private static readonly Color TraitBase = new Color32(0x3A, 0x42, 0x52, 0xFF);
        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static Sprite Opinion(int tag) => GameIcon(tag) ?? Get("opinion_" + tag, () => Badge(Tags.Get(tag).Color, OpinionGlyphs[Mathf.Clamp(tag, 1, OpinionGlyphs.Length) - 1], true));

        public static Sprite Trait(int trait) => Get("trait_" + trait, () => Badge(TraitBase, TraitGlyphs[Mathf.Clamp(trait, 0, TraitGlyphs.Length - 1)], false));

        public static Sprite Notes() => Get("notes", NotesPixels);

        private static Sprite ntfLogo, hackerLogo;

        /// <summary>
        /// Icone de camp du jeu (logo au-dessus des joueurs en fin de partie) : celle des joueurs en partie, sinon les
        /// sprites "ntf_logo" / "hacker_logo" du jeu, charges aussi au menu. Null si introuvable.
        /// </summary>
        private static Sprite GameIcon(int tag)
        {
            if (tag != Tags.Agent && tag != Tags.Hacker) return null;
            var g = Game.PM != null ? Game.PM.GuysList.Find(x => x != null) : null;
            var s = g == null ? null : tag == Tags.Agent ? g.ntfSprite : g.hackerSprite;
            if (s != null) return s;
            if (ntfLogo == null || hackerLogo == null)
                foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
                {
                    if (sp == null) continue;
                    if (ntfLogo == null && sp.name == "ntf_logo") ntfLogo = sp;
                    else if (hackerLogo == null && sp.name == "hacker_logo") hackerLogo = sp;
                }
            s = tag == Tags.Agent ? ntfLogo : hackerLogo;
            return s != null ? s : null;
        }

        private static Sprite Get(string key, System.Func<Color32[]> draw)
        {
            if (cache.TryGetValue(key, out var s) && s != null) return s;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
                name = "Qol_" + key,
            };
            tex.SetPixels32(draw());
            tex.Apply(false, false);
            s = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 50f);
            s.name = "Qol_" + key;
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            cache[key] = s;
            return s;
        }

        /// <summary>Pixel (x, y) compte depuis le haut gauche (la texture a son origine en bas).</summary>
        private static int At(int x, int y) => (N - 1 - y) * N + x;

        /// <summary>Cadre arrondi en degrade avec un lisere, puis le dessin et son ombre portee.</summary>
        private static Color32[] Badge(Color c, string[] glyph, bool tintHoles)
        {
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int dx = Mathf.Min(x, N - 1 - x), dy = Mathf.Min(y, N - 1 - y);
                    Color p;
                    if (dx + dy < 2) p = Color.clear;
                    else if (dx == 0 || dy == 0 || dx + dy == 2) p = new Color32(16, 16, 18, 255);
                    else if (dy == 1) p = Color.Lerp(c, y < N / 2 ? Color.white : Color.black, 0.45f);
                    else p = Color.Lerp(Color.Lerp(c, Color.white, 0.12f), Color.Lerp(c, Color.black, 0.22f), (y - 2) / (float)(N - 5));
                    px[At(x, y)] = p;
                }
            bool On(int x, int y) => x >= 0 && y >= 0 && x < Glyph && y < Glyph && glyph[y][x] != '.';
            Color32 shadow = Color.Lerp(c, Color.black, 0.6f), hole = Color.Lerp(c, Color.black, 0.7f);
            for (int y = 0; y < Glyph; y++)
                for (int x = 0; x < Glyph; x++)
                {
                    if (!On(x, y) || glyph[y][x] == 'k' || On(x + 1, y + 1)) continue;
                    int sx = x + 3, sy = y + 3;
                    if (sx <= N - 3 && sy <= N - 3) px[At(sx, sy)] = shadow;
                }
            for (int y = 0; y < Glyph; y++)
                for (int x = 0; x < Glyph; x++)
                    if (On(x, y)) px[At(x + 2, y + 2)] = tintHoles && glyph[y][x] == 'k' ? hole : Palette[glyph[y][x]];
            return px;
        }

        private static Color32[] NotesPixels()
        {
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                    px[At(x, y)] = Palette.TryGetValue(NotesRows[y][x], out var c) ? c : new Color32(0, 0, 0, 0);
            return px;
        }

        private static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
        {
            ['C'] = new Color32(35, 121, 196, 255),
            ['D'] = new Color32(91, 100, 114, 255),
            ['F'] = new Color32(201, 143, 99, 255),
            ['G'] = new Color32(35, 138, 43, 255),
            ['R'] = new Color32(158, 15, 23, 255),
            ['W'] = new Color32(216, 222, 230, 255),
            ['Y'] = new Color32(214, 154, 18, 255),
            ['b'] = new Color32(138, 90, 51, 255),
            ['c'] = new Color32(92, 203, 255, 255),
            ['d'] = new Color32(154, 163, 176, 255),
            ['f'] = new Color32(242, 196, 155, 255),
            ['g'] = new Color32(79, 209, 79, 255),
            ['k'] = new Color32(20, 22, 26, 255),
            ['n'] = new Color32(224, 86, 155, 255),
            ['o'] = new Color32(255, 138, 30, 255),
            ['r'] = new Color32(237, 28, 37, 255),
            ['w'] = new Color32(255, 255, 255, 255),
            ['y'] = new Color32(255, 216, 74, 255),
        };

        // dans l'ordre des numeros de Tags (1 TRUST ... 7 A BIT SUS)
        private static readonly string[][] OpinionGlyphs =
        {
            new[] // 1 : TRUST
            {
                "..............",
                "..........ww..",
                ".........wwww.",
                "........wwwwW.",
                ".......wwwwW..",
                "......wwwwW...",
                ".ww..wwwwW....",
                "wwwwwwwwW.....",
                ".wwwwwwW......",
                "..wwwwW.......",
                "...wwW........",
                "....W.........",
                "..............",
                "..............",
            },
            new[] // 2 : UNSURE
            {
                "..............",
                "....wwwwww....",
                "...wwwwwwwW...",
                "..wwwW..wwwW..",
                "..wwW....wwW..",
                ".........wwW..",
                "........wwwW..",
                ".......wwwW...",
                "......wwwW....",
                "......wwW.....",
                "..............",
                "......wwW.....",
                "......wwW.....",
                "..............",
            },
            new[] // 3 : SUSPECT
            {
                "..............",
                ".....wwww.....",
                "....wwwwwW....",
                "....wwwwwW....",
                "....wwwwwW....",
                ".....wwwW.....",
                ".....wwwW.....",
                ".....wwwW.....",
                "......wW......",
                "..............",
                "......ww......",
                ".....wwwW.....",
                "......WW......",
                "..............",
            },
            new[] // 4 : HACKER
            {
                "..............",
                "....wwwwww....",
                "...wwwwwwww...",
                "..wwwwwwwwww..",
                "..wwwwwwwwww..",
                "..wkkkwwkkkw..",
                "..wkkkwwkkkw..",
                "..wwkkwwkkWw..",
                "..WwwwkkwwWW..",
                "...WwwwwwWW...",
                "....wwwwwW....",
                "....wkwkwk....",
                "....wkwkwk....",
                "..............",
            },
            new[] // 5 : AGENT
            {
                "..............",
                ".wwwwwwwwwwww.",
                ".wwwwwkkwwwwW.",
                ".wwwwwkkwwwwW.",
                ".wwkkkkkkkkWW.",
                ".wwwkkkkkkwWW.",
                ".wwwwkkkkwwWW.",
                ".wwwkkkkkkWWW.",
                "..wwkkwwkkWW..",
                "..wwwwwwwWWW..",
                "...wwwwwWWW...",
                "....wwwWWW....",
                ".....wWWW.....",
                "......WW......",
            },
            new[] // 6 : LIKE
            {
                "..............",
                "..............",
                "..www....www..",
                ".wwwww..wwwww.",
                ".wwwwwwwwwwwW.",
                ".wwwwwwwwwwwW.",
                ".wwwwwwwwwwWW.",
                "..wwwwwwwwWW..",
                "...wwwwwwWW...",
                "....wwwwWW....",
                ".....wwWW.....",
                "......WW......",
                "..............",
                "..............",
            },
            new[] // 7 : A BIT SUS
            {
                "..............",
                "..............",
                "....wwwwww....",
                "..wwwwwwwwww..",
                ".wwwwkkkkwwww.",
                "wwwwkkkkkkwwwW",
                "wwwwkkwkkkwwwW",
                "wwwwkkkkkkwwWW",
                ".wwwwkkkkwwWW.",
                "..wwwwwwwWWW..",
                "....WWWWWW....",
                "..............",
                "..............",
                "..............",
            },
        };

        // dans l'ordre de Traits
        private static readonly string[][] TraitGlyphs =
        {
            new[] // 0 : CHAOTIC
            {
                "......o.......",
                ".o....o....o..",
                "..oo.oyo.oo...",
                "..oyoyyyoyo...",
                "...oyyyyyo....",
                "..oyyywyyyo...",
                "ooyyywwwyyyoo.",
                "..oyyywyyyo...",
                "...oyyyyyo....",
                "..oyoyyyoyo...",
                "..oo.oyo.oo...",
                ".o....o....o..",
                "......o.......",
                "..............",
            },
            new[] // 1 : SILENT
            {
                "..............",
                "..wwwwwwwwww..",
                ".wwwwwwwwwwWW.",
                ".wrrwwwwwwrrW.",
                ".wrrrwwwwrrrW.",
                ".wwrrrwwrrrWW.",
                ".wwwrrrrrrwWW.",
                ".wwwrrrrrrwWW.",
                ".wwrrrwwrrrWW.",
                ".wrrrwwwwrrrW.",
                "..rrWWWWWWrr..",
                "...wW.........",
                "..wW..........",
                "..............",
            },
            new[] // 2 : CHATTY
            {
                "..............",
                ".wwwwwwwww....",
                "wwwwwwwwwwW...",
                "wkkkkkkkkwW...",
                "wwwwwwwwwwW...",
                "wkkkkkkwwwWccc",
                "wwwwwwwwwwWccC",
                ".WWWWWWWWWcccC",
                "..wWccccccccCC",
                ".wW.ckckckccCC",
                "....ccccccccCC",
                "....cCCCCCCCC.",
                ".........cC...",
                "..........C...",
            },
            new[] // 3 : LEADER
            {
                "..............",
                "......yy......",
                ".....yrRy.....",
                "......yy......",
                ".y....yy....y.",
                "yry..yyyy..yry",
                ".yy..yyyy..yY.",
                ".yyyyyyyyyyyY.",
                ".yyyyyyyyyyYY.",
                "..yyyyyyyyYY..",
                "..ycyyrryycY..",
                "..yyyyyyyYYY..",
                "..YYYYYYYYYY..",
                "..............",
            },
            new[] // 4 : FOLLOWER
            {
                "..............",
                "...ww.www.....",
                "..wwwwwwwww...",
                ".wwwwwwwwwwkk.",
                ".wwwwwwwwwkkkk",
                "wwwwwwwwwWkwkk",
                "wwwwwwwwwWkkkk",
                ".wwwwwwwWWkkkk",
                ".wwwwwwWWW.kk.",
                "..WWWWWWWW....",
                "...kk..kk.....",
                "...kk..kk.....",
                "...kk..kk.....",
                "..............",
            },
            new[] // 5 : SMART
            {
                ".....yyyy.....",
                "....yyyyyy....",
                "...yywwyyyy...",
                "..yywyyyyyyY..",
                "..yywyyyyyyY..",
                "..yyyyYyYyyY..",
                "..yyyyYYYyYY..",
                "...yyyyYyYY...",
                "...yyyyYyYY...",
                "....yyyYYY....",
                ".....dddd.....",
                ".....DDDD.....",
                ".....dddd.....",
                "......DD......",
            },
            new[] // 6 : ROOKIE
            {
                "..............",
                "..........ggg.",
                ".gg.....ggggG.",
                "ggggg..gggggG.",
                "ggggGg.ggggGG.",
                ".ggggGggggGG..",
                "..gggGGggGG...",
                "...GGGGgG.....",
                ".....GG.......",
                "......G.......",
                "......GG......",
                ".....GG.......",
                "...bbGGbbb....",
                "..bbbbbbbbb...",
            },
            new[] // 7 : EMOTIONAL
            {
                "....yyyyyy....",
                "..yyyyyyyyyy..",
                ".yyyyyyyyyyyY.",
                ".yykkyyyykkyY.",
                "yykkkyyyykkkyY",
                "yyckyyyyyykcyY",
                "yyccyyyyyyccyY",
                "yyccyykkyyccYY",
                "yyccykkkkyccYY",
                "yyccykrrkyccYY",
                ".yccyykkyyccY.",
                ".yccyyyyyyccY.",
                "..ccyyYYYYcc..",
                "....YYYYYY....",
            },
            new[] // 8 : STUBBORN
            {
                "....dddddd....",
                "...dWWWWWdd...",
                "..dWd....dDd..",
                "..dWd....dDd..",
                "..dWd....dDd..",
                "..yyyyyyyyyy..",
                ".yyyyyyyyyyyY.",
                ".yyyyykkyyyYY.",
                ".yyyykkkkyyYY.",
                ".yyyyykkyyyYY.",
                ".yyyyykkyyyYY.",
                ".yyyyyyyyyYYY.",
                "..YYYYYYYYYY..",
                "..............",
            },
            new[] // 9 : TROLL
            {
                "....nnnnnn....",
                "..nnnnnnnnnn..",
                ".cc.ffffff.cc.",
                "cccffffffffccc",
                "ccfffffffffFcc",
                "ccfkwffffkwFcc",
                ".cfkkffffkkFc.",
                "..ffffrrfffF..",
                "..fnfrrrrfnF..",
                "..fffRrrRffF..",
                "..frffffffrF..",
                "...frrrrrrF...",
                "....fffFFF....",
                "..............",
            },
        };

        private static readonly string[] NotesRows =
        {
            "..................",
            "..kkkkkkkkkkk.....",
            ".kwwwwwwwwwwwk....",
            ".kwwwwwwwwwwwk....",
            ".kwddddddddwwkkk..",
            ".kwwwwwwwwwwkyyYk.",
            ".kwddddddwwkyyYrk.",
            ".kwwwwwwwwkyyYkk..",
            ".kwdddddwkyyYkk...",
            ".kwwwwwwkyyYkwk...",
            ".kwddddkyyYkwWk...",
            ".kwwwwwkoYkwwWk...",
            ".kwdddwkkkdwwWk...",
            ".kwwwwwwwwwwwWk...",
            ".kwddddddddwwWk...",
            ".kwwwwwwwwwwWWk...",
            ".kWWWWWWWWWWWWk...",
            "..kkkkkkkkkkkk....",
        };
    }
}
