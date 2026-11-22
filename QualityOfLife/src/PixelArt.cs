using System.Collections.Generic;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Sprites pixel art generes a l'execution (pastilles, badges de tags, cadres, icones).
    /// 1 texel = 2 unites de canvas (PPU 50 pour un canvas a 100 unites de reference).
    /// </summary>
    internal static class PixelArt
    {
        private const float Ppu = 50f;
        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        public static readonly Color32 Outline = new Color32(20, 20, 20, 255);

        public static Sprite Build(string key, string[] rows, Dictionary<char, Color32> palette, Vector4 border = default(Vector4))
        {
            if (cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int h = rows.Length;
            int w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Qol_" + key,
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    char c = x < row.Length ? row[x] : '.';
                    px[y * w + x] = palette.TryGetValue(c, out var col) ? col : Clear;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);

            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect, border);
            sprite.name = "Qol_" + key;
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            cache[key] = sprite;
            return sprite;
        }

        private static Color32 C(Color c) => (Color32)c;

        private static Color32 Lerp(Color a, Color b, float t) => (Color32)Color.Lerp(a, b, t);

        // ---------------------------------------------------------------- pastille joueur (8x8)

        private static readonly string[] PipRows =
        {
            "..oooo..",
            ".ohhffo.",
            "ohhffffo",
            "ohfffffo",
            "offffffo",
            "offffsso",
            ".offsso.",
            "..oooo..",
        };

        public static Sprite Pip(Color color)
        {
            var pal = new Dictionary<char, Color32>
            {
                ['o'] = Outline,
                ['f'] = C(color),
                ['h'] = Lerp(color, Color.white, 0.5f),
                ['s'] = Lerp(color, Color.black, 0.35f),
            };
            return Build("pip_" + ColorUtility.ToHtmlStringRGB(color), PipRows, pal);
        }

        // ---------------------------------------------------------------- badges de tags (9x9)

        private static readonly string[][] TagGlyphs =
        {
            new[] // 0 : effacer
            {
                ".ooooooo.",
                "offfffffo",
                "offfffffo",
                "offfffffo",
                "ofgggggfo",
                "offfffffo",
                "offfffffo",
                "offfffffo",
                ".ooooooo.",
            },
            new[] // 1 : confiance (coche)
            {
                ".ooooooo.",
                "offfffffo",
                "offffffgo",
                "offfffgfo",
                "ogfffgffo",
                "ofgfgfffo",
                "offgffffo",
                "offfffffo",
                ".ooooooo.",
            },
            new[] // 2 : incertain (?)
            {
                ".ooooooo.",
                "offgggffo",
                "ofgfffgfo",
                "offfffgfo",
                "offffgffo",
                "offfgfffo",
                "offfffffo",
                "offfgfffo",
                ".ooooooo.",
            },
            new[] // 3 : suspect (!)
            {
                ".ooooooo.",
                "offfgfffo",
                "offfgfffo",
                "offfgfffo",
                "offfgfffo",
                "offfffffo",
                "offfgfffo",
                "offfffffo",
                ".ooooooo.",
            },
            new[] // 4 : hacker (X)
            {
                ".ooooooo.",
                "offfffffo",
                "ofgfffgfo",
                "offgfgffo",
                "offfgfffo",
                "offgfgffo",
                "ofgfffgfo",
                "offfffffo",
                ".ooooooo.",
            },
        };

        public static Sprite TagBadge(int tag)
        {
            var info = Tags.Get(tag);
            var pal = new Dictionary<char, Color32>
            {
                ['o'] = Outline,
                ['f'] = C(info.Color),
                ['g'] = new Color32(255, 255, 255, 255),
            };
            return Build("tag_" + tag, TagGlyphs[Mathf.Clamp(tag, 0, TagGlyphs.Length - 1)], pal);
        }

        // ---------------------------------------------------------------- cadre 9-slice

        private static readonly string[] FrameRows =
        {
            ".kkkkkk.",
            "kllllllk",
            "klffffmk",
            "klffffmk",
            "klffffmk",
            "klffffmk",
            "kmmmmmmk",
            ".kkkkkk.",
        };

        public static Sprite Frame(Color fill, Color light, Color dark)
        {
            var pal = new Dictionary<char, Color32>
            {
                ['k'] = new Color32(10, 10, 10, 255),
                ['l'] = C(light),
                ['m'] = C(dark),
                ['f'] = C(fill),
            };
            string key = "frame_" + ColorUtility.ToHtmlStringRGBA(fill) + ColorUtility.ToHtmlStringRGB(light);
            return Build(key, FrameRows, pal, new Vector4(2, 2, 2, 2));
        }

        public static Sprite PanelFrame() => Frame(Theme.Hex("#262626F5"), Theme.Hex("#6B6B6B"), Theme.Hex("#141414"));

        public static Sprite InputFrame() => Frame(Theme.Hex("#141414F0"), Theme.Hex("#0A0A0A"), Theme.Hex("#4A4A4A"));

        // ---------------------------------------------------------------- case a cocher (10x10)

        private static readonly string[] CheckOffRows =
        {
            ".bbbbbbbb.",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            ".bbbbbbbb.",
        };

        private static readonly string[] CheckOnRows =
        {
            ".bbbbbbbb.",
            "bddddddddb",
            "bdddddddgb",
            "bddddddggb",
            "bgddddggdb",
            "bggddggddb",
            "bdggggdddb",
            "bddggddddb",
            "bddddddddb",
            ".bbbbbbbb.",
        };

        public static Sprite Checkbox(bool on)
        {
            var pal = new Dictionary<char, Color32>
            {
                ['b'] = new Color32(138, 138, 138, 255),
                ['d'] = new Color32(26, 26, 26, 255),
                ['g'] = new Color32(61, 209, 61, 255),
            };
            return Build(on ? "check_on" : "check_off", on ? CheckOnRows : CheckOffRows, pal);
        }

        // ---------------------------------------------------------------- icones

        private static readonly string[] FolderRows =
        {
            "................",
            "..kkkkk.........",
            ".kyyyyyk........",
            ".kyyyyyykkkkkkk.",
            ".kyyyyyyyyyyyyyk",
            ".kyyyyyyyyyyyyyk",
            ".kkkkkkkkkkkkkkk",
            ".kYYYYYYYYYYYYYk",
            ".kYYYYYYYYYYYYYk",
            ".kYYYrrrrrrrYYYk",
            ".kYYYYYYYYYYYYYk",
            ".kYYYYYYYYYYYYYk",
            ".kkkkkkkkkkkkkkk",
            "................",
            "................",
            "................",
        };

        public static Sprite FolderIcon()
        {
            var pal = new Dictionary<char, Color32>
            {
                ['k'] = new Color32(46, 46, 46, 255),
                ['y'] = new Color32(184, 135, 58, 255),
                ['Y'] = new Color32(227, 185, 100, 255),
                ['r'] = new Color32(192, 57, 43, 255),
            };
            return Build("icon_folder", FolderRows, pal);
        }

        // Icone du mod : "QoL" en lettres blanches avec le decalage rouge / cyan du logo MINDNIGHT,
        // et un contour sombre pour rester lisible sur les boutons clairs comme sur fond noir.
        private static readonly string[] QolGlyph =
        {
            ".###.......#...",
            "#...#......#...",
            "#...#..##..#...",
            "#...#.#..#.#...",
            "#.#.#.#..#.#...",
            "#..#..#..#.#...",
            ".##.#..##..####",
        };

        public static readonly Dictionary<char, Color32> QolPalette = new Dictionary<char, Color32>
        {
            ['w'] = new Color32(255, 255, 255, 255),
            ['r'] = new Color32(237, 28, 37, 255),
            ['c'] = new Color32(0, 200, 235, 255),
            ['k'] = new Color32(24, 24, 24, 255),
        };

        /// <summary>Taille de l'icone en texels (34 x 18) : l'afficher a un multiple entier pour garder des pixels nets.</summary>
        public static readonly Vector2 QolIconSize = new Vector2(34f, 18f);

        public static Sprite QolIcon()
        {
            const int s = 2, pad = 2;
            int gw = QolGlyph[0].Length, gh = QolGlyph.Length;
            int w = gw * s + pad * 2, h = gh * s + pad * 2;
            bool Letter(int x, int y)
            {
                x -= pad;
                y -= pad;
                if (x < 0 || y < 0 || x >= gw * s || y >= gh * s) return false;
                return QolGlyph[y / s][x / s] == '#';
            }
            // Exterieur des lettres (remplissage depuis les bords) : le decalage de couleur ne s'applique que la,
            // l'interieur des boucles reste sombre pour que les lettres restent lisibles.
            var outside = new bool[h, w];
            var stack = new Stack<Vector2Int>();
            for (int x = 0; x < w; x++) { stack.Push(new Vector2Int(x, 0)); stack.Push(new Vector2Int(x, h - 1)); }
            for (int y = 0; y < h; y++) { stack.Push(new Vector2Int(0, y)); stack.Push(new Vector2Int(w - 1, y)); }
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                if (p.x < 0 || p.y < 0 || p.x >= w || p.y >= h || outside[p.y, p.x] || Letter(p.x, p.y)) continue;
                outside[p.y, p.x] = true;
                stack.Push(new Vector2Int(p.x + 1, p.y));
                stack.Push(new Vector2Int(p.x - 1, p.y));
                stack.Push(new Vector2Int(p.x, p.y + 1));
                stack.Push(new Vector2Int(p.x, p.y - 1));
            }
            var grid = new char[h, w];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    grid[y, x] = Letter(x, y) ? 'w' : !outside[y, x] ? 'k' : Letter(x + 1, y) ? 'r' : Letter(x - 1, y) ? 'c' : '.';
            var rows = new string[h];
            for (int y = 0; y < h; y++)
            {
                var line = new char[w];
                for (int x = 0; x < w; x++)
                {
                    char c = grid[y, x];
                    if (c == '.')
                    {
                        for (int dy = -1; dy <= 1 && c == '.'; dy++)
                            for (int dx = -1; dx <= 1 && c == '.'; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx >= 0 && ny >= 0 && nx < w && ny < h && grid[ny, nx] != '.') c = 'k';
                            }
                    }
                    line[x] = c;
                }
                rows[y] = new string(line);
            }
            return Build("icon_qol_glitch", rows, QolPalette);
        }

        // Marteau de secours si le sprite "emoji_hammer" du jeu est introuvable.
        private static readonly string[] HammerRows =
        {
            "..kkkkkkk..",
            ".kgggggggk.",
            ".kgwwwwggk.",
            ".kgggggggk.",
            "..kkkbkkk..",
            "....kbk....",
            "....kbk....",
            "....kbk....",
            "....kbk....",
            "....kbk....",
            ".....k.....",
        };

        public static Sprite HammerIcon()
        {
            var pal = new Dictionary<char, Color32>
            {
                ['k'] = new Color32(30, 30, 30, 255),
                ['g'] = new Color32(150, 155, 160, 255),
                ['w'] = new Color32(225, 228, 232, 255),
                ['b'] = new Color32(160, 105, 55, 255),
            };
            return Build("icon_hammer", HammerRows, pal);
        }

        // Rond blanc a contour sombre, teinte via Image.color (noeuds dans la fenetre d'un joueur).
        private static readonly string[] CircleRows =
        {
            "....kkkkkk....",
            "..kkwwwwwwkk..",
            ".kwwwwwwwwwwk.",
            ".kwwwwwwwwwwk.",
            "kwwwwwwwwwwwwk",
            "kwwwwwwwwwwwwk",
            "kwwwwwwwwwwwwk",
            "kwwwwwwwwwwwwk",
            "kwwwwwwwwwwwwk",
            "kwwwwwwwwwwwwk",
            ".kwwwwwwwwwwk.",
            ".kwwwwwwwwwwk.",
            "..kkwwwwwwkk..",
            "....kkkkkk....",
        };

        public static Sprite Circle()
        {
            var pal = new Dictionary<char, Color32>
            {
                ['k'] = new Color32(20, 20, 20, 255),
                ['w'] = new Color32(255, 255, 255, 255),
            };
            return Build("circle", CircleRows, pal);
        }

        private static readonly string[] CloseRows =
        {
            "g.....g",
            ".g...g.",
            "..g.g..",
            "...g...",
            "..g.g..",
            ".g...g.",
            "g.....g",
        };

        public static Sprite CloseIcon()
        {
            var pal = new Dictionary<char, Color32> { ['g'] = new Color32(230, 230, 230, 255) };
            return Build("icon_close", CloseRows, pal);
        }

        private static readonly string[] ClockRows =
        {
            "..ggg..",
            ".g.g.g.",
            "g..g..g",
            "g..gg.g",
            "g.....g",
            ".g...g.",
            "..ggg..",
        };

        private static readonly string[] KofiRows =
        {
            "................",
            ".wwwwwwwwwww....",
            ".wwwwwwwwwwwwww.",
            ".wwwrrwrrwww..w.",
            ".wwrrrrrrrww..w.",
            ".wwrrrrrrrww..w.",
            ".wwwrrrrrwwwwww.",
            ".wwwwrrrwwww....",
            ".wwwwwrwwwww....",
            "..wwwwwwwww.....",
            "...wwwwwww......",
            "................",
        };

        public static readonly Color KofiRed = new Color32(255, 94, 91, 255);

        private static Sprite kofiLogo;

        /// <summary>Logo Ko-fi officiel (PNG embarque dans la DLL, fond transparent).</summary>
        public static Sprite KofiLogo()
        {
            if (kofiLogo != null) return kofiLogo;
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("kofi.png"))
            {
                if (s == null) return KofiCup();
                var data = new byte[s.Length];
                s.Read(data, 0, data.Length);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                ImageConversion.LoadImage(tex, data);
                tex.filterMode = FilterMode.Bilinear;
                kofiLogo = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                kofiLogo.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            return kofiLogo;
        }

        /// <summary>Tasse Ko-fi : tasse blanche, coeur de la couleur du fond.</summary>
        public static Sprite KofiCup()
        {
            var pal = new Dictionary<char, Color32>
            {
                ['w'] = new Color32(255, 255, 255, 255),
                ['r'] = (Color32)KofiRed,
            };
            return Build("icon_kofi", KofiRows, pal);
        }

        public static Sprite ClockIcon(Color color)
        {
            var pal = new Dictionary<char, Color32> { ['g'] = C(color) };
            return Build("icon_clock_" + ColorUtility.ToHtmlStringRGB(color), ClockRows, pal);
        }
    }
}
