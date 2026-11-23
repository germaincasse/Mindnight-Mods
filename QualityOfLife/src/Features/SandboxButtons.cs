using System.Collections.Generic;
using Mindnight;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Fenetre de confirmation de la partie de test : mode de jeu et nombre de joueurs.</summary>
    internal static class SandboxDialog
    {
        private static RectTransform blocker;
        private static Button start;
        private static Text warning;
        private static readonly Dictionary<int, Image> countBgs = new Dictionary<int, Image>();
        private static readonly Dictionary<int, Button> countButtons = new Dictionary<int, Button>();
        private static readonly Dictionary<string, Image> modeBgs = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Text> modeLabels = new Dictionary<string, Text>();

        /// <summary>Couleur de chaque mode (comme l'encart GAME MODE et la liste des lobbys custom).</summary>
        private static Color ModeColor(string m) =>
            m == Sandbox.ModeBlind ? Theme.Hex("#FF7A7A") : m == Sandbox.ModeMainframe ? Theme.Hex("#FFD84A")
            : m == Sandbox.ModePayload ? Theme.Hex("#C9A0FF") : m == Sandbox.ModeAlphas ? (Color)AlignArt.AlphaBottom : Color.white;

        // Alphas est encore en test : on le dit ici (pas en partie)
        private const string Experimental = "(experimental)";

        private static string ModeText(string m) =>
            m == Sandbox.ModeAlphas ? AlignArt.Gradient(m, AlignArt.AlphaTop, AlignArt.AlphaBottom) + "\n<size=13><color=#8C8C8C>" + Experimental + "</color></size>"
            : "<color=#" + ColorUtility.ToHtmlStringRGB(ModeColor(m)) + ">" + m + "</color>";
        private static GameObject payloadMode, alphasMode;
        private static Text modeHint;
        private static RectTransform roleRow;
        private static readonly Dictionary<string, Image> roleBgs = new Dictionary<string, Image>();
        private static readonly Dictionary<string, Button> roleButtons = new Dictionary<string, Button>();
        // role choisi pour chaque mode (RANDOM par defaut)
        private static readonly Dictionary<string, string> roleByMode = new Dictionary<string, string>();
        private static int players = 7;
        private static string mode = Sandbox.ModeDefault;

        public static bool IsOpen => blocker != null && blocker.gameObject.activeSelf;

        public static void Open()
        {
            Build();
            bool can = Sandbox.CanStart;
            start.interactable = can;
            warning.text = can ? "" : "Only available from the main menu, outside of a game.";
            if (payloadMode != null) payloadMode.SetActive(SandboxBridge.MoreGamemodesAvailable);
            if (alphasMode != null) alphasMode.SetActive(SandboxBridge.MoreGamemodesAvailable);
            if (Sandbox.IsModdedMode(mode) && !SandboxBridge.MoreGamemodesAvailable) mode = Sandbox.ModeDefault;
            SelectMode(mode);
            SelectCount(players);
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
        }

        public static void Close()
        {
            if (blocker != null) blocker.gameObject.SetActive(false);
        }

        private static void SelectCount(int n)
        {
            if (mode == Sandbox.ModePayload && n < Sandbox.PayloadMinPlayers) n = Sandbox.PayloadMinPlayers;
            if (mode == Sandbox.ModeAlphas) n = Mathf.Clamp(n, Sandbox.AlphasMinPlayers, Sandbox.AlphasMaxPlayers);
            players = n;
            foreach (var kv in countBgs)
            {
                if (kv.Value == null) continue;
                bool allowed = mode == Sandbox.ModePayload ? kv.Key >= Sandbox.PayloadMinPlayers
                    : mode == Sandbox.ModeAlphas ? kv.Key >= Sandbox.AlphasMinPlayers && kv.Key <= Sandbox.AlphasMaxPlayers : true;
                kv.Value.color = kv.Key == n ? Theme.Hex("#3DD13D") : allowed ? Theme.TabIdle : Theme.Hex("#0E0E0E");
                if (countButtons.TryGetValue(kv.Key, out var b) && b != null) b.interactable = allowed;
            }
            RefreshRoles();
        }

        private static void SelectMode(string m)
        {
            mode = m;
            // mode choisi : fond teinte de sa couleur et nom en blanc ; les autres : nom dans leur couleur
            foreach (var kv in modeBgs)
            {
                if (kv.Value == null) continue;
                bool sel = kv.Key == m;
                var c = ModeColor(kv.Key);
                kv.Value.color = sel ? c : Theme.TabIdle;
                if (modeLabels.TryGetValue(kv.Key, out var label) && label != null)
                {
                    label.supportRichText = true;
                    label.text = sel ? (kv.Key == Sandbox.ModeAlphas ? kv.Key + "\n<size=13>" + Experimental + "</size>" : kv.Key) : ModeText(kv.Key);
                    label.color = sel ? Theme.Hex("#161616") : Color.white;
                }
            }
            if (modeHint != null)
                modeHint.text = m == Sandbox.ModePayload ? "MAINFRAME + the Payload role. The Scriptie only exists from 7 players."
                    : m == Sandbox.ModeAlphas ? "Experimental: DEFAULT where every player is Alpha or Beta, 5 to 7 players."
                    : m == Sandbox.ModeMainframe ? "Admin, Nuker and Scriptie roles (Scriptie from 7 players)."
                    : m == Sandbox.ModeBlind ? "The hackers don't know each other." : "The classic MINDNIGHT game.";
            BuildRoles();
            SelectCount(players);
        }

        // ------------------------------------------------------------------ role du joueur

        private static string CurrentRole()
        {
            if (!roleByMode.TryGetValue(mode, out var r) || !Sandbox.RoleAllowed(mode, r, players)) r = Sandbox.RoleRandom;
            return r;
        }

        /// <summary>Boutons des roles du mode choisi (RANDOM, AGENT, HACKER, puis ADMIN, NUKER... selon le mode).</summary>
        private static void BuildRoles()
        {
            if (roleRow == null) return;
            for (int i = roleRow.childCount - 1; i >= 0; i--)
            {
                var ch = roleRow.GetChild(i).gameObject;
                ch.SetActive(false);
                Object.Destroy(ch);
            }
            roleBgs.Clear();
            roleButtons.Clear();
            foreach (var role in Sandbox.RolesFor(mode))
            {
                string r = role;
                var b = UIKit.FlatButton(roleRow, "Role_" + r, r, 19, Theme.TabIdle, Theme.White, () =>
                {
                    roleByMode[mode] = r;
                    RefreshRoles();
                });
                roleBgs[r] = (Image)b.targetGraphic;
                roleButtons[r] = b;
                if (r == Sandbox.RoleRandom) UIKit.Tooltip(b.targetGraphic.gameObject, "Your role is drawn like in a real game.");
                if (r == Sandbox.RoleScriptie) UIKit.Tooltip(b.targetGraphic.gameObject, "The Scriptie only exists from 7 players.");
            }
        }

        private static void RefreshRoles()
        {
            string current = CurrentRole();
            foreach (var kv in roleBgs)
            {
                if (kv.Value == null) continue;
                bool allowed = Sandbox.RoleAllowed(mode, kv.Key, players);
                kv.Value.color = kv.Key == current ? Theme.Hex("#3DD13D") : allowed ? Theme.TabIdle : Theme.Hex("#0E0E0E");
                if (roleButtons.TryGetValue(kv.Key, out var b) && b != null) b.interactable = allowed;
            }
        }

        private static void Build()
        {
            if (blocker != null) return;

            var dim = UIKit.Image(Overlay.Root, "QolSandboxDialog", null, Theme.Blocker, true);
            blocker = dim.rectTransform.Stretch();
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Close);

            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            panelImg.gameObject.AddComponent<QolClickSink>(); // un clic dans le cadre ne le ferme pas
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 400));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(32, 32, 24, 24);
            vl.spacing = 10;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var icon = UIKit.Image(panel, "Icon", PixelArt.QolIcon(), Color.white);
            icon.preserveAspect = true;
            icon.gameObject.AddComponent<LayoutElement>().preferredHeight = PixelArt.QolIconSize.y * 3f;

            Line(panel, "OFFLINE TEST GAME", 44, Theme.White, 48);
            Line(panel, "A fake local game to try " + ModInfo.Name + ". You are disconnected from the MINDNIGHT server while it runs, and reconnected when you leave it. F9 ends the game.", 22, Theme.TextGray, 84);
            Line(panel, "GAME MODE", 26, Theme.White, 30);
            var modes = UIKit.Rect("Modes", panel);
            modes.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
            var ml = modes.gameObject.AddComponent<HorizontalLayoutGroup>();
            ml.spacing = 8;
            ml.childAlignment = TextAnchor.MiddleCenter;
            ml.childControlWidth = true;
            ml.childControlHeight = true;
            ml.childForceExpandWidth = true;
            ml.childForceExpandHeight = true;
            modeBgs.Clear();
            modeLabels.Clear();
            foreach (var m in new[] { Sandbox.ModeDefault, Sandbox.ModeBlind, Sandbox.ModeMainframe, Sandbox.ModePayload, Sandbox.ModeAlphas })
            {
                string mm = m;
                var b = UIKit.FlatButton(modes, "Mode_" + m, m, 19, Theme.TabIdle, Theme.White, () => SelectMode(mm));
                modeBgs[m] = (Image)b.targetGraphic;
                modeLabels[m] = b.GetComponentInChildren<Text>();
                if (m == Sandbox.ModePayload) payloadMode = b.gameObject;
                if (m == Sandbox.ModeAlphas) alphasMode = b.gameObject;
            }
            modeHint = Line(panel, "", 18, Theme.TextGray, 22);

            Line(panel, "YOUR ROLE", 26, Theme.White, 30);
            roleRow = UIKit.Rect("Roles", panel);
            roleRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 40;
            var rl = roleRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            rl.spacing = 8;
            rl.childAlignment = TextAnchor.MiddleCenter;
            rl.childControlWidth = true;
            rl.childControlHeight = true;
            rl.childForceExpandWidth = true;
            rl.childForceExpandHeight = true;

            Line(panel, "PLAYERS", 26, Theme.White, 30);

            var counts = UIKit.Rect("Counts", panel);
            counts.gameObject.AddComponent<LayoutElement>().preferredHeight = 44;
            var hl = counts.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            countBgs.Clear();
            countButtons.Clear();
            for (int n = Sandbox.MinPlayers; n <= Sandbox.MaxPlayers; n++)
            {
                int count = n;
                var b = UIKit.FlatButton(counts, "P" + n, n + "P", 26, Theme.TabIdle, Theme.White, () => SelectCount(count));
                countBgs[n] = (Image)b.targetGraphic;
                countButtons[n] = b;
            }

            warning = Line(panel, "", 20, Theme.Hex("#E6BE28"), 26);

            var buttons = UIKit.Rect("Buttons", panel);
            buttons.gameObject.AddComponent<LayoutElement>().preferredHeight = 50;
            var bl = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
            bl.spacing = 12;
            bl.childControlWidth = true;
            bl.childControlHeight = true;
            bl.childForceExpandWidth = true;
            bl.childForceExpandHeight = true;
            start = UIKit.GameButton(buttons, "Start", "START", 30, () =>
            {
                Close();
                Sandbox.LocalRole = CurrentRole();
                Sandbox.Start(players, mode);
            });
            UIKit.GameButton(buttons, "Cancel", "CANCEL", 30, Close);

            blocker.gameObject.SetActive(false);
        }

        private static Text Line(RectTransform parent, string s, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Text", s, size, color, TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t;
        }
    }

    /// <summary>Acces a la partie de test : tuile dans le menu PLAY, et bouton de secours sur l'ecran "Authorizing...".</summary>
    internal static class SandboxButtons
    {
        private static Button authFallback;
        private static float notAuthorizedSince = -1f;

        /// <summary>
        /// Ajoute une 3e grande tuile "OFFLINE TEST" au menu qui s'ouvre avec PLAY (a cote de Casual et Custom Games).
        /// Les deux tuiles existantes glissent un peu a gauche pour laisser la place sans toucher au chat global.
        /// </summary>
        public static void InjectPlayMenu()
        {
            var mm = Matchmaking.Instance;
            if (mm == null || mm.gameModeSelector == null) return;
            var screen = mm.gameModeSelector.transform;
            if (screen.Find("QolOfflineTest") != null) return;
            var custom = screen.Find("CustomGames") as RectTransform;
            var casual = screen.Find("CasualMode") as RectTransform;
            if (custom == null || casual == null)
            {
                Plugin.Log.LogWarning("Play menu tiles not found, the offline test game stays in the settings panel.");
                return;
            }

            casual.anchoredPosition += new Vector2(-60f, 0f);
            custom.anchoredPosition += new Vector2(-60f, 0f);

            var go = Object.Instantiate(custom.gameObject, screen, false);
            go.name = "QolOfflineTest";
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(custom.anchoredPosition.x + custom.sizeDelta.x + 60f, (casual.anchoredPosition.y + custom.anchoredPosition.y) / 2f);

            var bg = go.GetComponent<Image>();
            if (bg != null) bg.color = Theme.Hex("#1F6F78E6");

            var btn = go.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener(SandboxDialog.Open);

            var title = go.transform.Find("Image/Text")?.GetComponent<Text>();
            if (title != null) title.text = "OFFLINE TEST";
            var info = go.transform.Find("txtInfo")?.GetComponent<Text>();
            if (info != null) info.text = "Play a fake local game against bots, in any game mode and role, to try the mods. You are offline while it runs.";

            // l'illustration copiee de Custom Games (scientifique, lumiere, machine) laisse la place a la notre,
            // faite de sprites du jeu ; si aucun n'est trouve, on garde celle de Custom Games
            var images = go.transform.Find("images") as RectTransform;
            if (images != null)
            {
                var old = new List<GameObject>();
                foreach (Transform ch in images) old.Add(ch.gameObject);
                if (OfflineArt.Build(images)) foreach (var o in old) o.SetActive(false);
            }
            Plugin.Log.LogInfo("Offline test tile added to the play menu.");
        }

        /// <summary>Le menu reste cache tant que le serveur n'a pas authentifie : bouton de secours dans l'overlay.</summary>
        public static void Tick()
        {
            var nm = NetworkManager.Instance;
            bool show = nm != null && !nm.IsAuthorized && Sandbox.CanStart
                && PlayManager.Instance == null && SceneManager.GetSceneByName(Scenes.MAINMENU).isLoaded;
            if (!show)
            {
                notAuthorizedSince = -1f;
                if (authFallback != null && authFallback.gameObject.activeSelf) authFallback.gameObject.SetActive(false);
                return;
            }
            // Seulement si la connexion traine : pas pendant les quelques secondes d'une connexion normale.
            if (notAuthorizedSince < 0f) notAuthorizedSince = Time.unscaledTime;
            if (Time.unscaledTime - notAuthorizedSince < 8f) return;
            if (authFallback == null)
            {
                authFallback = UIKit.GameButton(Overlay.Root, "QolAuthSandbox", "OFFLINE TEST GAME", 26, SandboxDialog.Open);
                ((RectTransform)authFallback.transform).Place(new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 64f), new Vector2(300f, 50f));
            }
            if (!authFallback.gameObject.activeSelf) authFallback.gameObject.SetActive(true);
        }
    }
}
