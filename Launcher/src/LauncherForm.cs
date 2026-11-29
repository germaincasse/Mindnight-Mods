using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MindnightModsLauncher
{
    /// <summary>Fenetre du launcher : entierement dessinee a la main (pixel art, police Munro, fond du jeu).</summary>
    internal class LauncherForm : Form
    {
        private const float W = 1024f, H = 576f;

        // Colonne de gauche : titre en haut, Ko-fi et lignes d'information en bas.
        private const float LeftX = 40f;
        // Colonne de droite : panneau des mods (liste qui defile), ligne de statut, boutons PLAY.
        private const float ColX = 512f, ColW = 464f;
        private static readonly RectangleF PanelRect = new RectangleF(ColX, 64, ColW, 320);
        private static readonly RectangleF ListRect = new RectangleF(ColX + 16, 124, ColW - 58, 216);
        private static readonly RectangleF ScrollRect = new RectangleF(ColX + ColW - 30, 124, 12, 216);
        private const float RowH = 106f, WheelStep = 53f;
        private const float StatusY = 398f;
        private static readonly RectangleF VanillaRect = new RectangleF(ColX, 482, 160, 62);
        private static readonly RectangleF ModdedRect = new RectangleF(ColX + 172, 482, ColW - 172, 62);

        private class Widget
        {
            public RectangleF Rect;
            public Action Click;
            public Func<bool> Enabled = () => true;
            /// <summary>Widget cache : ni dessine, ni cliquable.</summary>
            public Func<bool> Visible = () => true;
            /// <summary>Zone hors de laquelle le widget n'est ni dessine ni cliquable (lignes de la liste des mods).</summary>
            public RectangleF? Clip;
            public Action<Graphics, Widget> Draw;
            public bool Hover, Pressed;
            /// <summary>Infobulle affichee au survol (texte calcule a l'affichage, peut dependre de l'etat).</summary>
            public Func<string> Tip;
            /// <summary>Bouton de la fenetre d'avertissement : seul cliquable quand elle est ouverte, dessine par-dessus.</summary>
            public bool Popup;
        }

        private class ModRow
        {
            public ModEntry Entry;
            public string Installed;
            public string Latest;
            public string State;
            public Color StateColor;
            public string Note;
            public Color NoteColor;
            public bool Enabled = true;
        }

        /// <summary>Ce qui occupe le launcher : le bouton concerne affiche "PLEASE WAIT...".</summary>
        private enum BusyKind { Other, Vanilla, Modded }

        private readonly List<Widget> widgets = new List<Widget>();
        private readonly List<ModRow> modRows = new List<ModRow>();
        private readonly List<Widget> rowWidgets = new List<Widget>();
        private Widget scrollBar;
        private float scale = 1f;
        private Bitmap background;
        private Widget pressed;

        private string gameDir;
        private Manifest manifest;
        /// <summary>Au moins un mod coche (sinon PLAY MODDED laisse la place a un message), et tous les mods coches.</summary>
        private bool anyTicked = true, allTicked = true;
        private volatile bool busy;
        private BusyKind busyKind;
        /// <summary>Le jeu est lance : le launcher va se fermer, les boutons restent bloques.</summary>
        private volatile bool launching;
        private string status = "Starting...";
        /// <summary>Verification ou mise a jour des mods ratee : on peut jouer quand meme, apres un avertissement.</summary>
        private volatile bool updateProblem;
        private string updateProblemText = "";
        /// <summary>Fenetre d'avertissement ouverte (mods peut-etre pas a jour) : PLAY ANYWAY ou CANCEL.</summary>
        private bool popupOpen;
        private Color statusColor = Pixel.TextGray;
        private float progress = -1f;

        public LauncherForm()
        {
            Text = "PlimpMods";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual; // centree a la main dans OnLoad
            BackColor = Pixel.Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            using (var g = CreateGraphics()) scale = Math.Max(1f, g.DpiX / 96f);
            // Toujours entierement visible, meme sur un petit ecran avec une forte mise a l'echelle.
            var area = TargetScreen().WorkingArea;
            scale = Math.Min(scale, Math.Min(area.Width * 0.92f / W, area.Height * 0.92f / H));
            ClientSize = new Size((int)(W * scale), (int)(H * scale));

            BuildWidgets();
            Shown += (s, e) =>
            {
                RunStartup();
                StartKofiBounce();
            };
        }

        // ------------------------------------------------------------------ rebond de la tasse Ko-fi (au lancement)

        private const double BounceDelay = 0.6, BounceTime = 1.1;
        private DateTime bounceStart = DateTime.MinValue;
        private Timer bounceTimer;

        /// <summary>Une fois, peu apres l'ouverture : la tasse fait trois petits rebonds pour attirer l'oeil.</summary>
        private void StartKofiBounce()
        {
            bounceStart = DateTime.UtcNow.AddSeconds(BounceDelay);
            bounceTimer = new Timer { Interval = 16 };
            bounceTimer.Tick += (s, e) =>
            {
                if ((DateTime.UtcNow - bounceStart).TotalSeconds > BounceTime)
                {
                    bounceTimer.Stop();
                    bounceTimer.Dispose();
                    bounceStart = DateTime.MinValue;
                }
                Invalidate();
            };
            bounceTimer.Start();
        }

        /// <summary>Decalage vertical de la tasse (negatif = vers le haut), en pixels entiers : rebonds amortis.</summary>
        private float KofiBounce()
        {
            if (bounceStart == DateTime.MinValue) return 0f;
            double t = (DateTime.UtcNow - bounceStart).TotalSeconds;
            if (t <= 0 || t >= BounceTime) return 0f;
            double p = t / BounceTime;
            return (float)-Math.Round(16 * Math.Abs(Math.Sin(p * Math.PI * 3)) * (1 - p));
        }

        /// <summary>Ecran ou se trouve la souris (celui que le joueur regarde), sinon l'ecran principal.</summary>
        private static Screen TargetScreen()
        {
            try { return Screen.FromPoint(Cursor.Position); } catch { return Screen.PrimaryScreen; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = TargetScreen().WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }

        // ------------------------------------------------------------------ widgets

        private void BuildWidgets()
        {
            widgets.Add(new Widget { Rect = new RectangleF(W - 78, 12, 32, 28), Click = () => WindowState = FormWindowState.Minimized, Draw = DrawMinimize });
            widgets.Add(new Widget { Rect = new RectangleF(W - 42, 12, 32, 28), Click = Close, Draw = DrawClose });

            // Barre de defilement de la liste des mods (glissable, clic dans la gouttiere = une page)
            scrollBar = new Widget { Rect = ScrollRect, Enabled = () => MaxScroll > 0f, Draw = DrawScrollbar };
            widgets.Add(scrollBar);

            // En-tete du panneau : une case qui coche ou decoche tous les mods d'un coup
            widgets.Add(new Widget
            {
                Rect = new RectangleF(ListRect.X, PanelRect.Y + 12, 160, 36),
                Click = ToggleAllMods,
                Enabled = () => !busy && gameDir != null && modRows.Count > 0,
                Tip = () => allTicked ? "Every mod is on. Click to untick them all." : "Click to tick every mod: they are installed and loaded.",
                Draw = DrawAllMods,
            });

            // Pied du panneau des mods : remise a zero des reglages (a gauche), tout desinstaller (a droite)
            float linkY = PanelRect.Bottom - 30;
            widgets.Add(LinkWidget(PanelRect.X + 20, linkY, false, "[reset mod settings]", Pixel.Warn, ResetModSettings,
                () => "Puts the settings of every mod back to their defaults."));
            widgets.Add(LinkWidget(PanelRect.Right - 20, linkY, true, "[uninstall all]", Pixel.Hacker, UninstallAll,
                () => "Removes BepInEx and every mod from the MINDNIGHT folder. Your exported games in Documents are kept."));

            // Verification des mises a jour ratee (serveur muet, delai depasse) : on peut la relancer
            var retry = LinkWidget(PanelRect.Right - 20, PanelRect.Y + 24, true, "[retry update check]", Pixel.Warn, RetryUpdateCheck,
                () => "Checks for updates again: " + updateProblemText + ". You can also play modded without it, with the mods you have.");
            retry.Visible = () => updateProblem && !busy;
            widgets.Add(retry);

            // Jouer sans mods : chargeur de mods coupe, les cases cochees ne changent pas
            widgets.Add(new Widget
            {
                Rect = VanillaRect,
                Click = PlayVanilla,
                Enabled = () => !busy && gameDir != null,
                Tip = () => "Starts MINDNIGHT through Steam without mods: BepInEx (the mod loader) is turned off, nothing is removed and your ticked mods stay ticked.",
                Draw = DrawVanilla,
            });

            // Jouer avec les mods (bouton principal, style des boutons clairs du jeu)
            widgets.Add(new Widget
            {
                Rect = ModdedRect,
                Click = PlayModded,
                Enabled = () => !busy && gameDir != null,
                Visible = () => anyTicked,
                Tip = () => "Turns the mods on, installs or updates the ticked mods if needed, then starts MINDNIGHT through Steam. Starting the game from Steam afterwards also loads them.",
                Draw = DrawModded,
            });

            // Fenetre d'avertissement (dessinee par-dessus tout, voir OnPaint)
            widgets.Add(new Widget { Rect = PopupCancelRect, Popup = true, Visible = () => popupOpen, Click = ClosePopup, Draw = (g, w) => DrawPopupButton(g, w, "CANCEL", false) });
            widgets.Add(new Widget { Rect = PopupPlayRect, Popup = true, Visible = () => popupOpen, Click = PlayAnyway, Draw = (g, w) => DrawPopupButton(g, w, "PLAY ANYWAY", true) });
            widgets.Add(new Widget { Rect = PopupLinkRect, Popup = true, Visible = () => popupOpen, Click = () => OpenUrl(Info.SiteUrl), Draw = (g, w) => Pixel.DrawTextCentered(g, "plimpmods.pages.dev", 22, w.Hover ? Color.White : Pixel.Link, w.Rect) });

            // A la place de PLAY MODDED quand aucun mod n'est coche
            widgets.Add(new Widget { Rect = ModdedRect, Enabled = () => false, Visible = () => !anyTicked, Draw = DrawNoModHint });

            // Ko-fi : tasse pixel art (qui rebondit au lancement), "buy me a coffee! :)" en dessous
            widgets.Add(new Widget
            {
                Rect = new RectangleF(LeftX, 402, 132, 84),
                Click = () => OpenUrl(Info.KofiUrl),
                Draw = (g, w) =>
                {
                    var logo = Pixel.KofiLogo();
                    if (logo != null)
                    {
                        float lw = w.Hover ? 70f : 64f, lh = lw * logo.Height / logo.Width;
                        var old = g.InterpolationMode;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(logo, w.Rect.X + (w.Rect.Width - lw) / 2f, w.Rect.Y + 50 - lh + KofiBounce(), lw, lh);
                        g.InterpolationMode = old;
                    }
                    var s = Pixel.Measure(g, "buy me a coffee! :)", 20);
                    Pixel.DrawText(g, "buy me a coffee! :)", 20, w.Hover ? Color.White : Pixel.Kofi, w.Rect.X + (w.Rect.Width - s.Width) / 2f, w.Rect.Y + 56);
                },
            });

            // Changer le dossier du jeu
            widgets.Add(new Widget
            {
                Rect = new RectangleF(LeftX, 508, 440, 18),
                Click = ChooseGameDir,
                Enabled = () => !busy,
                Tip = () => gameDir == null
                    ? "MINDNIGHT was not found automatically. Click to pick its folder (the one with MINDNIGHT.exe). In Steam: right-click MINDNIGHT > Manage > Browse local files."
                    : "MINDNIGHT folder where the mods are installed: " + gameDir + ". Click to pick another one.",
                Draw = (g, w) =>
                {
                    string path = gameDir ?? "not found";
                    if (path.Length > 44) path = "..." + path.Substring(path.Length - 41);
                    Pixel.DrawText(g, "Game: " + path, 16, Pixel.TextGray, w.Rect.X, w.Rect.Y);
                    var s = Pixel.Measure(g, "Game: " + path + "  ", 16);
                    Pixel.DrawText(g, "[change]", 16, w.Hover ? Color.White : Pixel.Link, w.Rect.X + s.Width, w.Rect.Y);
                },
            });

            // Lien du site
            widgets.Add(new Widget
            {
                Rect = new RectangleF(LeftX, 530, 440, 18),
                Click = () => OpenUrl(Info.SiteUrl),
                Tip = () => checkedForUpdates && manifest == null
                    ? "The update server can't be reached right now: no update check, the launcher installs the mods it carries. Click to open the download page."
                    : "The launcher updates itself and the mods every time it starts (from plimpmods.pages.dev). Click to open the download page.",
                Draw = (g, w) =>
                {
                    string v = "launcher v" + Info.VersionText + "  ";
                    Pixel.DrawText(g, v, 16, Pixel.TextDim, w.Rect.X, w.Rect.Y);
                    float x = w.Rect.X + Pixel.Measure(g, v, 16).Width;
                    LauncherUpdateState(out string state, out Color color);
                    Pixel.DrawText(g, state + "  ", 16, color, x, w.Rect.Y);
                    x += Pixel.Measure(g, state + "  ", 16).Width;
                    Pixel.DrawText(g, "[website]", 16, w.Hover ? Color.White : Pixel.Link, x, w.Rect.Y);
                },
            });
        }

        /// <summary>Lien texte "[...]" : sa zone cliquable suit la largeur du texte (mesuree au dessin).</summary>
        private Widget LinkWidget(float x, float y, bool alignRight, string text, Color hoverColor, Action click, Func<string> tip)
        {
            var w = new Widget
            {
                Rect = new RectangleF(alignRight ? x - 120 : x, y, 120, 20),
                Click = click,
                Enabled = () => !busy && gameDir != null,
                Tip = tip,
            };
            w.Draw = (g, wd) =>
            {
                float tw = Pixel.Measure(g, text, 16).Width;
                float left = alignRight ? x - tw : x;
                wd.Rect = new RectangleF(left, y, tw, 20);
                Pixel.DrawText(g, text, 16, wd.Hover ? hoverColor : Pixel.TextGray, left, y);
            };
            return w;
        }

        private bool checkedForUpdates;

        /// <summary>Etat du launcher par rapport a la derniere release.</summary>
        private void LauncherUpdateState(out string text, out Color color)
        {
            if (!checkedForUpdates) { text = "(checking...)"; color = Pixel.TextDim; return; }
            if (manifest == null || !Version.TryParse(manifest.LauncherVersion ?? "", out var latest))
            {
                text = "(can't check for updates)";
                color = Pixel.Hacker;
                return;
            }
            if (latest > Info.Version) { text = "(update available: v" + manifest.LauncherVersion + ", restart to install)"; color = Pixel.Warn; }
            else { text = "(up to date)"; color = Pixel.Agent; }
        }

        private void DrawClose(Graphics g, Widget w)
        {
            Pixel.Fill(g, w.Hover ? Pixel.Hacker : Color.FromArgb(160, 20, 20, 20), w.Rect.X, w.Rect.Y, w.Rect.Width, w.Rect.Height);
            Pixel.Pattern(g, Pixel.Close, new Dictionary<char, Color> { ['g'] = Color.FromArgb(230, 230, 230) }, w.Rect.X + 9, w.Rect.Y + 7, 2);
        }

        private void DrawMinimize(Graphics g, Widget w)
        {
            Pixel.Fill(g, w.Hover ? Color.FromArgb(70, 70, 70) : Color.FromArgb(160, 20, 20, 20), w.Rect.X, w.Rect.Y, w.Rect.Width, w.Rect.Height);
            Pixel.Pattern(g, Pixel.Minimize, new Dictionary<char, Color> { ['g'] = Color.FromArgb(230, 230, 230) }, w.Rect.X + 9, w.Rect.Y + 7, 2);
        }

        private void DrawModded(Graphics g, Widget w)
        {
            bool en = w.Enabled();
            Color fill = !en ? Color.FromArgb(90, 90, 90) : w.Pressed ? Color.FromArgb(180, 180, 180) : w.Hover ? Color.FromArgb(240, 240, 240) : Color.FromArgb(214, 214, 214);
            Pixel.Frame(g, w.Rect, fill, en ? Color.FromArgb(250, 250, 250) : Color.FromArgb(110, 110, 110), en ? Color.FromArgb(130, 130, 130) : Color.FromArgb(70, 70, 70), 3);
            bool wait = busy && busyKind != BusyKind.Vanilla;
            Pixel.DrawTextCentered(g, wait ? "PLEASE WAIT..." : "PLAY MODDED", 40, en ? Color.FromArgb(46, 46, 46) : Color.FromArgb(60, 60, 60), w.Rect);
        }

        private void DrawVanilla(Graphics g, Widget w)
        {
            bool en = w.Enabled();
            Color fill = !en ? Color.FromArgb(40, 40, 40) : w.Pressed ? Color.FromArgb(46, 46, 46) : w.Hover ? Color.FromArgb(86, 86, 86) : Color.FromArgb(64, 64, 64);
            Pixel.Frame(g, w.Rect, fill, en ? Color.FromArgb(116, 116, 116) : Color.FromArgb(58, 58, 58), en ? Color.FromArgb(36, 36, 36) : Color.FromArgb(28, 28, 28), 3);
            bool wait = busy && (busyKind == BusyKind.Vanilla || !anyTicked);
            Color text = !en ? Color.FromArgb(105, 105, 105) : w.Hover ? Color.White : Color.FromArgb(222, 222, 222);
            Pixel.DrawTextCentered(g, wait ? "PLEASE WAIT..." : "PLAY VANILLA", 22, text, w.Rect);
        }

        /// <summary>Emplacement vide de PLAY MODDED : il faut cocher au moins un mod.</summary>
        private void DrawNoModHint(Graphics g, Widget w)
        {
            // meme encombrement visible que les boutons (leur contour sombre fait 3 px)
            var r = RectangleF.Inflate(w.Rect, -3, -3);
            Pixel.Fill(g, Color.FromArgb(225, 16, 16, 16), r.X, r.Y, r.Width, r.Height);
            var edge = Color.FromArgb(84, 84, 84);
            Pixel.Fill(g, edge, r.X, r.Y, r.Width, 2);
            Pixel.Fill(g, edge, r.X, r.Bottom - 2, r.Width, 2);
            Pixel.Fill(g, edge, r.X, r.Y, 2, r.Height);
            Pixel.Fill(g, edge, r.Right - 2, r.Y, 2, r.Height);
            var lines = new[] { "Tick at least one mod", "to play modded." };
            float lineH = 22f, y = r.Y + (r.Height - lines.Length * lineH) / 2f;
            foreach (var l in lines)
            {
                var s = Pixel.Measure(g, l, 20);
                Pixel.DrawText(g, l, 20, Pixel.TextGray, r.X + (r.Width - s.Width) / 2f, y);
                y += lineH;
            }
        }

        // ------------------------------------------------------------------ liste des mods (defilement)

        private float scrollY;
        private bool dragging;
        private float dragStartY, dragStartScroll;

        private float MaxScroll => Math.Max(0f, modRows.Count * RowH - ListRect.Height);

        /// <summary>Curseur de la barre de defilement (toute la gouttiere quand tout tient dans la liste).</summary>
        private RectangleF Thumb()
        {
            float max = MaxScroll;
            if (max <= 0f) return ScrollRect;
            float h = Math.Max(28f, (float)Math.Round(ScrollRect.Height * ListRect.Height / (modRows.Count * RowH)));
            float y = ScrollRect.Y + (float)Math.Round((ScrollRect.Height - h) * scrollY / max);
            return new RectangleF(ScrollRect.X, y, ScrollRect.Width, h);
        }

        private void ScrollTo(float y)
        {
            y = (float)Math.Round(Math.Max(0f, Math.Min(MaxScroll, y)));
            if (y == scrollY) return;
            scrollY = y;
            LayoutRows();
            if (!dragging) UpdateHover(PointToClient(Cursor.Position));
            Invalidate();
        }

        /// <summary>Place les lignes de mods selon le defilement (zone cliquable = case + nom).</summary>
        private void LayoutRows()
        {
            for (int i = 0; i < rowWidgets.Count; i++)
                rowWidgets[i].Rect = new RectangleF(ListRect.X, ListRect.Y + i * RowH - scrollY + 4, ListRect.Width, 34);
        }

        private void DrawScrollbar(Graphics g, Widget w)
        {
            var t = ScrollRect;
            Pixel.Fill(g, Color.FromArgb(210, 10, 10, 10), t.X, t.Y, t.Width, t.Height);
            if (MaxScroll <= 0f)
            {
                // rien a faire defiler : curseur eteint sur toute la hauteur
                Pixel.Frame(g, t, Color.FromArgb(48, 48, 48), Color.FromArgb(62, 62, 62), Color.FromArgb(34, 34, 34));
                return;
            }
            var th = Thumb();
            Color fill = dragging ? Color.FromArgb(210, 210, 210) : w.Hover ? Color.FromArgb(170, 170, 170) : Color.FromArgb(125, 125, 125);
            Pixel.Frame(g, th, fill, Color.FromArgb(235, 235, 235), Color.FromArgb(70, 70, 70));
        }

        /// <summary>Case "ALL MODS" : cochee si tous les mods le sont, trait si seulement une partie l'est.</summary>
        private void DrawAllMods(Graphics g, Widget w)
        {
            var pal = new Dictionary<char, Color> { ['b'] = Color.FromArgb(138, 138, 138), ['d'] = Color.FromArgb(26, 26, 26), ['g'] = Pixel.Agent };
            var rows = allTicked ? Pixel.CheckOn : anyTicked ? Pixel.CheckSome : Pixel.CheckOff;
            Pixel.Pattern(g, rows, pal, w.Rect.X + 4, w.Rect.Y + 9, 2);
            Pixel.DrawText(g, "ALL MODS", 30, w.Hover ? Color.White : Pixel.Text, w.Rect.X + 34, w.Rect.Y);
        }

        private void DrawModRow(Graphics g, Widget wd, ModRow row)
        {
            float x = wd.Rect.X, y = wd.Rect.Y;
            var pal = new Dictionary<char, Color> { ['b'] = Color.FromArgb(138, 138, 138), ['d'] = Color.FromArgb(26, 26, 26), ['g'] = Pixel.Agent };
            Pixel.Pattern(g, row.Enabled ? Pixel.CheckOn : Pixel.CheckOff, pal, x + 4, y + 9, 2);
            Color nameColor = wd.Hover ? Color.White : (row.Enabled ? Pixel.Text : Pixel.TextGray);
            Pixel.DrawText(g, row.Entry.Name, 30, nameColor, x + 34, y);

            // Details alignes sous le nom
            float dx = x + 35, maxW = ListRect.Right - dx - 4;
            Pixel.DrawText(g, "Installed: " + (row.Installed != null ? "v" + row.Installed : "no"), 16, Pixel.TextGray, dx, y + 38);
            Pixel.DrawText(g, "Latest: " + (row.Latest != null ? "v" + row.Latest : "?"), 16, Pixel.TextGray, dx + 170, y + 38);
            Pixel.DrawText(g, Pixel.Ellipsize(g, row.State, 18, maxW), 18, row.StateColor, dx, y + 57);
            if (!string.IsNullOrEmpty(row.Note))
                Pixel.DrawText(g, Pixel.Ellipsize(g, row.Note, 14, maxW), 14, row.NoteColor, dx, y + 79);

            // Separation avec la ligne suivante
            if (modRows.Count > 0 && row != modRows[modRows.Count - 1])
                Pixel.Fill(g, Color.FromArgb(52, 52, 52), ListRect.X, y - 4 + RowH - 3, ListRect.Width, 2);
        }

        // ------------------------------------------------------------------ rendu

        private void BuildBackground()
        {
            background?.Dispose();
            int cw = ClientSize.Width, ch = ClientSize.Height;
            background = new Bitmap(cw, ch);
            using (var g = Graphics.FromImage(background))
            {
                g.Clear(Pixel.Bg);
                Image img = null;
                // le fond du site (plimpmods.pages.dev), le meme pour tous : copie locale, rafraichie a chaque lancement
                if (File.Exists(CachedBackground))
                {
                    try { img = Pixel.LoadImage(CachedBackground); }
                    catch { try { File.Delete(CachedBackground); } catch { } } // fichier abime : le telechargement le refait
                }
                FetchBackground();
                if (img != null)
                {
                    // Recadrage "cover" : remplit la fenetre en gardant les proportions.
                    float s = Math.Max((float)cw / img.Width, (float)ch / img.Height);
                    float iw = img.Width * s, ih = img.Height * s;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(img, (cw - iw) / 2f, (ch - ih) / 2f, iw, ih);
                    img.Dispose();
                }
                using (var lg = new LinearGradientBrush(new Rectangle(0, 0, cw, ch), Color.FromArgb(215, 8, 8, 10), Color.FromArgb(120, 8, 8, 10), LinearGradientMode.Horizontal))
                    g.FillRectangle(lg, 0, 0, cw, ch);
                using (var vg = new LinearGradientBrush(new Rectangle(0, ch / 2, cw, ch / 2 + 1), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), LinearGradientMode.Vertical))
                    g.FillRectangle(vg, 0, ch / 2 + 1, cw, ch / 2);
            }
        }

        private static string CachedBackground => Path.Combine(Info.DataDir, "background.jpg");
        private bool fetchingBackground;

        /// <summary>Telecharge le fond du site (une fois par lancement), puis redessine.</summary>
        private void FetchBackground()
        {
            if (fetchingBackground) return;
            fetchingBackground = true;
            Task.Run(() =>
            {
                try
                {
                    Updater.Download(Info.FeedUrl("background.jpg"), CachedBackground, null, "", null);
                    BeginInvoke(new Action(() => { background?.Dispose(); background = null; Invalidate(); }));
                }
                catch { try { File.Delete(CachedBackground + ".download"); } catch { } }
            });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (background == null || background.Width != ClientSize.Width || background.Height != ClientSize.Height) BuildBackground();
            g.DrawImageUnscaled(background, 0, 0);
            g.ScaleTransform(scale, scale);
            Pixel.Setup(g);

            // Titre avec decalage RVB, comme le logo du jeu
            Pixel.DrawText(g, "PLIMPMODS", 84, Color.FromArgb(200, 237, 28, 37), 44, 34, false);
            Pixel.DrawText(g, "PLIMPMODS", 84, Color.FromArgb(200, 0, 190, 230), 52, 34, false);
            Pixel.DrawText(g, "PLIMPMODS", 84, Color.White, 48, 34, false);
            Pixel.DrawText(g, "MINDNIGHT MODS LAUNCHER", 30, Pixel.TextGray, 52, 124);
            Pixel.DrawText(g, "community mods by Plimpton", 20, Pixel.TextDim, 52, 158);

            // Panneau des mods : en-tete, liste (dessinee par les widgets des lignes, decoupee a ListRect), pied
            Pixel.Frame(g, PanelRect, Pixel.Panel, Color.FromArgb(200, 80, 80, 80), Color.FromArgb(200, 12, 12, 12));
            if (manifest != null && !string.IsNullOrEmpty(manifest.Date) && !updateProblem)
            {
                string rel = "Last release: " + manifest.Date;
                Pixel.DrawText(g, rel, 14, Pixel.TextDim, PanelRect.Right - 20 - Pixel.Measure(g, rel, 14).Width, PanelRect.Y + 26);
            }
            Pixel.Fill(g, Color.FromArgb(70, 70, 70), PanelRect.X + 16, ListRect.Y - 8, PanelRect.Width - 32, 2);
            Pixel.Fill(g, Color.FromArgb(70, 70, 70), PanelRect.X + 16, ListRect.Bottom + 6, PanelRect.Width - 32, 2);

            // Statut (deux lignes au plus) + progression ; sans message, ce qui n'est pas pret pour PLAY MODDED
            string shownStatus = status;
            Color shownColor = statusColor;
            if (string.IsNullOrEmpty(status) && !busy)
            {
                string problem = Diagnose(out Color problemColor);
                if (problem != null) { shownStatus = problem; shownColor = problemColor; }
            }
            float sy = StatusY;
            if (!string.IsNullOrEmpty(shownStatus))
            {
                var lines = Pixel.Wrap(g, shownStatus, 18, ColW - 4);
                if (lines.Count > 2)
                    lines = new List<string> { lines[0], Pixel.Ellipsize(g, string.Join(" ", lines.GetRange(1, lines.Count - 1)), 18, ColW - 4) };
                foreach (var l in lines)
                {
                    Pixel.DrawText(g, l, 18, shownColor, ColX + 2, sy);
                    sy += 21;
                }
            }
            if (progress >= 0f)
            {
                var bar = new RectangleF(ColX, sy + 4, ColW, 12);
                Pixel.Fill(g, Pixel.Dark, bar.X, bar.Y, bar.Width, bar.Height);
                Pixel.Fill(g, Pixel.Agent, bar.X + 2, bar.Y + 2, (bar.Width - 4) * Math.Min(1f, progress), bar.Height - 4);
            }

            foreach (var w in widgets)
            {
                if (!w.Visible() || w.Popup) continue;
                if (w.Clip.HasValue)
                {
                    g.SetClip(w.Clip.Value);
                    w.Draw(g, w);
                    g.ResetClip();
                }
                else w.Draw(g, w);
            }
            if (popupOpen) DrawPopup(g);
            else DrawTooltip(g);
        }

        // ------------------------------------------------------------------ avertissement : mods peut-etre pas a jour

        private static readonly RectangleF PopupRect = new RectangleF((W - 620) / 2f, (H - 340) / 2f, 620, 340);
        private static readonly RectangleF PopupCancelRect = new RectangleF(PopupRect.X + 32, PopupRect.Bottom - 86, 250, 58);
        private static readonly RectangleF PopupPlayRect = new RectangleF(PopupRect.Right - 32 - 250, PopupRect.Bottom - 86, 250, 58);
        private static readonly RectangleF PopupLinkRect = new RectangleF(PopupRect.X + 32, PopupRect.Bottom - 122, PopupRect.Width - 64, 26);

        private void DrawPopup(Graphics g)
        {
            Pixel.Fill(g, Color.FromArgb(190, 0, 0, 0), 0, 0, W, H);
            Pixel.Frame(g, PopupRect, Color.FromArgb(250, 30, 29, 28), Pixel.Warn, Color.FromArgb(255, 60, 48, 10), 3);
            Pixel.DrawTextCentered(g, "WARNING", 40, Pixel.Warn, new RectangleF(PopupRect.X, PopupRect.Y + 16, PopupRect.Width, 48));
            string text = "Your mods are probably not up to date (" + updateProblemText + "). "
                + "Playing with an old version can cause problems: modded game modes out of sync with the other players, missing fixes. "
                + "Try again later, or download the latest version yourself from the website:";
            float y = PopupRect.Y + 76;
            foreach (var line in Pixel.Wrap(g, text, 19, PopupRect.Width - 64))
            {
                var sz = Pixel.Measure(g, line, 19);
                Pixel.DrawText(g, line, 19, Pixel.Text, PopupRect.X + (PopupRect.Width - sz.Width) / 2f, y);
                y += 23;
            }
            foreach (var w in widgets) if (w.Popup && w.Visible()) w.Draw(g, w);
        }

        private void DrawPopupButton(Graphics g, Widget w, string label, bool warn)
        {
            Color fill = w.Pressed ? Color.FromArgb(46, 46, 46) : w.Hover ? Color.FromArgb(86, 86, 86) : Color.FromArgb(64, 64, 64);
            Pixel.Frame(g, w.Rect, fill, warn ? Pixel.Warn : Color.FromArgb(116, 116, 116), Color.FromArgb(36, 36, 36), 3);
            Pixel.DrawTextCentered(g, label, 24, warn ? (w.Hover ? Color.White : Pixel.Warn) : (w.Hover ? Color.White : Color.FromArgb(222, 222, 222)), w.Rect);
        }

        private void OpenPopup()
        {
            popupOpen = true;
            foreach (var w in widgets) { w.Hover = false; w.Pressed = false; }
            Invalidate();
        }

        private void ClosePopup()
        {
            popupOpen = false;
            Invalidate();
        }

        /// <summary>Joue avec les mods tels qu'ils sont, malgre l'avertissement.</summary>
        private void PlayAnyway()
        {
            ClosePopup();
            if (Updater.IsGameRunning())
            {
                SetStatus("MINDNIGHT is already running.", Pixel.Warn);
                return;
            }
            RunBusy(BusyKind.Modded, () =>
            {
                Updater.SetModsEnabled(gameDir, true);
                string problem = ModdedProblem();
                if (problem != null)
                {
                    SetStatus(problem, Pixel.Hacker);
                    return;
                }
                // le mod du jeu ne bloque pas cette partie-la (le joueur a ete prevenu)
                Updater.AllowOutdatedLaunch(gameDir);
                LaunchGame("Launching MINDNIGHT with the mods you have...");
            });
        }

        private void RetryUpdateCheck() => RunStartup();

        /// <summary>Ce qui n'est pas pret pour jouer avec les mods (null si tout va bien ou si aucun mod n'est coche).</summary>
        private string Diagnose(out Color color)
        {
            color = Pixel.Warn;
            if (gameDir == null || !anyTicked) return null;
            try
            {
                if (!Updater.BepInExInstalled(gameDir)) return "BepInEx (the mod loader) is not installed yet: PLAY MODDED installs it.";
                foreach (var m in AllMods())
                    if (Updater.ModWanted(m) && !File.Exists(Updater.ModPath(gameDir, m)))
                        return m.Name + " is ticked but not installed yet: PLAY MODDED installs it.";
                if (!Updater.ModsEnabled(gameDir))
                {
                    color = Pixel.TextGray;
                    return "Mods are off since the last vanilla game: PLAY MODDED turns them back on.";
                }
            }
            catch { }
            return null;
        }

        private PointF mouse;

        /// <summary>Infobulle du widget survole, pres de la souris, dans la fenetre.</summary>
        private void DrawTooltip(Graphics g)
        {
            Widget hovered = null;
            foreach (var w in widgets) if (w.Hover && w.Tip != null) hovered = w;
            string text = hovered?.Tip();
            if (string.IsNullOrEmpty(text)) return;
            const float maxW = 320f, pad = 8f, size = 16f;
            var lines = Pixel.Wrap(g, text, size, maxW);
            float lineH = Pixel.Measure(g, "Ag", size).Height + 2f, boxW = 0f;
            foreach (var l in lines) boxW = Math.Max(boxW, Pixel.Measure(g, l, size).Width);
            boxW += pad * 2;
            float boxH = lines.Count * lineH + pad * 2 - 2f;
            float x = Math.Min(mouse.X + 14f, W - boxW - 6f), y = mouse.Y + 20f;
            if (y + boxH > H - 6f) y = mouse.Y - boxH - 8f;
            Pixel.Fill(g, Color.FromArgb(235, 18, 18, 20), x, y, boxW, boxH);
            Pixel.Fill(g, Color.FromArgb(255, 90, 90, 90), x, y, boxW, 2);
            Pixel.Fill(g, Color.FromArgb(255, 90, 90, 90), x, y + boxH - 2, boxW, 2);
            Pixel.Fill(g, Color.FromArgb(255, 90, 90, 90), x, y, 2, boxH);
            Pixel.Fill(g, Color.FromArgb(255, 90, 90, 90), x + boxW - 2, y, 2, boxH);
            for (int i = 0; i < lines.Count; i++) Pixel.DrawText(g, lines[i], size, Pixel.Text, x + pad, y + pad + i * lineH);
        }

        // ------------------------------------------------------------------ souris

        private PointF Logical(Point p) => new PointF(p.X / scale, p.Y / scale);

        private Widget HitTest(Point p)
        {
            var lp = Logical(p);
            for (int i = widgets.Count - 1; i >= 0; i--)
            {
                var w = widgets[i];
                if (popupOpen != w.Popup) continue;
                if (w.Rect.Contains(lp) && (!w.Clip.HasValue || w.Clip.Value.Contains(lp)) && w.Visible() && w.Enabled()) return w;
            }
            return null;
        }

        private void UpdateHover(Point p)
        {
            var hit = HitTest(p);
            mouse = Logical(p);
            bool changed = hit != null && hit.Tip != null; // l'infobulle suit la souris
            foreach (var w in widgets)
            {
                bool h = w == hit;
                if (w.Hover != h) { w.Hover = h; changed = true; }
            }
            Cursor = hit != null ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                // Glisser le curseur de la barre : le deplacement de la souris est rapporte a toute la liste.
                float range = ScrollRect.Height - Thumb().Height;
                if (range > 0f) ScrollTo(dragStartScroll + (Logical(e.Location).Y - dragStartY) * MaxScroll / range);
                return;
            }
            UpdateHover(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (dragging) return;
            foreach (var w in widgets) w.Hover = false;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0f || !PanelRect.Contains(Logical(e.Location))) return;
            ScrollTo(scrollY - e.Delta / 120f * WheelStep);
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            var hit = HitTest(e.Location);
            if (popupOpen && hit == null) return; // la fenetre d'avertissement reste ouverte
            if (hit != null && hit == scrollBar)
            {
                var lp = Logical(e.Location);
                var thumb = Thumb();
                if (thumb.Contains(lp))
                {
                    dragging = true;
                    dragStartY = lp.Y;
                    dragStartScroll = scrollY;
                    Invalidate();
                }
                else ScrollTo(scrollY + (lp.Y < thumb.Y ? -1f : 1f) * (ListRect.Height - RowH / 2f)); // une page
                return;
            }
            pressed = hit;
            if (pressed != null)
            {
                pressed.Pressed = true;
                Invalidate();
                return;
            }
            // Deplacer la fenetre en la saisissant n'importe ou ailleurs
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 0x2, 0);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                dragging = false;
                UpdateHover(e.Location);
                Invalidate();
                return;
            }
            if (pressed == null) return;
            var w = pressed;
            w.Pressed = false;
            pressed = null;
            Invalidate();
            if (HitTest(e.Location) == w) w.Click?.Invoke();
        }

        // ------------------------------------------------------------------ logique

        /// <summary>Pas de message quand tout va bien : la ligne de statut ne sert qu'aux erreurs et aux telechargements.</summary>
        private void ClearStatus() => SetStatus("", Pixel.TextGray);

        private void SetStatus(string text, Color color, float prog = -1f)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetStatus(text, color, prog)));
                return;
            }
            status = text;
            statusColor = color;
            progress = prog;
            Invalidate();
        }

        private void OnProgress(string label, float fraction) =>
            SetStatus(label + (fraction >= 0 ? $" {(int)(fraction * 100)}%" : "..."), Pixel.TextGray, fraction >= 0 ? fraction : 0f);

        /// <summary>Travail en arriere-plan : boutons bloques (celui concerne affiche "PLEASE WAIT..."), erreur dans le statut.</summary>
        private void RunBusy(BusyKind kind, Action work, string errorPrefix = "Error: ")
        {
            busy = true;
            busyKind = kind;
            Invalidate();
            Task.Run(() =>
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    SetStatus(errorPrefix + ex.Message, Pixel.Hacker);
                }
                finally
                {
                    if (!launching)
                    {
                        busy = false;
                        BeginInvoke(new Action(Invalidate));
                    }
                }
            });
        }

        private void RunStartup() => RunBusy(BusyKind.Other, Startup);

        private void Startup()
        {
            ClearStatus();
            gameDir = GameLocator.Find();
            BeginInvoke(new Action(() => { background?.Dispose(); background = null; Invalidate(); }));
            if (gameDir == null)
            {
                SetStatus("MINDNIGHT not found. Click [change] to pick the game folder.", Pixel.Warn);
                return;
            }
            if (!Updater.IsGameRunning())
            {
                // Les DLL suivent les cases (le panneau des mods du jeu a pu les changer). Le chargeur de mods n'est pas
                // touche ici : il reste comme l'a laisse le dernier bouton PLAY utilise (VANILLA ou MODDED).
                foreach (var m in AllMods())
                    try { Updater.ApplyModChoice(gameDir, m, Updater.ModWanted(m)); } catch { }
            }
            RefreshModRows();

            ClearStatus();
            updateProblem = false;
            SetStatus("Checking for updates...", Pixel.TextGray);
            try
            {
                manifest = Updater.FetchManifest();
                checkedForUpdates = true;
                ClearStatus();
            }
            catch (Exception ex)
            {
                checkedForUpdates = true;
                manifest = null;
                NoteUpdateProblem(UpdateFailure(ex));
                if (!Updater.IsGameRunning()) try { Updater.CleanupOldFiles(gameDir, null); } catch { }
                Debug.WriteLine(ex.Message);
                // serveur injoignable : le launcher installe la copie du mod qu'il embarque
                if (UpdateModsAtStartup()) TryEnsureMods();
                else RefreshModRows();
                if (updateProblem) NoteUpdateProblem(updateProblemText); // l'installation de secours efface le statut
                return;
            }

            if (Updater.LauncherNeedsUpdate(manifest))
            {
                try
                {
                    Updater.SelfUpdate(manifest, OnProgress);
                    BeginInvoke(new Action(Application.Exit));
                    return;
                }
                catch (Exception ex)
                {
                    SetStatus("Launcher update failed: " + ex.Message, Pixel.Warn);
                }
            }

            RefreshModRows();
            if (UpdateModsAtStartup()) TryEnsureMods();
            if (updateProblem) NoteUpdateProblem(updateProblemText);
        }

        /// <summary>Mise a jour des mods ; un echec n'empeche pas de jouer, il est seulement signale.</summary>
        private bool TryEnsureMods()
        {
            try
            {
                EnsureMods();
                return true;
            }
            catch (Exception ex)
            {
                NoteUpdateProblem("the update failed: " + UpdateFailure(ex));
                RefreshModRows();
                return false;
            }
        }

        private static string UpdateFailure(Exception ex) =>
            ex is System.Net.WebException we && we.Status == System.Net.WebExceptionStatus.Timeout ? "the update server didn't answer in time"
            : ex is System.Net.WebException ? "the update server can't be reached" : ex.Message;

        private void NoteUpdateProblem(string why)
        {
            updateProblem = true;
            updateProblemText = why;
            SetStatus("Couldn't update: " + why + ". Play modded anyway, or update yourself: plimpmods.pages.dev", Pixel.Warn);
        }

        /// <summary>
        /// Au demarrage, les mods coches sont toujours mis a jour (les mises a jour sont obligatoires), meme apres une partie
        /// vanilla : le chargeur de mods n'est pas touche, seules les DLL changent. Premier lancement : BepInEx est installe.
        /// Apres un [uninstall all], rien n'est installe avant le prochain PLAY MODDED.
        /// </summary>
        private bool UpdateModsAtStartup()
        {
            // mises a jour obligatoires : toujours, meme apres une partie vanilla (le chargeur de mods n'est pas touche)
            return gameDir != null && !Updater.Uninstalled && AnyModWanted();
        }

        /// <summary>
        /// Une ligne par mod : celles du manifeste si on a pu le lire, sinon les mods connus du launcher
        /// (QualityOfLife), avec la version installee lue dans la DLL.
        /// </summary>
        private void RefreshModRows(Dictionary<string, string> updatedFrom = null)
        {
            var rows = new List<ModRow>();
            var list = manifest != null && manifest.Mods.Count > 0 ? manifest.Mods.ToArray() : KnownMods.All;
            foreach (var m in list)
            {
                string inst = gameDir != null ? Updater.InstalledModVersion(gameDir, m) : null;
                string bundled = manifest == null ? Updater.BundledModVersion(m) : null;
                var row = new ModRow { Entry = m, Installed = inst, Latest = manifest != null ? m.Version : bundled, Note = m.Description, NoteColor = Pixel.TextDim, Enabled = Updater.ModWanted(m) };
                if (!row.Enabled)
                {
                    row.State = "Disabled: won't be loaded";
                    row.StateColor = Pixel.TextGray;
                }
                else if (manifest == null && bundled != null)
                {
                    bool older = Updater.IsOlder(inst, bundled);
                    row.State = !older ? "Up to date" : inst == null ? "Will be installed" : "Update available";
                    row.StateColor = !older ? Pixel.Agent : Pixel.Warn;
                }
                else if (manifest == null)
                {
                    row.State = inst != null ? "Can't check for updates right now" : "Not installed (needs an internet connection)";
                    row.StateColor = inst != null ? Pixel.TextGray : Pixel.Warn;
                }
                else if (inst != null && Updater.ModUpToDate(gameDir, m))
                {
                    row.State = "Up to date";
                    row.StateColor = Pixel.Agent;
                    if (updatedFrom != null && updatedFrom.TryGetValue(m.Id, out var from))
                    {
                        row.State = from == null ? "Installed v" + m.Version : $"Updated v{from} -> v{m.Version}";
                        if (!string.IsNullOrEmpty(m.Changes)) { row.Note = "New: " + m.Changes; row.NoteColor = Pixel.Agent; }
                    }
                }
                else
                {
                    row.State = inst == null ? "Will be installed" : "Update available";
                    row.StateColor = Pixel.Warn;
                    if (!string.IsNullOrEmpty(m.Changes)) { row.Note = "New: " + m.Changes; row.NoteColor = Pixel.Warn; }
                }
                rows.Add(row);
            }
            bool any = rows.Exists(r => r.Enabled), all = rows.TrueForAll(r => r.Enabled);
            BeginInvoke(new Action(() =>
            {
                modRows.Clear();
                modRows.AddRange(rows);
                anyTicked = any;
                allTicked = all;
                BuildRowWidgets();
                Invalidate();
            }));
        }

        /// <summary>Une case a cocher par mod, dans la liste qui defile.</summary>
        private void BuildRowWidgets()
        {
            foreach (var w in rowWidgets) widgets.Remove(w);
            rowWidgets.Clear();
            foreach (var r in modRows)
            {
                var row = r;
                var w = new Widget
                {
                    Clip = ListRect,
                    Click = () => ToggleMod(row.Entry),
                    Enabled = () => !busy && gameDir != null,
                    Tip = () => RowTip(row),
                    Draw = (g, wd) => DrawModRow(g, wd, row),
                };
                rowWidgets.Add(w);
                widgets.Add(w);
            }
            scrollY = Math.Min(scrollY, MaxScroll);
            LayoutRows();
        }

        private IEnumerable<ModEntry> AllMods() => manifest != null && manifest.Mods.Count > 0 ? (IEnumerable<ModEntry>)manifest.Mods : KnownMods.All;

        private bool AnyModWanted()
        {
            foreach (var m in AllMods()) if (Updater.ModWanted(m)) return true;
            return false;
        }

        private string RowTip(ModRow row)
        {
            string what = row.Entry.Id == "MoreGamemodes"
                ? "Payload and Alphas game modes for custom lobbies. Every player in the lobby needs it; the host picks the mode in GAME MODE."
                : "Notes and tags on players, hammer, country flags, chat tools, game timer, offline test game...";
            string where = gameDir != null ? " Installed in BepInEx/plugins/" + (row.Entry.Folder ?? row.Entry.Id) + "." : "";
            string state = !row.Enabled ? " Unticked: not loaded. Tick to install and load it."
                : row.Installed == null ? " Ticked but not installed yet: PLAY MODDED installs it."
                : " Untick to stop loading it.";
            // nouveautes en entier (la ligne de la liste peut etre raccourcie)
            string news = row.Note != null && row.Note.StartsWith("New: ") ? " " + row.Note : "";
            return what + (row.Installed != null ? where : "") + state + news;
        }

        private void ToggleMod(ModEntry mod)
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("Close MINDNIGHT to change the mods.", Pixel.Warn);
                return;
            }
            bool target = !Updater.ModWanted(mod);
            RunBusy(BusyKind.Other, () =>
            {
                Updater.ApplyModChoice(gameDir, mod, target);
                if (target)
                {
                    // Coche : installe tout de suite (BepInEx compris s'il manque). Le chargeur de mods n'est pas
                    // touche : c'est le bouton PLAY choisi qui decide.
                    Updater.ClearUninstalled();
                    EnsureMods();
                }
                else RefreshModRows();
                ClearStatus();
            });
        }

        /// <summary>Case "ALL MODS" : coche tout (et installe ce qui manque) ; si tout est deja coche, decoche tout.</summary>
        private void ToggleAllMods()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("Close MINDNIGHT to change the mods.", Pixel.Warn);
                return;
            }
            bool target = !allTicked;
            RunBusy(BusyKind.Other, () =>
            {
                foreach (var m in AllMods()) Updater.ApplyModChoice(gameDir, m, target);
                if (target)
                {
                    Updater.ClearUninstalled();
                    EnsureMods();
                }
                else RefreshModRows();
                ClearStatus();
            });
        }

        /// <summary>Installe BepInEx si besoin puis met chaque mod a jour (empreinte differente du manifeste).</summary>
        private void EnsureMods()
        {
            if (gameDir == null) return;
            if (Updater.IsGameRunning())
            {
                // on ne previent que s'il y a vraiment quelque chose a installer
                if (SomethingToInstall()) SetStatus("MINDNIGHT is running: close it to update the mods.", Pixel.Warn);
                else ClearStatus();
                return;
            }
            if (manifest == null)
            {
                Updater.InstallBundled(gameDir, OnProgress);
                RefreshModRows();
                ClearStatus();
                return;
            }
            if (!Updater.BepInExInstalled(gameDir))
            {
                Updater.InstallBepInEx(gameDir, manifest, OnProgress);
                Updater.SetModsEnabled(gameDir, true);
            }
            Updater.RemoveObsolete(gameDir, manifest);
            Updater.CleanupOldFiles(gameDir, manifest);
            var updatedFrom = new Dictionary<string, string>();
            foreach (var m in manifest.Mods)
            {
                if (!Updater.ModWanted(m) || Updater.ModUpToDate(gameDir, m)) continue;
                updatedFrom[m.Id] = Updater.InstalledModVersion(gameDir, m);
                Updater.InstallMod(gameDir, manifest, m, OnProgress);
            }
            RefreshModRows(updatedFrom);
            ClearStatus();
        }

        /// <summary>BepInEx absent, ou un mod coche a installer / mettre a jour (derniere release ou copie embarquee).</summary>
        private bool SomethingToInstall()
        {
            if (gameDir == null) return false;
            if (!Updater.BepInExInstalled(gameDir)) return true;
            foreach (var m in AllMods())
            {
                if (!Updater.ModWanted(m)) continue;
                if (manifest != null)
                {
                    if (!Updater.ModUpToDate(gameDir, m)) return true;
                }
                else
                {
                    string bundled = Updater.BundledModVersion(m);
                    if (bundled != null && Updater.IsOlder(Updater.InstalledModVersion(gameDir, m), bundled)) return true;
                }
            }
            return false;
        }

        private void UninstallAll()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("Close MINDNIGHT before uninstalling.", Pixel.Warn);
                return;
            }
            var answer = MessageBox.Show(this,
                "Remove BepInEx and all the mods from MINDNIGHT?\n\nThe game goes back to vanilla. Your exported games in Documents are kept. Tick a mod and click PLAY MODDED later to install everything again.",
                "Uninstall all mods", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            RunBusy(BusyKind.Other, () =>
            {
                Updater.UninstallAll(gameDir);
                RefreshModRows();
                SetStatus("Everything was uninstalled: MINDNIGHT is vanilla again.", Pixel.Warn);
            }, "Uninstall failed: ");
        }

        /// <summary>
        /// Remet les reglages de tous les mods a leurs valeurs par defaut : supprime BepInEx/config/plimpton.mindnight.*.cfg.
        /// Les autres fichiers des mods (caches, captures) et BepInEx.cfg ne sont pas touches.
        /// </summary>
        private void ResetModSettings()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("Close MINDNIGHT first to reset the mod settings.", Pixel.Warn);
                return;
            }
            if (Updater.ModSettingsFiles(gameDir).Count == 0)
            {
                SetStatus("The mod settings are already the defaults.", Pixel.TextGray);
                return;
            }
            var answer = MessageBox.Show(this,
                "Reset the settings of every mod to their defaults?\n\nThe mods' settings files (BepInEx\\config\\plimpton.mindnight.*.cfg) are deleted, and each mod writes them again with its default values the next time MINDNIGHT starts.",
                "Reset mod settings", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            RunBusy(BusyKind.Other, () =>
            {
                if (Updater.IsGameRunning())
                {
                    SetStatus("Close MINDNIGHT first to reset the mod settings.", Pixel.Warn);
                    return;
                }
                int n = Updater.ResetModSettings(gameDir);
                if (n == 0) SetStatus("The mod settings are already the defaults.", Pixel.TextGray);
                else SetStatus("Mod settings reset: every mod starts with its default settings next time.", Pixel.Agent);
            }, "Reset failed: ");
        }

        /// <summary>Joue sans mods : chargeur de mods (doorstop) coupe, rien n'est retire et les cases cochees ne changent pas.</summary>
        private void PlayVanilla()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("MINDNIGHT is already running.", Pixel.Warn);
                return;
            }
            RunBusy(BusyKind.Vanilla, () =>
            {
                if (Updater.BepInExInstalled(gameDir))
                {
                    Updater.SetModsEnabled(gameDir, false);
                    if (Updater.ModsEnabled(gameDir))
                        throw new InvalidOperationException("the mod loader can't be turned off (doorstop_config.ini is missing). Use [uninstall all] to play vanilla.");
                }
                LaunchGame("Launching MINDNIGHT without mods...");
            });
        }

        /// <summary>Joue avec les mods : applique la selection, installe ou met a jour ce qui manque, active le chargeur, lance.</summary>
        private void PlayModded()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("MINDNIGHT is already running.", Pixel.Warn);
                return;
            }
            RunBusy(BusyKind.Modded, () =>
            {
                // Derniere verification juste avant de lancer : un mod a pu etre publie entre-temps.
                updateProblem = false;
                try { manifest = Updater.FetchManifest(); checkedForUpdates = true; }
                catch (Exception ex) { manifest = null; NoteUpdateProblem(UpdateFailure(ex)); }
                if (!AnyModWanted())
                {
                    // cases decochees entre-temps (panneau des mods du jeu) : PLAY MODDED disparait
                    RefreshModRows();
                    ClearStatus();
                    return;
                }
                Updater.ClearUninstalled();
                foreach (var m in AllMods()) Updater.ApplyModChoice(gameDir, m, Updater.ModWanted(m));
                TryEnsureMods();
                string problem = ModdedProblem();
                if (problem == null && updateProblem)
                {
                    // mods presents mais peut-etre en retard : le joueur choisit (PLAY ANYWAY ou CANCEL)
                    BeginInvoke(new Action(OpenPopup));
                    return;
                }
                Updater.SetModsEnabled(gameDir, true);
                if (problem != null)
                {
                    SetStatus(problem, Pixel.Hacker);
                    return;
                }
                LaunchGame("Launching MINDNIGHT with mods...");
            });
        }

        /// <summary>Ce qui manque encore pour jouer avec les mods apres l'installation (pas de connexion ni de copie embarquee).</summary>
        private string ModdedProblem()
        {
            if (!Updater.BepInExInstalled(gameDir)) return "BepInEx (the mod loader) could not be installed. Check your internet connection and try again.";
            foreach (var m in AllMods())
                if (Updater.ModWanted(m) && File.Exists(Updater.ModPath(gameDir, m))) return null;
            return "The ticked mods could not be installed. Check your internet connection and try again.";
        }

        /// <summary>Lance le jeu par Steam (sinon directement l'exe), puis ferme le launcher.</summary>
        private void LaunchGame(string message)
        {
            SetStatus(message, Pixel.Agent);
            try
            {
                Process.Start(new ProcessStartInfo("steam://rungameid/" + Info.SteamAppId) { UseShellExecute = true });
            }
            catch
            {
                Process.Start(new ProcessStartInfo(Path.Combine(gameDir, Info.GameExe)) { UseShellExecute = true, WorkingDirectory = gameDir });
            }
            launching = true;
            System.Threading.Thread.Sleep(2500);
            BeginInvoke(new Action(Close));
        }

        private void ChooseGameDir()
        {
            using (var dlg = new FolderBrowserDialog { Description = "Select the MINDNIGHT game folder (the one containing MINDNIGHT.exe)" })
            {
                if (gameDir != null) dlg.SelectedPath = gameDir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!GameLocator.IsGameDir(dlg.SelectedPath))
                {
                    SetStatus("MINDNIGHT.exe is not in that folder.", Pixel.Hacker);
                    return;
                }
                LauncherSettings.Set("GameDir", dlg.SelectedPath);
                RunStartup();
            }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) background?.Dispose();
            base.Dispose(disposing);
        }
    }
}
