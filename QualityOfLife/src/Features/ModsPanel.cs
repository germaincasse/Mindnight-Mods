using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Petit panneau des mods, ouvert en cliquant sur les lignes "vX loaded" en bas de l'ecran (menu principal) :
    /// une case par mod installe. Un mod decoche ne sera plus charge au prochain lancement du jeu : sa DLL est renommee
    /// en .disabled (BepInEx ne charge que les .dll), comme le fait le launcher, et le choix est ecrit dans les
    /// reglages du launcher (%APPDATA%\MindnightModsLauncher\settings.ini, ModOff.Id) pour qu'il affiche le meme etat.
    /// </summary>
    internal static class ModsPanel
    {
        private sealed class ModInfoRow
        {
            public string Id, Name, Folder, File, ApiType;
            public Image Check;
            public Text State;
        }

        private static readonly ModInfoRow[] Mods =
        {
            new ModInfoRow { Id = "QualityOfLife", Name = "Quality Of Life", Folder = "QualityOfLife", File = "QualityOfLife.dll", ApiType = "QualityOfLife.Plugin" },
            new ModInfoRow { Id = "MoreGamemodes", Name = "More Game Modes", Folder = "MoreGamemodes", File = "MoreGamemodes.dll", ApiType = "MoreGamemodes.Api" },
        };

        // Renommages qui n'ont pas pu se faire tout de suite (fichier occupe) : refaits a la fermeture du jeu.
        private static readonly Dictionary<string, bool> pending = new Dictionary<string, bool>();
        private static bool quitHooked;

        private static RectTransform blocker;
        private static Text hint;

        public static bool IsOpen => blocker != null && blocker.gameObject.activeSelf;

        private static string DllPath(ModInfoRow m) => Path.Combine(Path.Combine(Paths.PluginPath, m.Folder), m.File);
        private static string OffPath(ModInfoRow m) => DllPath(m) + ".disabled";
        private static bool Installed(ModInfoRow m) => System.IO.File.Exists(DllPath(m)) || System.IO.File.Exists(OffPath(m));
        private static bool Wanted(ModInfoRow m) => pending.TryGetValue(m.Id, out var on) ? on : System.IO.File.Exists(DllPath(m));
        private static bool LoadedNow(ModInfoRow m) => AccessTools.TypeByName(m.ApiType) != null;

        public static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public static void Open()
        {
            Build();
            Refresh();
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
        }

        public static void Close()
        {
            if (blocker != null) blocker.gameObject.SetActive(false);
        }

        private static void Refresh()
        {
            foreach (var m in Mods)
            {
                if (m.Check == null) continue;
                bool installed = Installed(m);
                m.Check.transform.parent.gameObject.SetActive(installed);
                if (!installed) continue;
                bool on = Wanted(m), now = LoadedNow(m);
                m.Check.sprite = PixelArt.Checkbox(on);
                m.State.text = on == now ? (now ? "loaded" : "off")
                    : on ? "<color=#3DD13D>on at next start</color>" : "<color=#ED1C25>off at next start</color>";
            }
        }

        private static void Set(ModInfoRow m, bool on)
        {
            WriteLauncherSetting("ModOff." + m.Id, on ? "0" : "1");
            if (!Rename(m, on))
            {
                pending[m.Id] = on;
                HookQuit();
            }
            else pending.Remove(m.Id);
            Plugin.Log.LogInfo($"Mods panel: {m.Name} {(on ? "on" : "off")} at next start.");
            Refresh();
        }

        /// <summary>Met la DLL en place, ou de cote. Faux si le fichier n'a pas pu etre renomme maintenant.</summary>
        private static bool Rename(ModInfoRow m, bool on)
        {
            try
            {
                string dll = DllPath(m), off = OffPath(m);
                if (on)
                {
                    if (!System.IO.File.Exists(off)) return true;
                    if (System.IO.File.Exists(dll)) System.IO.File.Delete(off);
                    else System.IO.File.Move(off, dll);
                }
                else if (System.IO.File.Exists(dll))
                {
                    if (System.IO.File.Exists(off)) System.IO.File.Delete(off);
                    System.IO.File.Move(dll, off);
                }
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Mods panel: could not rename {m.File} now ({e.Message}), retrying when the game closes.");
                return false;
            }
        }

        private static void HookQuit()
        {
            if (quitHooked) return;
            quitHooked = true;
            Application.quitting += () =>
            {
                foreach (var kv in pending)
                {
                    var m = Array.Find(Mods, x => x.Id == kv.Key);
                    if (m != null) Rename(m, kv.Value);
                }
            };
        }

        /// <summary>Reglages du launcher : une ligne "cle=valeur" par reglage, la notre remplace l'ancienne.</summary>
        private static void WriteLauncherSetting(string key, string value)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindnightModsLauncher");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "settings.ini");
                var lines = System.IO.File.Exists(file) ? new List<string>(System.IO.File.ReadAllLines(file)) : new List<string>();
                lines.RemoveAll(l =>
                {
                    int i = l.IndexOf('=');
                    return i > 0 && l.Substring(0, i).Trim() == key;
                });
                lines.Add(key + "=" + value);
                System.IO.File.WriteAllLines(file, lines.ToArray());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Mods panel: launcher settings not saved: " + e.Message);
            }
        }

        private static void Build()
        {
            if (blocker != null) return;

            var dim = UIKit.Image(Overlay.Root, "QolModsPanel", null, Theme.Blocker, true);
            blocker = dim.rectTransform.Stretch();
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Close);

            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            panelImg.gameObject.AddComponent<QolClickSink>(); // un clic dans le cadre ne le ferme pas
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 300));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(28, 28, 20, 22);
            vl.spacing = 6;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Line(panel, "MODS", 36, Theme.White, 42);
            Line(panel, "Untick a mod to stop loading it. Changes apply the next time you start MINDNIGHT.", 20, Theme.TextGray, 48);

            foreach (var m in Mods)
            {
                var mod = m;
                var row = UIKit.FlatButton(panel, "Row_" + m.Id, null, 0, Color.white, Theme.White, () => Set(mod, !Wanted(mod)));
                var cb = row.colors;
                cb.normalColor = new Color(1, 1, 1, 0f);
                cb.highlightedColor = new Color(1, 1, 1, 0.07f);
                cb.pressedColor = new Color(1, 1, 1, 0.12f);
                cb.selectedColor = new Color(1, 1, 1, 0f);
                cb.colorMultiplier = 1f;
                row.colors = cb;
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
                m.Check = UIKit.Image(row.transform, "Check", PixelArt.Checkbox(true), Color.white);
                m.Check.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(20, 20));
                var name = UIKit.Text(row.transform, "Name", m.Name, 26, Theme.White, TextAnchor.MiddleLeft);
                name.rectTransform.Stretch(40, 0, 0, 0);
                m.State = UIKit.Text(row.transform, "State", "", 20, Theme.TextGray, TextAnchor.MiddleRight);
                m.State.supportRichText = true;
                m.State.rectTransform.Stretch(0, 0, 8, 0);
                UIKit.Tooltip(row.targetGraphic.gameObject, m.Id == "QualityOfLife"
                    ? "Turning Quality Of Life off also removes this panel: turn it back on from the launcher."
                    : "Custom game modes (Payload, Alphas). Every player of such a game needs it.");
            }

            hint = Line(panel, "The launcher shows the same choice.", 18, Theme.TextGray, 30);

            var close = UIKit.GameButton(panel, "Close", "CLOSE", 24, Close);
            close.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;

            blocker.gameObject.SetActive(false);
        }

        private static Text Line(RectTransform parent, string text, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Line", text, size, color, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }
    }
}
