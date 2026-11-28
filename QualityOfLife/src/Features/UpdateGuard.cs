using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Pas de partie avec des mods en retard : au lancement du jeu, on lit le manifeste de la derniere version publiee
    /// (le meme que le launcher PlimpMods). Si Quality Of Life ou More Game Modes est plus ancien, une fenetre bloque le
    /// jeu et renvoie vers le launcher (PLAY MODDED met a jour, PLAY VANILLA joue sans mods). Sans reseau, ou si le
    /// manifeste est introuvable, on ne bloque rien.
    /// </summary>
    internal static class UpdateGuard
    {
        /// <summary>
        /// Adresse de publication des mises a jour : un dossier web contenant manifest.json et les fichiers de dist/.
        /// Meme adresse que Info.DefaultFeed dans le launcher.
        /// </summary>
        public const string Feed = "https://plimpmods.pages.dev";

        /// <summary>Page de telechargement (meme site).</summary>
        private const string SiteUrl = "https://plimpmods.pages.dev";

        private const string ManifestUrl = Feed + "/manifest.json";

        // Mods publies avec PlimpMods : identifiant du manifeste -> GUID BepInEx
        private static readonly Dictionary<string, string> Guids = new Dictionary<string, string>
        {
            ["QualityOfLife"] = ModInfo.Guid,
            ["MoreGamemodes"] = "plimpton.mindnight.moregamemodes",
        };

        private static RectTransform blocker;

        public static bool Blocked => blocker != null;

        public static void Start()
        {
            if (Plugin.Instance != null) Plugin.Instance.StartCoroutine(Check());
        }

        private static IEnumerator Check()
        {
            string json = null;
            using (var req = UnityWebRequest.Get(ManifestUrl))
            {
                req.timeout = 15;
                yield return req.SendWebRequest();
                if (!req.isNetworkError && !req.isHttpError) json = req.downloadHandler.text;
                else Plugin.Log.LogInfo("Update check: no manifest (" + req.error + "), nothing blocked.");
            }
            if (json == null) yield break;
            var outdated = new List<string>();
            try
            {
                var root = MiniJson.Read(json) as Dictionary<string, object>;
                if (root != null && root.TryGetValue("mods", out var mods) && mods is List<object> list)
                    foreach (var o in list)
                    {
                        if (!(o is Dictionary<string, object> m)) continue;
                        string id = MiniJson.Str(m, "id"), latest = MiniJson.Str(m, "version"), name = MiniJson.Str(m, "name");
                        if (!Guids.TryGetValue(id, out var guid)) continue;
                        string installed = InstalledVersion(guid);
                        if (installed != null && Older(installed, latest))
                            outdated.Add($"{(string.IsNullOrEmpty(name) ? id : name)} v{installed} (latest: v{latest})");
                    }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Update check: unreadable manifest: " + e.Message); }
            if (outdated.Count == 0)
            {
                Plugin.Log.LogInfo("Update check: mods up to date.");
                yield break;
            }
            Plugin.Log.LogWarning("Update check: outdated mods: " + string.Join(", ", outdated.ToArray()));
            if (LauncherAllowed())
            {
                // mise a jour ratee dans le launcher, le joueur a accepte l'avertissement : on le laisse jouer
                Plugin.Log.LogInfo("Update check: the launcher allowed this launch with outdated mods (update failed), not blocked.");
                yield break;
            }
            Show(outdated);
        }

        /// <summary>
        /// Le launcher ecrit outdated-ok.txt (date) quand le joueur lance malgre une mise a jour ratee : valable 15 minutes,
        /// pour ce lancement seulement (un lancement plus tard depuis Steam est de nouveau bloque).
        /// </summary>
        private static bool LauncherAllowed()
        {
            try
            {
                string path = System.IO.Path.Combine(Plugin.DataDir, "outdated-ok.txt");
                if (!System.IO.File.Exists(path) || !long.TryParse(System.IO.File.ReadAllText(path).Trim(), out long ticks)) return false;
                return (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalMinutes < 15;
            }
            catch { return false; }
        }

        private static string InstalledVersion(string guid)
        {
            if (guid == ModInfo.Guid) return ModInfo.Version;
            return BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out var info) ? info?.Metadata?.Version?.ToString() : null;
        }

        private static bool Older(string installed, string latest) =>
            Version.TryParse(installed, out var a) && Version.TryParse(latest, out var b) && a < b;

        /// <summary>
        /// Fenetre bloquante (rien ne passe a travers) : ouvrir le site, quitter, ou jouer quand meme apres une
        /// confirmation (pour ce lancement seulement).
        /// </summary>
        public static void Show(List<string> outdated)
        {
            if (blocker != null) return;
            var dim = UIKit.Image(Overlay.Root, "QolUpdateRequired", null, new Color(0f, 0f, 0f, 0.85f), true);
            blocker = dim.rectTransform.Stretch();

            var panelImg = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            var panel = panelImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 400));
            var vl = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(36, 36, 24, 28);
            vl.spacing = 10;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            panel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // ecran principal
            var main = new List<GameObject>
            {
                Line(panel, "UPDATE REQUIRED", 44, Theme.Hacker, 52),
                Line(panel, "These mods are out of date:\n" + string.Join("\n", outdated.ToArray()), 24, Theme.White, 30 + 28 * outdated.Count),
                Line(panel, "Close the game and open PlimpMods: it updates the mods (PLAY VANILLA plays without them). "
                    + "Or download the latest version yourself: " + SiteUrl, 22, Theme.TextGray, 84),
                Button(panel, "Site", "OPEN WEBSITE", () => Application.OpenURL(SiteUrl)),
                Button(panel, "Quit", "QUIT GAME", Application.Quit),
            };
            var anyway = Button(panel, "Anyway", "PLAY ANYWAY", null);
            main.Add(anyway);

            // confirmation
            var confirm = new List<GameObject>
            {
                Line(panel, "PLAY ANYWAY?", 44, Theme.Hacker, 52),
                Line(panel, "With out-of-date mods, some features may not work with players who have the latest version "
                    + "(game modes, lobby rules, coded messages). Restart the game through PlimpMods to update.", 24, Theme.White, 110),
                Button(panel, "Confirm", "YES, PLAY ANYWAY", Dismiss),
                Button(panel, "Back", "BACK", null),
            };
            foreach (var go in confirm) go.SetActive(false);
            void ShowConfirm(bool on)
            {
                foreach (var go in main) go.SetActive(!on);
                foreach (var go in confirm) go.SetActive(on);
            }
            anyway.GetComponent<Button>().onClick.AddListener(() => ShowConfirm(true));
            confirm[confirm.Count - 1].GetComponent<Button>().onClick.AddListener(() => ShowConfirm(false));
            blocker.SetAsLastSibling();
        }

        /// <summary>Le joueur a confirme : plus de blocage pour ce lancement.</summary>
        private static void Dismiss()
        {
            if (blocker == null) return;
            Plugin.Log.LogWarning("Update check: the player chose to play with out-of-date mods.");
            UnityEngine.Object.Destroy(blocker.gameObject);
            blocker = null;
        }

        private static GameObject Button(RectTransform parent, string name, string text, Action onClick)
        {
            var b = UIKit.GameButton(parent, name, text, 26, onClick);
            b.gameObject.AddComponent<LayoutElement>().preferredHeight = 48;
            return b.gameObject;
        }

        /// <summary>Reste devant tout le reste de l'interface du mod.</summary>
        public static void Tick()
        {
            if (blocker != null && blocker.GetSiblingIndex() != blocker.parent.childCount - 1) blocker.SetAsLastSibling();
        }

        private static GameObject Line(RectTransform parent, string s, int size, Color color, float height)
        {
            var t = UIKit.Text(parent, "Text", s, size, color, TextAnchor.MiddleCenter);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return t.gameObject;
        }
    }
}
