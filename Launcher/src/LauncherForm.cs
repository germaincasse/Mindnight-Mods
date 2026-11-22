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
        private const float W = 960f, H = 540f;

        private class Widget
        {
            public RectangleF Rect;
            public Action Click;
            public Func<bool> Enabled = () => true;
            public Action<Graphics, Widget> Draw;
            public bool Hover, Pressed;
            /// <summary>Infobulle affichee au survol (texte calcule a l'affichage, peut dependre de l'etat).</summary>
            public Func<string> Tip;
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

        private readonly List<Widget> widgets = new List<Widget>();
        private readonly List<ModRow> modRows = new List<ModRow>();
        private readonly List<Widget> rowWidgets = new List<Widget>();
        private const float RowStep = 88f;
        private float scale = 1f;
        private Bitmap background;
        private Widget pressed;

        private string gameDir;
        private Manifest manifest;
        private bool modsEnabled = true;
        private volatile bool busy;
        private string status = "Starting...";
        private Color statusColor = Pixel.TextGray;
        private float progress = -1f;

        public LauncherForm()
        {
            Text = "MINDNIGHT Mods Launcher";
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
            Shown += (s, e) => RunStartup();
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
            widgets.Add(new Widget { Rect = new RectangleF(882, 12, 32, 28), Click = () => WindowState = FormWindowState.Minimized, Draw = DrawMinimize });
            widgets.Add(new Widget { Rect = new RectangleF(918, 12, 32, 28), Click = Close, Draw = DrawClose });

            // Activer / desactiver tous les mods (doorstop_config.ini)
            widgets.Add(new Widget
            {
                Rect = new RectangleF(578, 170, 330, 30),
                Click = ToggleMods,
                Enabled = () => !busy && gameDir != null,
                Tip = () => modsEnabled
                    ? "Untick to play the vanilla game: BepInEx (the mod loader) is turned off, nothing is removed."
                    : "Tick to turn the mods back on. Anything missing (BepInEx, mods) is installed.",
                Draw = (g, w) =>
                {
                    var pal = new Dictionary<char, Color> { ['b'] = Color.FromArgb(138, 138, 138), ['d'] = Color.FromArgb(26, 26, 26), ['g'] = Pixel.Agent };
                    Pixel.Pattern(g, modsEnabled ? Pixel.CheckOn : Pixel.CheckOff, pal, w.Rect.X + 2, w.Rect.Y + 5, 2);
                    Pixel.DrawText(g, modsEnabled ? "MODS ENABLED" : "MODS DISABLED (vanilla game)", 24, w.Hover ? Color.White : (modsEnabled ? Pixel.Text : Pixel.TextGray), w.Rect.X + 32, w.Rect.Y + 2, false);
                },
            });

            // Tout desinstaller (BepInEx + mods), avec confirmation
            widgets.Add(new Widget
            {
                Rect = new RectangleF(770, 388, 140, 20),
                Click = UninstallAll,
                Enabled = () => !busy && gameDir != null,
                Tip = () => "Removes BepInEx and every mod from the MINDNIGHT folder. Your exported games in Documents are kept.",
                Draw = (g, w) =>
                {
                    var s = Pixel.Measure(g, "[uninstall all]", 16);
                    Pixel.DrawText(g, "[uninstall all]", 16, w.Hover ? Pixel.Hacker : Pixel.TextGray, w.Rect.Right - s.Width, w.Rect.Y);
                },
            });

            // Bouton JOUER, style des boutons clairs du jeu
            widgets.Add(new Widget
            {
                Rect = new RectangleF(560, 462, 360, 58),
                Click = Play,
                Enabled = () => !busy && gameDir != null,
                Tip = () => modsEnabled
                    ? "Installs or updates what is missing, then starts MINDNIGHT through Steam. Starting the game from Steam also loads the mods."
                    : "Starts MINDNIGHT through Steam, without mods (MODS ENABLED is unticked).",
                Draw = (g, w) =>
                {
                    bool en = w.Enabled();
                    Color fill = !en ? Color.FromArgb(90, 90, 90) : w.Pressed ? Color.FromArgb(180, 180, 180) : w.Hover ? Color.FromArgb(240, 240, 240) : Color.FromArgb(214, 214, 214);
                    Pixel.Frame(g, w.Rect, fill, en ? Color.FromArgb(250, 250, 250) : Color.FromArgb(110, 110, 110), en ? Color.FromArgb(130, 130, 130) : Color.FromArgb(70, 70, 70), 3);
                    Pixel.DrawTextCentered(g, busy ? "PLEASE WAIT..." : "PLAY", 44, en ? Color.FromArgb(46, 46, 46) : Color.FromArgb(60, 60, 60), w.Rect);
                },
            });

            // Ko-fi : tasse pixel art, "buy me a coffee!" en dessous
            widgets.Add(new Widget
            {
                Rect = new RectangleF(40, 398, 132, 84),
                Click = () => OpenUrl(Info.KofiUrl),
                Tip = () => "Like the mods? You can support them on Ko-fi :)",
                Draw = (g, w) =>
                {
                    var logo = Pixel.KofiLogo();
                    if (logo != null)
                    {
                        float lw = w.Hover ? 70f : 64f, lh = lw * logo.Height / logo.Width;
                        var old = g.InterpolationMode;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(logo, w.Rect.X + (w.Rect.Width - lw) / 2f, w.Rect.Y + 50 - lh, lw, lh);
                        g.InterpolationMode = old;
                    }
                    var s = Pixel.Measure(g, "buy me a coffee!", 20);
                    Pixel.DrawText(g, "buy me a coffee!", 20, w.Hover ? Color.White : Pixel.Kofi, w.Rect.X + (w.Rect.Width - s.Width) / 2f, w.Rect.Y + 56);
                },
            });

            // Changer le dossier du jeu
            widgets.Add(new Widget
            {
                Rect = new RectangleF(40, 494, 470, 18),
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

            // Lien GitHub
            widgets.Add(new Widget
            {
                Rect = new RectangleF(40, 514, 500, 18),
                Click = () => OpenUrl(Info.RepoUrl),
                Tip = () => checkedForUpdates && manifest == null
                    ? "GitHub can't be reached right now: no update check, the launcher installs the mods it carries. Click to open the project page."
                    : "The launcher updates itself and the mods from GitHub every time it starts. Click to open the project page.",
                Draw = (g, w) =>
                {
                    string v = "launcher v" + Info.VersionText + "  ";
                    Pixel.DrawText(g, v, 16, Pixel.TextDim, w.Rect.X, w.Rect.Y);
                    float x = w.Rect.X + Pixel.Measure(g, v, 16).Width;
                    LauncherUpdateState(out string state, out Color color);
                    Pixel.DrawText(g, state + "  ", 16, color, x, w.Rect.Y);
                    x += Pixel.Measure(g, state + "  ", 16).Width;
                    Pixel.DrawText(g, "[github]", 16, w.Hover ? Color.White : Pixel.Link, x, w.Rect.Y);
                },
            });
        }

        private bool checkedForUpdates;

        /// <summary>Etat du launcher par rapport a la derniere release GitHub.</summary>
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
                if (gameDir != null)
                {
                    foreach (var name in new[] { "mindnight_wallpaper_4k_sunset.png", "AlbumArtwork.jpg" })
                    {
                        string p = Path.Combine(gameDir, "ost", name);
                        if (!File.Exists(p)) continue;
                        try { img = Pixel.LoadImage(p); break; } catch { }
                    }
                }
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (background == null || background.Width != ClientSize.Width || background.Height != ClientSize.Height) BuildBackground();
            g.DrawImageUnscaled(background, 0, 0);
            g.ScaleTransform(scale, scale);
            Pixel.Setup(g);

            // Titre avec decalage RVB, comme le logo du jeu
            Pixel.DrawText(g, "MINDNIGHT", 84, Color.FromArgb(200, 237, 28, 37), 44, 34, false);
            Pixel.DrawText(g, "MINDNIGHT", 84, Color.FromArgb(200, 0, 190, 230), 52, 34, false);
            Pixel.DrawText(g, "MINDNIGHT", 84, Color.White, 48, 34, false);
            Pixel.DrawText(g, "MODS LAUNCHER", 30, Pixel.TextGray, 52, 124);
            Pixel.DrawText(g, "community mods by Plimpton", 20, Pixel.TextDim, 52, 158);

            // Panneau des mods
            var panel = new RectangleF(560, 120, 360, 292);
            Pixel.Frame(g, panel, Pixel.Panel, Color.FromArgb(200, 80, 80, 80), Color.FromArgb(200, 12, 12, 12));
            Pixel.DrawText(g, "MODS", 30, Pixel.Text, 578, 132);
            Pixel.Fill(g, Color.FromArgb(70, 70, 70), 578, 206, 324, 2);

            float y = 214;
            foreach (var row in modRows)
            {
                // case a cocher + nom : dessines par le widget de la ligne (survol, clic)
                Pixel.DrawText(g, "Installed: " + (row.Installed != null ? "v" + row.Installed : "no"), 16, Pixel.TextGray, 580, y + 33);
                Pixel.DrawText(g, "Latest: " + (row.Latest != null ? "v" + row.Latest : "?"), 16, Pixel.TextGray, 760, y + 33);
                Pixel.DrawText(g, row.State, 18, row.StateColor, 580, y + 50);
                if (!string.IsNullOrEmpty(row.Note))
                    Pixel.DrawText(g, row.Note, 14, row.NoteColor, 580, y + 70);
                y += RowStep;
            }
            if (manifest != null && !string.IsNullOrEmpty(manifest.Date))
                Pixel.DrawText(g, "Last release: " + manifest.Date, 14, Pixel.TextDim, 580, 392);

            // Statut + progression ; sans message, ce qui n'est pas pret (BepInEx absent, mod pas installe...)
            string shownStatus = status;
            Color shownColor = statusColor;
            if (string.IsNullOrEmpty(status) && !busy)
            {
                string problem = Diagnose();
                if (problem != null) { shownStatus = problem; shownColor = Pixel.Warn; }
            }
            Pixel.DrawText(g, shownStatus, 18, shownColor, 562, 418);
            if (progress >= 0f)
            {
                var bar = new RectangleF(560, 442, 360, 12);
                Pixel.Fill(g, Pixel.Dark, bar.X, bar.Y, bar.Width, bar.Height);
                Pixel.Fill(g, Pixel.Agent, bar.X + 2, bar.Y + 2, (bar.Width - 4) * Math.Min(1f, progress), bar.Height - 4);
            }

            foreach (var w in widgets) w.Draw(g, w);
            DrawTooltip(g);
        }

        /// <summary>Ce qui n'est pas pret pour jouer avec les mods (null si tout va bien).</summary>
        private string Diagnose()
        {
            if (gameDir == null || !modsEnabled) return null;
            try
            {
                if (!Updater.BepInExInstalled(gameDir)) return "BepInEx (the mod loader) is not installed yet: click PLAY.";
                if (!Updater.ModsEnabled(gameDir)) return "The mod loader is turned off: untick and tick MODS ENABLED.";
                foreach (var m in AllMods())
                    if (Updater.ModWanted(m) && !File.Exists(Updater.ModPath(gameDir, m)))
                        return m.Name + " is ticked but not installed yet: click PLAY.";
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
            // retour a la ligne mot par mot
            var lines = new List<string>();
            string line = "";
            foreach (var word in text.Split(' '))
            {
                string attempt = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Pixel.Measure(g, attempt, size).Width > maxW) { lines.Add(line); line = word; }
                else line = attempt;
            }
            if (line.Length > 0) lines.Add(line);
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
                if (widgets[i].Rect.Contains(lp) && widgets[i].Enabled()) return widgets[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var hit = HitTest(e.Location);
            mouse = Logical(e.Location);
            bool changed = hit != null && hit.Tip != null; // l'infobulle suit la souris
            foreach (var w in widgets)
            {
                bool h = w == hit;
                if (w.Hover != h) { w.Hover = h; changed = true; }
            }
            Cursor = hit != null ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            foreach (var w in widgets) w.Hover = false;
            Invalidate();
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            pressed = HitTest(e.Location);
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

        private void RunStartup()
        {
            busy = true;
            Invalidate();
            Task.Run(() =>
            {
                try
                {
                    Startup();
                }
                catch (Exception ex)
                {
                    SetStatus("Error: " + ex.Message, Pixel.Hacker);
                }
                finally
                {
                    busy = false;
                    BeginInvoke(new Action(Invalidate));
                }
            });
        }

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
            modsEnabled = !Updater.Uninstalled && (Updater.ModsEnabled(gameDir) || !Updater.BepInExInstalled(gameDir));
            if (!Updater.IsGameRunning())
            {
                // Case principale et cases des mods synchronisees : mods coupes = toutes les cases decochees,
                // et plus aucun mod coche = mods coupes.
                foreach (var m in AllMods())
                    try { Updater.ApplyModChoice(gameDir, m, modsEnabled && Updater.ModWanted(m)); } catch { }
                if (modsEnabled && !AnyModWanted() && Updater.BepInExInstalled(gameDir))
                {
                    Updater.SetModsEnabled(gameDir, false);
                    modsEnabled = false;
                }
            }
            RefreshModRows();

            ClearStatus();
            try
            {
                manifest = Updater.FetchManifest();
                checkedForUpdates = true;
            }
            catch (Exception ex)
            {
                checkedForUpdates = true;
                manifest = null;
                if (!Updater.IsGameRunning()) try { Updater.CleanupOldFiles(gameDir, null); } catch { }
                Debug.WriteLine(ex.Message);
                // GitHub injoignable : le launcher installe la copie du mod qu'il embarque.
                if (modsEnabled) EnsureMods();
                else RefreshModRows();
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
            if (modsEnabled) EnsureMods();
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
            BeginInvoke(new Action(() =>
            {
                modRows.Clear();
                modRows.AddRange(rows);
                BuildRowWidgets();
                Invalidate();
            }));
        }

        /// <summary>Une case a cocher par mod (liste de mods a la carte, meme s'il n'y en a qu'un pour l'instant).</summary>
        private void BuildRowWidgets()
        {
            foreach (var w in rowWidgets) widgets.Remove(w);
            rowWidgets.Clear();
            float y = 214;
            foreach (var r in modRows)
            {
                var row = r;
                var w = new Widget
                {
                    Rect = new RectangleF(576, y, 330, 34),
                    Click = () => ToggleMod(row.Entry),
                    Enabled = () => !busy && gameDir != null,
                    Tip = () => RowTip(row),
                    Draw = (g, wd) =>
                    {
                        var pal = new Dictionary<char, Color> { ['b'] = Color.FromArgb(138, 138, 138), ['d'] = Color.FromArgb(26, 26, 26), ['g'] = Pixel.Agent };
                        Pixel.Pattern(g, row.Enabled ? Pixel.CheckOn : Pixel.CheckOff, pal, wd.Rect.X + 4, wd.Rect.Y + 9, 2);
                        Color nameColor = wd.Hover ? Color.White : (row.Enabled ? Pixel.Text : Pixel.TextGray);
                        Pixel.DrawText(g, row.Entry.Name, 30, nameColor, wd.Rect.X + 34, wd.Rect.Y);
                    },
                };
                rowWidgets.Add(w);
                widgets.Add(w);
                y += RowStep;
            }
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
                : row.Installed == null ? " Ticked but not installed yet: click PLAY to install it."
                : " Untick to stop loading it.";
            return what + (row.Installed != null ? where : "") + state;
        }

        private void ToggleMod(ModEntry mod)
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("Close MINDNIGHT to change the mods.", Pixel.Warn);
                return;
            }
            busy = true;
            Invalidate();
            bool target = !Updater.ModWanted(mod);
            Task.Run(() =>
            {
                try
                {
                    Updater.ApplyModChoice(gameDir, mod, target);
                    if (target) Updater.ClearUninstalled();
                    bool any = AnyModWanted();
                    if (any != modsEnabled)
                    {
                        if (any && !Updater.BepInExInstalled(gameDir)) EnsureMods();
                        Updater.SetModsEnabled(gameDir, any);
                        modsEnabled = any;
                    }
                    if (target) EnsureMods();
                    else RefreshModRows();
                    ClearStatus();
                }
                catch (Exception ex)
                {
                    SetStatus("Error: " + ex.Message, Pixel.Hacker);
                }
                finally
                {
                    busy = false;
                    BeginInvoke(new Action(Invalidate));
                }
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
                int installed = Updater.InstallBundled(gameDir, OnProgress);
                RefreshModRows();
                ClearStatus();
                return;
            }
            if (!Updater.BepInExInstalled(gameDir))
            {
                Updater.InstallBepInEx(gameDir, manifest, OnProgress);
                Updater.SetModsEnabled(gameDir, true);
            }
            int updated = Updater.RemoveObsolete(gameDir, manifest);
            Updater.CleanupOldFiles(gameDir, manifest);
            var updatedFrom = new Dictionary<string, string>();
            foreach (var m in manifest.Mods)
            {
                if (!Updater.ModWanted(m) || Updater.ModUpToDate(gameDir, m)) continue;
                updatedFrom[m.Id] = Updater.InstalledModVersion(gameDir, m);
                Updater.InstallMod(gameDir, manifest, m, OnProgress);
                updated++;
            }
            RefreshModRows(updatedFrom);
            ClearStatus();
        }

        private void ToggleMods()
        {
            busy = true;
            bool target = !modsEnabled;
            Task.Run(() =>
            {
                try
                {
                    // MODS ENABLED coche ou decoche tous les mods
                    foreach (var m in AllMods()) Updater.ApplyModChoice(gameDir, m, target);
                    if (target)
                    {
                        Updater.ClearUninstalled();
                        EnsureMods();
                        Updater.SetModsEnabled(gameDir, true);
                        ClearStatus();
                    }
                    else
                    {
                        Updater.SetModsEnabled(gameDir, false);
                        ClearStatus();
                    }
                    modsEnabled = target;
                    RefreshModRows();
                }
                catch (Exception ex)
                {
                    SetStatus("Error: " + ex.Message, Pixel.Hacker);
                }
                finally
                {
                    busy = false;
                    BeginInvoke(new Action(Invalidate));
                }
            });
        }

        /// <summary>BepInEx absent, ou un mod coche a installer / mettre a jour (release GitHub ou copie embarquee).</summary>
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
                "Remove BepInEx and all the mods from MINDNIGHT?\n\nThe game goes back to vanilla. Your exported games in Documents are kept. Tick MODS ENABLED later to install everything again.",
                "Uninstall all mods", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            busy = true;
            Invalidate();
            Task.Run(() =>
            {
                try
                {
                    Updater.UninstallAll(gameDir);
                    modsEnabled = false;
                    RefreshModRows();
                    SetStatus("Everything was uninstalled: MINDNIGHT is vanilla again.", Pixel.Warn);
                }
                catch (Exception ex)
                {
                    SetStatus("Uninstall failed: " + ex.Message, Pixel.Hacker);
                }
                finally
                {
                    busy = false;
                    BeginInvoke(new Action(Invalidate));
                }
            });
        }

        private void Play()
        {
            if (Updater.IsGameRunning())
            {
                SetStatus("MINDNIGHT is already running.", Pixel.Warn);
                return;
            }
            busy = true;
            Invalidate();
            Task.Run(() =>
            {
                try
                {
                    // Derniere verification juste avant de lancer : un mod a pu etre publie entre-temps.
                    if (modsEnabled)
                    {
                        if (manifest != null) try { manifest = Updater.FetchManifest(); } catch { }
                        EnsureMods();
                    }
                    SetStatus("Launching MINDNIGHT...", Pixel.Agent);
                    try
                    {
                        Process.Start(new ProcessStartInfo("steam://rungameid/" + Info.SteamAppId) { UseShellExecute = true });
                    }
                    catch
                    {
                        Process.Start(new ProcessStartInfo(Path.Combine(gameDir, Info.GameExe)) { UseShellExecute = true, WorkingDirectory = gameDir });
                    }
                    System.Threading.Thread.Sleep(2500);
                    BeginInvoke(new Action(Close));
                }
                catch (Exception ex)
                {
                    SetStatus("Error: " + ex.Message, Pixel.Hacker);
                    busy = false;
                    BeginInvoke(new Action(Invalidate));
                }
            });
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
