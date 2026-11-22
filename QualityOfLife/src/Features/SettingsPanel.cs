using System;
using System.Collections.Generic;
using HarmonyLib;
using Mindnight;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Survol d'un element : callback (pour afficher l'aide d'une option).</summary>
    public class QolHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action OnEnter;
        public Action OnExit;
        public void OnPointerEnter(PointerEventData e) => OnEnter?.Invoke();
        public void OnPointerExit(PointerEventData e) => OnExit?.Invoke();
    }

    /// <summary>
    /// Panneau de parametres du mod, par categories. Menu principal (icone) et, en jeu, menu Echap : il remplace
    /// alors le menu du jeu et affiche ses reglages de son en plus petit, avec REPRENDRE / QUITTER LA PARTIE.
    /// </summary>
    internal static class SettingsPanel
    {
        private const float Width = 600f;
        private const float RowHeight = 36f;
        private const float SubRowHeight = 30f;
        private const string DefaultHint = "Hover an option to see what it does.";

        private static RectTransform blocker;
        private static Text hint;
        private static Button exportButton;
        private static Button sandboxButton;
        private static readonly List<FeatureToggle> rowToggles = new List<FeatureToggle>();
        private static readonly List<Image> rowChecks = new List<Image>();
        private static readonly List<Text> rowValues = new List<Text>();
        private static readonly List<Slider> rowSliders = new List<Slider>();
        private static RectTransform gameBox;
        private static readonly List<KeyValuePair<Slider, Func<float>>> soundSliders = new List<KeyValuePair<Slider, Func<float>>>();
        private static bool soundChanged;
        private static readonly Dictionary<string, RectTransform> pages = new Dictionary<string, RectTransform>();
        private static readonly Dictionary<string, Image> tabBgs = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Text> tabLabels = new Dictionary<string, Text>();
        private static string currentTab = Settings.CatPlayers;

        public static bool IsOpen => blocker != null && blocker.gameObject.activeSelf;

        public static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public static void Open()
        {
            Build();
            RefreshChecks();
            ShowTab(currentTab);
            exportButton.gameObject.SetActive(Store.Current != null);
            sandboxButton.gameObject.SetActive(Sandbox.CanStart);
            bool inGame = PlayManager.Instance != null;
            gameBox.gameObject.SetActive(inGame);
            if (inGame && SoundSettings.Instance != null)
                foreach (var kv in soundSliders) kv.Key.SetValueWithoutNotify(kv.Value());
            soundChanged = false;
            hint.text = DefaultHint;
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
        }

        public static void Close()
        {
            if (blocker == null || !blocker.gameObject.activeSelf) return;
            blocker.gameObject.SetActive(false);
            if (soundChanged && SoundSettings.Instance != null) SoundSettings.Instance.SaveSoundSettings();
            soundChanged = false;
        }

        public static void RefreshChecks()
        {
            for (int i = 0; i < rowToggles.Count; i++)
            {
                var t = rowToggles[i];
                if (t.Entry != null && rowChecks[i] != null) rowChecks[i].sprite = PixelArt.Checkbox(t.Entry.Value);
                if (t.Choice != null && rowValues[i] != null) rowValues[i].text = t.IsSlider ? t.Choice.Value + t.Suffix : "< " + t.Choice.Value + t.Suffix + " >";
                if (t.Choice != null && rowSliders[i] != null) rowSliders[i].SetValueWithoutNotify((t.Choice.Value - t.Min) / (float)Mathf.Max(1, t.Step));
            }
        }

        private static void ShowTab(string cat)
        {
            currentTab = cat;
            foreach (var kv in pages) kv.Value.gameObject.SetActive(kv.Key == cat);
            foreach (var kv in tabBgs) kv.Value.color = kv.Key == cat ? Theme.TabActive : Theme.TabIdle;
            foreach (var kv in tabLabels) kv.Value.color = kv.Key == cat ? Theme.White : Theme.Hex("#6E6E6E");
        }

        private static void Build()
        {
            if (blocker != null) return;

            var dim = UIKit.Image(Overlay.Root, "QolSettings", null, Theme.Blocker, true);
            blocker = dim.rectTransform.Stretch();
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Close);

            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(Width, 600));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(30, 30, 22, 22);
            vl.spacing = 4;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddText(panel, ModInfo.Name, 56, Theme.White, 56);
            AddText(panel, "by " + ModInfo.Author, 28, Theme.TextGray, 28);
            AddText(panel, "v" + ModInfo.Version + "  -  quality of life for MINDNIGHT", 18, Theme.TextDim, 30);

            // Onglets, facon onglets du chat du jeu (CHAT / VOTE HISTORY)
            var tabs = UIKit.Rect("Tabs", panel);
            tabs.gameObject.AddComponent<LayoutElement>().preferredHeight = 34;
            var th = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 0;
            th.childControlWidth = true;
            th.childControlHeight = true;
            th.childForceExpandWidth = true;
            th.childForceExpandHeight = true;
            tabBgs.Clear();
            tabLabels.Clear();
            foreach (var cat in Settings.Categories)
            {
                string c = cat;
                var b = UIKit.FlatButton(tabs, "Tab_" + c, c, 24, Theme.TabIdle, Theme.White, () => ShowTab(c));
                tabBgs[c] = (Image)b.targetGraphic;
                tabLabels[c] = b.GetComponentInChildren<Text>();
            }

            // Pages : meme hauteur pour toutes, pour que le panneau ne saute pas en changeant d'onglet
            float pageHeight = 0f;
            foreach (var cat in Settings.Categories)
            {
                float h = 12f;
                foreach (var t in Settings.Toggles)
                    if (t.Category == cat) h += (t.Label.StartsWith(" ") ? SubRowHeight : RowHeight) + 2f;
                pageHeight = Mathf.Max(pageHeight, h);
            }
            var pageArea = UIKit.Image(panel, "Pages", Theme.GameSprite("whitepixel"), Theme.Hex("#1E1E1EF0"), false);
            pageArea.gameObject.AddComponent<LayoutElement>().preferredHeight = pageHeight;
            rowToggles.Clear();
            rowChecks.Clear();
            rowValues.Clear();
            rowSliders.Clear();
            pages.Clear();
            foreach (var cat in Settings.Categories)
            {
                var page = UIKit.Rect("Page_" + cat, pageArea.transform).Stretch(10, 6, 10, 6);
                var pl = page.gameObject.AddComponent<VerticalLayoutGroup>();
                pl.spacing = 2;
                pl.childControlWidth = true;
                pl.childControlHeight = true;
                pl.childForceExpandWidth = true;
                pl.childForceExpandHeight = false;
                foreach (var t in Settings.Toggles)
                    if (t.Category == cat) AddRow(page, t);
                pages[cat] = page;
            }

            hint = AddText(panel, DefaultHint, 20, Theme.TextGray, 50);
            hint.alignment = TextAnchor.MiddleCenter;

            var buttons = UIKit.Rect("Buttons", panel);
            buttons.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
            var hl = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            exportButton = UIKit.GameButton(buttons, "Export", "EXPORT GAME", 24, ExportFeature.Export);
            UIKit.GameButton(buttons, "Folder", "EXPORTS FOLDER", 24, ExportFeature.OpenFolder);
            UIKit.GameButton(buttons, "Close", "CLOSE", 24, Close);

            sandboxButton = UIKit.GameButton(panel, "Sandbox", "OFFLINE TEST GAME", 24, () => { Close(); SandboxDialog.Open(); });
            sandboxButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
            var sbHover = sandboxButton.gameObject.AddComponent<QolHover>();
            sbHover.OnEnter = () => { if (hint != null) hint.text = "Fake local game (5 to 10 players) to try the mod. Nothing is sent to the server."; };
            sbHover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };

            AddKofi(panel);
            BuildGameBox(panel);

            blocker.gameObject.SetActive(false);
        }

        /// <summary>
        /// Encart en jeu, colle a droite du panneau : les 4 reglages de son du menu du jeu (en plus petit),
        /// REPRENDRE et QUITTER LA PARTIE (qui passe par la confirmation du jeu).
        /// </summary>
        private static void BuildGameBox(RectTransform panel)
        {
            var boxImg = UIKit.Image(panel, "GameBox", PixelArt.PanelFrame(), Color.white, true);
            gameBox = boxImg.rectTransform;
            gameBox.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            gameBox.Place(new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(14f, 0f), new Vector2(270f, 0f));
            var vl = gameBox.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(18, 18, 14, 18);
            vl.spacing = 4;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            gameBox.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddText(gameBox, "SOUND", 28, Theme.White, 34);
            soundSliders.Clear();
            AddSound("MASTER", () => SoundSettings.Instance.GetMasterVol(), v => SoundSettings.Instance.SetMasterVol(v));
            AddSound("FX", () => SoundSettings.Instance.GetFXVol(), v => SoundSettings.Instance.SetFXVol(v));
            AddSound("MUSIC", () => SoundSettings.Instance.GetMusicVol(), v => SoundSettings.Instance.SetMusicVol(v));
            AddSound("VOICE", () => SoundSettings.Instance.GetVoiceVol(), v => SoundSettings.Instance.SetVoiceVol(v));

            var spacer = UIKit.Rect("Space", gameBox);
            spacer.gameObject.AddComponent<LayoutElement>().preferredHeight = 10;

            var resume = UIKit.GameButton(gameBox, "Resume", "RESUME", 24, Close);
            resume.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
            var leave = UIKit.GameButton(gameBox, "Leave", "LEAVE GAME", 24, LeaveGame);
            leave.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
            gameBox.gameObject.SetActive(false);
        }

        private static void AddSound(string label, Func<float> get, Action<float> set)
        {
            var row = UIKit.Rect("Sound_" + label, gameBox);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;
            var txt = UIKit.Text(row, "Label", label, 20, Theme.TextGray, TextAnchor.MiddleLeft);
            txt.rectTransform.Stretch(0, 0, 0, 0);
            var slider = UIKit.Slider(row, "Slider", 0f, 1f, 1f, false, v =>
            {
                if (SoundSettings.Instance == null) return;
                set(v);
                soundChanged = true;
            });
            var srt = (RectTransform)slider.transform;
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.offsetMin = new Vector2(82f, 4f);
            srt.offsetMax = new Vector2(0f, -4f);
            soundSliders.Add(new KeyValuePair<Slider, Func<float>>(slider, () => SoundSettings.Instance != null ? get() : 1f));
        }

        /// <summary>QUITTER LA PARTIE : meme confirmation que le menu du jeu.</summary>
        private static void LeaveGame()
        {
            Close();
            var pm = PlayManager.Instance;
            if (pm == null) return;
            var screen = pm.ui.settingsScreen;
            if (screen != null) screen.BackToMenu();
            else pm.BackToMainMenu();
        }

        /// <summary>Petite tasse Ko-fi avec "buy me a coffee!" en dessous.</summary>
        private static void AddKofi(RectTransform parent)
        {
            var wrap = UIKit.Rect("Kofi", parent);
            wrap.gameObject.AddComponent<LayoutElement>().preferredHeight = 74;
            var logo = UIKit.Image(wrap, "KofiButton", PixelArt.KofiLogo(), Color.white, true);
            logo.preserveAspect = true;
            logo.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(60f, 48f));
            var b = logo.gameObject.AddComponent<Button>();
            b.targetGraphic = logo;
            b.transition = Selectable.Transition.ColorTint;
            var tint = ColorBlock.defaultColorBlock;
            tint.highlightedColor = new Color(1f, 0.85f, 0.85f, 1f);
            tint.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            b.colors = tint;
            b.onClick.AddListener(() => Application.OpenURL(ModInfo.KofiUrl));
            var label = UIKit.Text(wrap, "Label", "buy me a coffee!", 20, PixelArt.KofiRed, TextAnchor.LowerCenter);
            label.rectTransform.Stretch(0, 2, 0, 0);
            var hover = b.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = "Like the mod? You can support me on Ko-fi :)"; };
            hover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };
        }

        private static Text AddText(RectTransform parent, string s, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Text", s, size, color, TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        /// <summary>Ligne d'option avec un vrai slider (ex. taille du texte du chat).</summary>
        private static void AddSliderRow(RectTransform parent, FeatureToggle t)
        {
            var row = UIKit.Image(parent, "Row_" + t.Key, Theme.GameSprite("whitepixel"), new Color(1, 1, 1, 0f), true);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
            var label = UIKit.Text(row.transform, "Label", t.Label.Trim(), 28, Theme.White, TextAnchor.MiddleLeft);
            label.rectTransform.Stretch(6, 0, 0, 0);
            var value = UIKit.Text(row.transform, "Value", "", 26, Theme.Hex("#3DD13D"), TextAnchor.MiddleRight);
            value.rectTransform.Stretch(0, 0, 8, 0);
            int steps = Mathf.Max(1, (t.Max - t.Min) / Mathf.Max(1, t.Step));
            var slider = UIKit.Slider(row.transform, "Slider", 0, steps, (t.Choice.Value - t.Min) / (float)Mathf.Max(1, t.Step), true, v =>
            {
                int val = t.Min + Mathf.RoundToInt(v) * t.Step;
                if (t.Choice.Value != val) t.Choice.Value = val;
                value.text = val + t.Suffix;
            });
            var srt = (RectTransform)slider.transform;
            srt.anchorMin = new Vector2(1f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(1f, 0.5f);
            srt.sizeDelta = new Vector2(190f, -14f);
            srt.anchoredPosition = new Vector2(-86f, 0f);
            var hover = row.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = t.Hint; };
            hover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };
            rowToggles.Add(t);
            rowChecks.Add(null);
            rowValues.Add(value);
            rowSliders.Add(slider);
        }

        /// <summary>Ligne d'option : case a cocher, ou valeur qui defile au clic ("&lt; 115% &gt;").</summary>
        private static void AddRow(RectTransform parent, FeatureToggle t)
        {
            if (t.IsSlider)
            {
                AddSliderRow(parent, t);
                return;
            }
            bool sub = t.Label.StartsWith(" ");
            var row = UIKit.FlatButton(parent, "Row_" + t.Key, null, 0, Color.white, Theme.White, () =>
            {
                if (t.Entry != null) t.Entry.Value = !t.Entry.Value;
                else
                {
                    int i = Array.IndexOf(t.Values, t.Choice.Value);
                    t.Choice.Value = t.Values[(i + 1) % t.Values.Length];
                }
                RefreshChecks();
            });
            var cb = row.colors;
            cb.normalColor = new Color(1, 1, 1, 0f);
            cb.highlightedColor = new Color(1, 1, 1, 0.07f);
            cb.pressedColor = new Color(1, 1, 1, 0.12f);
            cb.selectedColor = new Color(1, 1, 1, 0f);
            cb.colorMultiplier = 1f;
            row.colors = cb;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = sub ? SubRowHeight : RowHeight;

            float indent = sub ? 36f : 6f;
            Image check = null;
            Text value = null;
            if (t.Entry != null)
            {
                check = UIKit.Image(row.transform, "Check", PixelArt.Checkbox(t.Entry.Value), Color.white);
                check.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(indent, 0), new Vector2(20, 20));
            }
            else
            {
                value = UIKit.Text(row.transform, "Value", "", 26, Theme.Hex("#3DD13D"), TextAnchor.MiddleRight);
                value.rectTransform.Stretch(0, 0, 8, 0);
            }

            var label = UIKit.Text(row.transform, "Label", t.Label.Trim(), sub ? 22 : 28, sub ? Theme.TextGray : Theme.White, TextAnchor.MiddleLeft);
            label.rectTransform.Stretch(t.Entry != null ? indent + 32 : indent, 0, 0, 0);

            var hover = row.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = t.Hint; };
            hover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };

            rowToggles.Add(t);
            rowChecks.Add(check);
            rowValues.Add(value);
            rowSliders.Add(null);
        }
    }

    /// <summary>Boutons d'acces au panneau : barre d'icones du menu principal et menu pause en jeu.</summary>
    internal static class MenuButtons
    {
        public static void InjectMainMenu(MainMenuScreen screen)
        {
            Theme.ResetCache();
            var options = Traverse.Create(screen).Field("btnOptions").GetValue<Button>();
            if (options == null)
            {
                Plugin.Log.LogWarning("Main menu options button not found, the mod settings stay reachable from the in-game menu.");
                return;
            }
            if (options.transform.parent.Find("btnQualityOfLife") != null) return;

            var go = UnityEngine.Object.Instantiate(options.gameObject, options.transform.parent, false);
            go.name = "btnQualityOfLife";
            go.transform.SetSiblingIndex(options.transform.GetSiblingIndex());
            var btn = go.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener(SettingsPanel.Open);

            Image icon = null;
            foreach (var img in go.GetComponentsInChildren<Image>(true))
                if (img.gameObject != go) { icon = img; break; }
            if (icon != null)
            {
                icon.sprite = PixelArt.QolIcon();
                icon.preserveAspect = true;
                icon.rectTransform.sizeDelta = PixelArt.QolIconSize;
            }
            UIKit.Tooltip(go, ModInfo.Name + " by " + ModInfo.Author + " (mod settings)");
            Plugin.Log.LogInfo("Main menu button added.");
            Features.Safe("play menu tile", SandboxButtons.InjectPlayMenu);
        }

        public static void InjectPauseMenu(PlayManager pm)
        {
            var screen = pm.ui.settingsScreen;
            if (screen == null || screen.transform.Find("QolSettingsButton") != null) return;
            var resume = screen.transform.Find("ResumeButton")?.GetComponent<Button>();
            var b = resume != null
                ? CloneButton(resume, screen.transform, "QolSettingsButton", ModInfo.Name, SettingsPanel.Open)
                : UIKit.GameButton(screen.transform, "QolSettingsButton", ModInfo.Name, 28, SettingsPanel.Open);
            ((RectTransform)b.transform).Place(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -30f), new Vector2(170f, 46f));
            var txt = b.GetComponentInChildren<Text>();
            if (txt != null) txt.fontSize = Mathf.Min(txt.fontSize, 30);
        }

        /// <summary>Duplique un bouton du jeu (meme style, sons, curseur) avec un autre texte et une autre action.</summary>
        public static Button CloneButton(Button source, Transform parent, string name, string label, Action onClick)
        {
            var go = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            go.name = name;
            go.SetActive(true);
            var btn = go.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener(() => onClick());
            var txt = go.GetComponentInChildren<Text>(true);
            if (txt != null) txt.text = label;
            var tt = go.GetComponent<TooltipTrigger>();
            if (tt != null) UnityEngine.Object.Destroy(tt);
            return btn;
        }
    }
}
