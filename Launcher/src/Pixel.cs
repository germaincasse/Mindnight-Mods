using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MindnightModsLauncher
{
    /// <summary>Police Munro embarquee (celle de MINDNIGHT) et petits dessins pixel art.</summary>
    internal static class Pixel
    {
        private static PrivateFontCollection fonts;
        private static readonly Dictionary<float, Font> cache = new Dictionary<float, Font>();

        public static readonly Color Bg = Color.FromArgb(20, 20, 20);
        public static readonly Color Panel = Color.FromArgb(225, 30, 29, 28);
        public static readonly Color Light = Color.FromArgb(107, 107, 107);
        public static readonly Color Dark = Color.FromArgb(10, 10, 10);
        public static readonly Color Text = Color.FromArgb(240, 240, 240);
        public static readonly Color TextGray = Color.FromArgb(150, 150, 150);
        public static readonly Color TextDim = Color.FromArgb(105, 105, 105);
        public static readonly Color Agent = Color.FromArgb(61, 209, 61);
        public static readonly Color Hacker = Color.FromArgb(237, 28, 37);
        public static readonly Color Warn = Color.FromArgb(230, 190, 40);
        public static readonly Color Link = Color.FromArgb(0, 166, 246);
        public static readonly Color Kofi = Color.FromArgb(255, 94, 91);

        public static Font Font(float px)
        {
            if (cache.TryGetValue(px, out var f)) return f;
            if (fonts == null) LoadFont();
            f = fonts.Families.Length > 0
                ? new Font(fonts.Families[0], px, FontStyle.Regular, GraphicsUnit.Pixel)
                : new Font("Consolas", px * 0.8f, FontStyle.Regular, GraphicsUnit.Pixel);
            cache[px] = f;
            return f;
        }

        private static void LoadFont()
        {
            fonts = new PrivateFontCollection();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("MUNRO.ttf"))
                {
                    var data = new byte[s.Length];
                    s.Read(data, 0, data.Length);
                    // GDI+ lit la police directement en memoire : on ne libere jamais ce bloc.
                    IntPtr mem = Marshal.AllocCoTaskMem(data.Length);
                    Marshal.Copy(data, 0, mem, data.Length);
                    fonts.AddMemoryFont(mem, data.Length);
                }
            }
            catch { }
        }

        public static void Setup(Graphics g)
        {
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        }

        public static void Fill(Graphics g, Color c, float x, float y, float w, float h)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
        }

        /// <summary>Cadre biseaute facon MINDNIGHT : contour sombre, lumiere en haut a gauche, ombre en bas a droite.</summary>
        public static void Frame(Graphics g, RectangleF r, Color fill, Color light, Color shade, float t = 2f)
        {
            Fill(g, Dark, r.X, r.Y, r.Width, r.Height);
            Fill(g, fill, r.X + t, r.Y + t, r.Width - 2 * t, r.Height - 2 * t);
            Fill(g, light, r.X + t, r.Y + t, r.Width - 2 * t, t);
            Fill(g, light, r.X + t, r.Y + t, t, r.Height - 2 * t);
            Fill(g, shade, r.X + t, r.Bottom - 2 * t, r.Width - 2 * t, t);
            Fill(g, shade, r.Right - 2 * t, r.Y + t, t, r.Height - 2 * t);
        }

        public static void Pattern(Graphics g, string[] rows, Dictionary<char, Color> pal, float x, float y, float px)
        {
            for (int j = 0; j < rows.Length; j++)
            {
                string row = rows[j];
                for (int i = 0; i < row.Length; i++)
                {
                    if (pal.TryGetValue(row[i], out var c))
                        Fill(g, c, x + i * px, y + j * px, px, px);
                }
            }
        }

        // Meme format pour mesurer et dessiner (espaces finaux compris), sinon les textes juxtaposes se chevauchent.
        private static readonly StringFormat Fmt = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap,
        };

        public static void DrawText(Graphics g, string s, float size, Color c, float x, float y, bool shadow = true)
        {
            var f = Font(size);
            if (shadow)
                using (var sb = new SolidBrush(Color.FromArgb(200, 0, 0, 0))) g.DrawString(s, f, sb, x + 2, y + 2, Fmt);
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, Fmt);
        }

        public static SizeF Measure(Graphics g, string s, float size) => g.MeasureString(s, Font(size), PointF.Empty, Fmt);

        public static void DrawTextCentered(Graphics g, string s, float size, Color c, RectangleF r, bool shadow = false)
        {
            var sz = Measure(g, s, size);
            DrawText(g, s, size, c, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f, shadow);
        }

        /// <summary>Coupe un texte en lignes, mot par mot, qui tiennent dans maxW.</summary>
        public static List<string> Wrap(Graphics g, string text, float size, float maxW)
        {
            var lines = new List<string>();
            string line = "";
            foreach (var word in text.Split(' '))
            {
                string attempt = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Measure(g, attempt, size).Width > maxW) { lines.Add(line); line = word; }
                else line = attempt;
            }
            if (line.Length > 0) lines.Add(line);
            return lines;
        }

        /// <summary>Raccourcit un texte trop large pour maxW (il se termine alors par "...").</summary>
        public static string Ellipsize(Graphics g, string text, float size, float maxW)
        {
            if (string.IsNullOrEmpty(text) || Measure(g, text, size).Width <= maxW) return text;
            for (int n = text.Length - 1; n > 0; n--)
            {
                string s = text.Substring(0, n).TrimEnd() + "...";
                if (Measure(g, s, size).Width <= maxW) return s;
            }
            return "...";
        }

        // ------------------------------------------------------------------ motifs

        public static readonly string[] KofiCup =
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

        public static readonly string[] CheckOn =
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

        /// <summary>Une partie seulement des cases est cochee.</summary>
        public static readonly string[] CheckSome =
        {
            ".bbbbbbbb.",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            "bdggggggdb",
            "bdggggggdb",
            "bddddddddb",
            "bddddddddb",
            "bddddddddb",
            ".bbbbbbbb.",
        };

        public static readonly string[] CheckOff =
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

        public static readonly string[] Close =
        {
            "g.....g",
            ".g...g.",
            "..g.g..",
            "...g...",
            "..g.g..",
            ".g...g.",
            "g.....g",
        };

        public static readonly string[] Minimize =
        {
            ".......",
            ".......",
            ".......",
            ".......",
            ".......",
            "ggggggg",
            "ggggggg",
        };

        public static readonly string[] Folder =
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

        public static readonly string[] Qol =
        {
            "................",
            "................",
            "...kkk...kkk..y.",
            "..krrrk.krrrkyyy",
            ".krhhrrrrrrrrky.",
            ".krhrrrwrrrrrk..",
            ".krrrrrwrrrrrk..",
            ".krrrwwwwwrrrk..",
            "..krrrrwrrrrk...",
            "...krrrwrrrk....",
            "....krrrrrk.....",
            ".....krrrk......",
            "......krk.......",
            ".......k........",
            "................",
            "................",
        };

        public static Dictionary<char, Color> QolPalette() => new Dictionary<char, Color>
        {
            ['k'] = Color.FromArgb(30, 30, 30),
            ['r'] = Color.FromArgb(237, 28, 37),
            ['h'] = Color.FromArgb(255, 138, 138),
            ['w'] = Color.White,
            ['y'] = Color.FromArgb(255, 214, 35),
        };

        public static Dictionary<char, Color> FolderPalette() => new Dictionary<char, Color>
        {
            ['k'] = Color.FromArgb(46, 46, 46),
            ['y'] = Color.FromArgb(184, 135, 58),
            ['Y'] = Color.FromArgb(227, 185, 100),
            ['r'] = Color.FromArgb(192, 57, 43),
        };

        /// <summary>Icone de fenetre (coeur QualityOfLife en pixel art) generee a la volee.</summary>
        public static Icon AppIcon()
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                Pattern(g, Qol, QolPalette(), 0, 0, 2);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        private static Image kofi;

        /// <summary>Logo Ko-fi officiel (PNG embarque, fond transparent).</summary>
        public static Image KofiLogo()
        {
            if (kofi != null) return kofi;
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("kofi.png"))
                using (var img = Image.FromStream(s))
                    kofi = new Bitmap(img);
            }
            catch { }
            return kofi;
        }

        public static Image LoadImage(string path)
        {
            // Copie en memoire pour ne pas verrouiller le fichier du jeu.
            using (var fs = File.OpenRead(path))
            using (var img = Image.FromStream(fs))
                return new Bitmap(img);
        }
    }
}
