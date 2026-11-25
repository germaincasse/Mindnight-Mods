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
    /// Panneau de parametres du mod : toutes les options visibles d'un coup, en deux colonnes. Menu principal (icone)
    /// et, en jeu, menu Echap : il remplace alors le menu du jeu et affiche ses reglages de son en plus petit,
    /// avec REPRENDRE / QUITTER LA PARTIE.
    /// </summary>
    internal static class SettingsPanel
    {
        private const float ColumnWidth = 420f;
        private const float ColumnGap = 28f;
        private const float RowHeight = 36f;
        private const float SubRowHeight = 30f;
        private const string DefaultHint = "Hover an option to see what it does.";

        // Joueurs et partie a gauche, chat et divers a droite
        private static readonly string[][] Columns =
        {
            new[] { Settings.CatPlayers, Settings.CatGame },
            new[] { Settings.CatChat, Settings.CatMisc },
        };

        private static RectTransform blocker;
        private static Text hint;
        private static Button closeButton;
        private static readonly List<FeatureToggle> rowToggles = new List<FeatureToggle>();
        private static readonly List<Image> rowChecks = new List<Image>();
        private static readonly List<Text> rowValues = new List<Text>();
        private static readonly List<Slider> rowSliders = new List<Slider>();
        private static readonly List<Text> rowLabels = new List<Text>();
        private static readonly List<Color> rowLabelColors = new List<Color>();
        private static readonly List<Selectable> rowInputs = new List<Selectable>();
        private const string BannedNote = " <color=#ED1C25>Banned by the lobby host.</color>";

        /// <summary>Aide d'une option, avec une note en rouge si l'hote du lobby l'a interdite.</summary>
        private static string HintOf(FeatureToggle t) => t.Banned ? t.Hint + BannedNote : t.Hint;

        /// <summary>Un sprite d'icone vient d'arriver (drapeau du joueur) : mis a jour si le panneau est affiche.</summary>
        public static void RefreshIcons()
        {
            if (IsOpen) OptionIcons.Refresh();
        }

        private static RectTransform gameBox;
        private static readonly List<KeyValuePair<Slider, Func<float>>> soundSliders = new List<KeyValuePair<Slider, Func<float>>>();
        private static bool soundChanged;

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
            bool inGame = PlayManager.Instance != null;
            gameBox.gameObject.SetActive(inGame);
            closeButton.gameObject.SetActive(!inGame); // en jeu, RESUME fait la meme chose
            if (inGame && SoundSettings.Instance != null)
                foreach (var kv in soundSliders) kv.Key.SetValueWithoutNotify(kv.Value());
            soundChanged = false;
            hint.text = DefaultHint;
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
            RefreshIcons();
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
                if (t.Entry != null && rowChecks[i] != null) rowChecks[i].sprite = PixelArt.Checkbox(t.Entry.Value && !t.Banned);
                if (t.Choice != null && rowValues[i] != null) rowValues[i].text = t.IsSlider ? t.Choice.Value + t.Suffix : "< " + t.Choice.Value + t.Suffix + " >";
                if (t.Choice != null && rowSliders[i] != null) rowSliders[i].SetValueWithoutNotify((t.Choice.Value - t.Min) / (float)Mathf.Max(1, t.Step));
                ShowBanned(i, t.Banned);
            }
        }

        /// <summary>Option interdite par l'hote : libelle grise et barre, case ou slider bloque.</summary>
        private static void ShowBanned(int i, bool banned)
        {
            var label = rowLabels[i];
            if (label == null) return;
            label.color = banned ? Theme.Hex("#6E6E6E") : rowLabelColors[i];
            if (rowInputs[i] != null && rowInputs[i].interactable == banned) rowInputs[i].interactable = !banned;
            var strike = label.transform.Find("Strike");
            if (strike == null)
            {
                if (!banned) return;
                var img = UIKit.Image(label.transform, "Strike", Theme.GameSprite("whitepixel"), Theme.Hacker);
                strike = img.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-3f, 0f), new Vector2(10f, 3f));
            }
            if (banned) ((RectTransform)strike).sizeDelta = new Vector2(label.preferredWidth + 6f, 3f);
            if (strike.gameObject.activeSelf != banned) strike.gameObject.SetActive(banned);
        }

        private static void Build()
        {
            if (blocker != null) return;

            // Fond assombri : bloque les clics vers le jeu, mais cliquer a cote ne ferme pas le panneau.
            var dim = UIKit.Image(Overlay.Root, "QolSettings", null, Theme.Blocker, true);
            blocker = dim.rectTransform.Stretch();

            float width = ColumnWidth * 2f + ColumnGap + 60f;
            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 600));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(30, 30, 18, 22);
            vl.spacing = 4;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            AddText(panel, "Quality of Life mod", 52, Theme.White, 52);
            AddText(panel, "by " + ModInfo.Author + "   v" + ModInfo.Version, 22, Theme.TextGray, 28);

            var columns = UIKit.Rect("Columns", panel);
            var hl = columns.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = ColumnGap;
            hl.padding = new RectOffset(0, 0, 6, 0);
            hl.childAlignment = TextAnchor.UpperLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            rowToggles.Clear();
            rowChecks.Clear();
            rowValues.Clear();
            rowSliders.Clear();
            rowLabels.Clear();
            rowLabelColors.Clear();
            rowInputs.Clear();
            foreach (var cats in Columns)
            {
                var col = UIKit.Rect("Column", columns);
                var cle = col.gameObject.AddComponent<LayoutElement>();
                cle.preferredWidth = ColumnWidth;
                cle.minWidth = ColumnWidth;
                var cl = col.gameObject.AddComponent<VerticalLayoutGroup>();
                cl.spacing = 2;
                cl.childControlWidth = true;
                cl.childControlHeight = true;
                cl.childForceExpandWidth = true;
                cl.childForceExpandHeight = false;
                bool firstSection = true;
                foreach (var cat in cats)
                {
                    AddSection(col, cat, firstSection);
                    firstSection = false;
                    foreach (var t in Settings.Toggles)
                        if (t.Category == cat) AddRow(col, t);
                }
            }

            hint = AddText(panel, DefaultHint, 20, Theme.TextGray, 48);
            hint.alignment = TextAnchor.MiddleCenter;

            closeButton = UIKit.GameButton(panel, "Close", "Close", 24, Close);
            closeButton.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;

            BuildGameBox(panel);

            blocker.gameObject.SetActive(false);
        }

        /// <summary>Titre de section (PLAYERS, CHAT, GAME) avec un filet en dessous.</summary>
        private static void AddSection(RectTransform parent, string title, bool first)
        {
            var sec = UIKit.Rect("Section_" + title, parent);
            sec.gameObject.AddComponent<LayoutElement>().preferredHeight = first ? 30 : 42;
            var txt = UIKit.Text(sec, "Title", title, 24, Theme.Hex("#8C8C8C"), TextAnchor.LowerLeft);
            txt.rectTransform.Stretch(4, 4, 0, 0);
            var line = UIKit.Image(sec, "Line", Theme.GameSprite("whitepixel"), Theme.Hex("#3C3C3C"));
            line.rectTransform.anchorMin = new Vector2(0f, 0f);
            line.rectTransform.anchorMax = new Vector2(1f, 0f);
            line.rectTransform.pivot = new Vector2(0.5f, 0f);
            line.rectTransform.sizeDelta = new Vector2(0f, 2f);
            line.rectTransform.anchoredPosition = Vector2.zero;
        }

        /// <summary>
        /// En jeu, a droite du panneau : un encart SOUND (les 4 reglages de son du jeu, en plus petit), et en dessous,
        /// a part, REPRENDRE et QUITTER LA PARTIE (qui passe par la confirmation du jeu).
        /// </summary>
        private static void BuildGameBox(RectTransform panel)
        {
            gameBox = UIKit.Rect("GameBox", panel);
            gameBox.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            gameBox.Place(new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(14f, 0f), new Vector2(270f, 0f));
            var col = gameBox.gameObject.AddComponent<VerticalLayoutGroup>();
            col.spacing = 12;
            col.childControlWidth = true;
            col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            gameBox.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            soundBox = Frame(gameBox, "Sound");
            AddText(soundBox, "Sound", 28, Theme.White, 34);
            soundSliders.Clear();
            AddSound("Master", () => SoundSettings.Instance.GetMasterVol(), v => SoundSettings.Instance.SetMasterVol(v));
            AddSound("FX", () => SoundSettings.Instance.GetFXVol(), v => SoundSettings.Instance.SetFXVol(v));
            AddSound("Music", () => SoundSettings.Instance.GetMusicVol(), v => SoundSettings.Instance.SetMusicVol(v));
            AddSound("Voice", () => SoundSettings.Instance.GetVoiceVol(), v => SoundSettings.Instance.SetVoiceVol(v));

            var actions = Frame(gameBox, "Actions");
            var resume = UIKit.GameButton(actions, "Resume", "Resume", 24, Close);
            resume.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
            var leave = UIKit.GameButton(actions, "Leave", "Leave game", 24, LeaveGame);
            leave.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
            gameBox.gameObject.SetActive(false);
        }

        private static RectTransform soundBox;

        /// <summary>Cadre du jeu, qui prend la hauteur de son contenu.</summary>
        private static RectTransform Frame(RectTransform parent, string name)
        {
            var img = UIKit.Image(parent, name, PixelArt.PanelFrame(), Color.white, true);
            var vl = img.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(18, 18, 14, 18);
            vl.spacing = 6;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            return img.rectTransform;
        }

        private static void AddSound(string label, Func<float> get, Action<float> set)
        {
            var row = UIKit.Rect("Sound_" + label, soundBox);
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

        private static Text AddText(RectTransform parent, string s, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Text", s, size, color, TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }

        /// <summary>Icone de l'option a cette position ; rend la place qu'elle prend (0 si l'option n'en a pas).</summary>
        private static float AddIcon(Transform row, FeatureToggle t, float x) =>
            OptionIcons.Add(row, t.Key, x + OptionIcons.Slot / 2f) ? OptionIcons.Slot + OptionIcons.Gap : 0f;

        /// <summary>Ligne d'option avec un vrai slider (ex. taille du texte du chat).</summary>
        private static void AddSliderRow(RectTransform parent, FeatureToggle t)
        {
            var row = UIKit.Image(parent, "Row_" + t.Key, Theme.GameSprite("whitepixel"), new Color(1, 1, 1, 0f), true);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
            float labelX = 6f + AddIcon(row.transform, t, 6f);
            var label = UIKit.Text(row.transform, "Label", t.Label.Trim(), 28, Theme.White, TextAnchor.MiddleLeft);
            label.rectTransform.Stretch(labelX, 0, 0, 0);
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
            srt.sizeDelta = new Vector2(140f, -14f);
            srt.anchoredPosition = new Vector2(-72f, 0f);
            var hover = row.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = HintOf(t); };
            hover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };
            rowToggles.Add(t);
            rowChecks.Add(null);
            rowValues.Add(value);
            rowSliders.Add(slider);
            rowLabels.Add(label);
            rowLabelColors.Add(label.color);
            rowInputs.Add(slider);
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
                if (t.Banned) return;
                if (t.OnClick != null) t.OnClick();
                else if (t.Entry != null) t.Entry.Value = !t.Entry.Value;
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
                value = UIKit.Text(row.transform, "Value", t.ActionText ?? "", sub ? 22 : 26, Theme.Hex("#3DD13D"), TextAnchor.MiddleRight);
                value.rectTransform.Stretch(0, 0, 8, 0);
            }

            var label = UIKit.Text(row.transform, "Label", t.Label.Trim(), sub ? 22 : 28, sub ? Theme.TextGray : Theme.White, TextAnchor.MiddleLeft);
            float iconX = t.Entry != null ? indent + 30f : indent;
            label.rectTransform.Stretch(iconX + AddIcon(row.transform, t, iconX), 0, 0, 0);

            var hover = row.gameObject.AddComponent<QolHover>();
            hover.OnEnter = () => { if (hint != null) hint.text = HintOf(t); };
            hover.OnExit = () => { if (hint != null) hint.text = DefaultHint; };

            rowToggles.Add(t);
            rowChecks.Add(check);
            rowValues.Add(value);
            rowSliders.Add(null);
            rowLabels.Add(label);
            rowLabelColors.Add(label.color);
            rowInputs.Add(null);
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
            Features.Safe("option icons", OptionIcons.OnMainMenu);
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
