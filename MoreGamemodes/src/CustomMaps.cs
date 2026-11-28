using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace MoreGamemodes
{
    /// <summary>
    /// Maps du mod dans la selection des maps d'un lobby custom (pour l'instant "God Francisc" : une image en plein ecran).
    /// Le serveur ne connait que ses maps : il en tire une parmi les vraies maps choisies, et le mod de l'hote annonce
    /// les maps du mod dans son message code du lobby (celui du mode de jeu, Lobby.cs). Au lancement, tous les mods
    /// tirent de la meme facon (a partir de donnees communes de la partie) si la partie se joue sur une map du mod :
    /// son decor remplace alors celui de la map du serveur. Les joueurs sans le mod voient la map du serveur.
    /// Si seule une map du mod est choisie, le serveur recoit une map sans pluie ni neige (BaseMap).
    /// </summary>
    internal static class CustomMaps
    {
        public const Map GodFrancisc = (Map)201;
        public const string GodName = "God Francisc";

        /// <summary>Map envoyee au serveur quand seules des maps du mod sont choisies : pas de pluie ni de neige.</summary>
        public static Map BaseMap = Map.Hideout;

        // Etat annonce par l'hote (2e octet de donnees du message du lobby)
        private const byte BitGod = 1, BitOnly = 2;
        private static byte bits;
        private static string bitsLobby; // lobby de cet etat (null : aucun)

        /// <summary>Etat des maps du mod dans le lobby actuel (0 : aucune).</summary>
        public static byte Bits => bitsLobby != null ? bits : (byte)0;

        // Options du dernier lobby, pour le tirage au lancement
        private static MapPickOption lastPick;
        private static int lastRealCount;

        /// <summary>Test : la prochaine partie (meme hors ligne) se joue sur God Francisc.</summary>
        public static bool DebugForce = false; // change par la commande de test "godmap" de QualityOfLife

        private static Texture2D texture, previewTexture;
        private static Sprite preview;

        private static readonly Map[] RealMaps = System.Enum.GetValues(typeof(Map)).Cast<Map>().Where(m => m != Map.None).ToArray();

        private static Traverse T(CustomGameScreen s) => Traverse.Create(s);
        private static MapSelectionScreen Selection(CustomGameScreen s) => T(s).Field("mapSelectionScreen").GetValue<MapSelectionScreen>();
        private static LobbyInfoPacket Config(CustomGameScreen s) => T(s).Property("LobbyConfig").GetValue<LobbyInfoPacket>();

        // ------------------------------------------------------------------ image

        private static byte[] ImageBytes()
        {
            using (var s = typeof(CustomMaps).Assembly.GetManifestResourceStream("godfrancisc.jpg"))
            {
                if (s == null) return null;
                var data = new byte[s.Length];
                s.Read(data, 0, data.Length);
                return data;
            }
        }

        /// <summary>Fond de la partie : non compresse, filtre "point" (pixels nets), sans mipmaps.</summary>
        private static Texture2D Texture()
        {
            if (texture != null) return texture;
            var data = ImageBytes();
            if (data == null) return null;
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            ImageConversion.LoadImage(texture, data);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.anisoLevel = 0;
            return texture;
        }

        /// <summary>Vignette de la selection des maps (reduite : lissee, avec mipmaps, sinon elle crenele).</summary>
        private static Sprite Preview()
        {
            if (preview != null) return preview;
            var data = ImageBytes();
            if (data == null) return null;
            previewTexture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { hideFlags = HideFlags.DontUnloadUnusedAsset };
            ImageConversion.LoadImage(previewTexture, data);
            previewTexture.filterMode = FilterMode.Trilinear;
            previewTexture.wrapMode = TextureWrapMode.Clamp;
            preview = Sprite.Create(previewTexture, new Rect(0, 0, previewTexture.width, previewTexture.height), new Vector2(0.5f, 0.5f), 100f);
            preview.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return preview;
        }

        // ------------------------------------------------------------------ selection des maps

        private static MapSelectionPanel Panel(MapSelectionScreen ms) => ms?.Maps?.FirstOrDefault(p => p != null && p.Map == GodFrancisc);

        /// <summary>Ajoute la vignette God Francisc a la grille des maps (et au tableau du jeu, pour "Select All" et DONE).</summary>
        public static void Ensure(MapSelectionScreen ms)
        {
            if (ms == null || ms.Maps == null || ms.Maps.Length == 0 || Panel(ms) != null) return;
            var model = ms.Maps[ms.Maps.Length - 1];
            var go = Object.Instantiate(model.gameObject, model.transform.parent, false);
            go.name = "MgMapGodFrancisc";
            go.transform.SetAsLastSibling();
            var panel = go.GetComponent<MapSelectionPanel>();
            panel.Map = GodFrancisc;
            panel.MapName = GodName;
            panel.Preview = Preview();
            if (panel.txtMapName != null) panel.txtMapName.text = GodName;
            if (panel.imgPreview != null)
            {
                panel.imgPreview.sprite = panel.Preview;
                panel.imgPreview.preserveAspect = false;
                var fit = panel.imgPreview.gameObject.GetComponent<AspectRatioFitter>() ?? panel.imgPreview.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; // remplit la vignette sans bandes
                fit.aspectRatio = preview != null ? preview.rect.width / preview.rect.height : 1.5f;
            }
            panel.ToggleMap(false);
            ms.Maps = ms.Maps.Concat(new[] { panel }).ToArray();
            Plugin.Log.LogInfo("More Game Modes: map " + GodName + " added to the map selection.");
        }

        /// <summary>Les maps du mod ne partent jamais au serveur.</summary>
        public static void FilterSelected(List<Map> maps) => maps?.RemoveAll(m => !RealMaps.Contains(m));

        /// <summary>DONE de la selection des maps, chez l'hote. Retourne false pour remplacer le code du jeu.</summary>
        public static bool OnSubmit(CustomGameScreen screen)
        {
            var cfg = Config(screen);
            if (cfg == null || !cfg.Host) return true;
            var ms = Selection(screen);
            var panel = Panel(ms);
            if (panel == null) return true;
            var options = T(screen).Field("gameOptions").GetValue<GameOptions>();
            if (options == null) return true;
            var real = ms.GetSelectedMaps();
            int total = ms.Maps.Count(p => p != null && RealMaps.Contains(p.Map));
            bool god = panel.IsSelected();
            byte next;
            if (real.Count == 0)
            {
                // seulement des maps du mod : le serveur joue une map sans pluie ni neige, que le decor remplace
                options.MapPickOption = MapPickOption.Custom;
                options.Maps = new[] { BaseMap };
                next = (byte)(BitGod | BitOnly);
            }
            else
            {
                bool all = real.Count >= total;
                options.MapPickOption = all ? MapPickOption.Random : MapPickOption.Custom;
                options.Maps = all ? null : real.ToArray();
                next = god ? BitGod : (byte)0;
            }
            T(screen).Method("UpdateLobbyOptions").GetValue();
            byte before = Bits;
            bits = next;
            bitsLobby = cfg.LobbyID ?? "";
            if (next != before) Lobby.SendState();
            return false;
        }

        /// <summary>Annonce de l'hote recue (2e octet du message du lobby).</summary>
        public static void Receive(byte b)
        {
            var screen = Object.FindObjectOfType<CustomGameScreen>();
            var cfg = screen != null ? Config(screen) : null;
            bits = b;
            bitsLobby = b != 0 ? cfg?.LobbyID ?? "" : null;
        }

        /// <summary>
        /// Apres chaque mise a jour du lobby. Nouveau lobby : l'hote garde ses maps (vrai : a reannoncer), les autres
        /// attendent son annonce. Puis la selection des maps et son resume montrent aussi les maps du mod.
        /// </summary>
        public static bool OnLobby(CustomGameScreen screen)
        {
            var cfg = Config(screen);
            if (cfg == null) return false;
            bool resend = false;
            if (bitsLobby != null && bitsLobby != (cfg.LobbyID ?? ""))
            {
                if (cfg.Host && bits != 0) { bitsLobby = cfg.LobbyID ?? ""; resend = true; }
                else bitsLobby = null;
            }
            var opts = cfg.GameOptions;
            if (opts != null)
            {
                lastPick = opts.MapPickOption;
                lastRealCount = opts.MapPickOption == MapPickOption.Custom && opts.Maps != null ? opts.Maps.Length : RealMaps.Length;
            }
            Show(screen, cfg);
            return resend;
        }

        private static void Show(CustomGameScreen screen, LobbyInfoPacket cfg)
        {
            var ms = Selection(screen);
            Ensure(ms);
            var panel = Panel(ms);
            if (panel == null || cfg.GameOptions == null) return;
            bool god = (Bits & BitGod) != 0, only = (Bits & BitOnly) != 0;
            var opts = cfg.GameOptions;
            if (only) foreach (var p in ms.Maps) if (p != null && p != panel) p.ToggleMap(false);
            panel.ToggleMap(god || only);
            panel.tglSelect.interactable = cfg.Host;
            var button = panel.GetComponent<Button>();
            if (button != null) button.interactable = cfg.Host;
            bool all = ms.Maps.All(p => p == null || p.IsSelected());
            ms.tglSelectCustom.SetIsOnWithoutNotify(!all);
            ms.tglSelectAll.SetIsOnWithoutNotify(all);
            ms.btnDone.interactable = ms.Maps.Any(p => p != null && p.IsSelected());

            var desc = T(screen).Field("txtMapDescription").GetValue<Text>();
            if (desc == null) return;
            int real = opts.MapPickOption == MapPickOption.Custom && opts.Maps != null ? opts.Maps.Length : RealMaps.Length;
            if (only) desc.text = GodName;
            else if (all) desc.text = "All maps";
            else if (god) desc.text = (real + 1) + " Maps selected";
            else if (opts.MapPickOption != MapPickOption.Custom) desc.text = real + " Maps selected";
        }

        // ------------------------------------------------------------------ partie

        private static bool active, applied;
        private static float nextHide;

        /// <summary>Partie trouvee : se joue-t-elle sur God Francisc ? Meme tirage chez tous les mods.</summary>
        public static void OnGameFound(GameFoundPacket p)
        {
            active = applied = false;
            if (p == null) return;
            if (DebugForce) { active = true; return; }
            byte b = Bits;
            if (p.MatchType != MatchType.Custom || b == 0) return;
            if ((b & BitOnly) != 0) active = true;
            else
            {
                // une chance sur (vraies maps + 1), a partir de donnees identiques chez tous les joueurs
                string seed = (p.VoiceChatChannel ?? "") + "|" + (int)p.Map + "|" + p.FirstPlayer + "|"
                    + (p.MissionInfo != null ? string.Join(",", p.MissionInfo.Select(x => x.ToString()).ToArray()) : "");
                uint h = 2166136261;
                foreach (char c in seed) { h ^= c; h *= 16777619; }
                active = h % (uint)(Mathf.Max(1, lastRealCount) + 1) == 0;
            }
            if (active) Plugin.Log.LogInfo("More Game Modes: this game is played on " + GodName + ".");
        }

        public static void Tick()
        {
            if (!active) return;
            if (PlayManager.Instance == null) { if (applied) { active = applied = false; } return; }
            var sub = SubsceneManager.Instance;
            if (sub == null || !sub.CrossSceneInit || sub.BackgroundCanvas == null) return;
            if (!applied)
            {
                applied = true;
                Apply(sub);
                AddHalos();
            }
            else if (Time.unscaledTime >= nextHide) // un script du decor peut rallumer une image : on remasque
            {
                nextHide = Time.unscaledTime + 1f;
                HideScene(sub);
                AddHalos(); // joueurs apparus depuis
            }
        }

        private const string ImageName = "MgCustomMapBackground", HaloName = "MgCustomMapHalo";
        private const float Dim = 0.55f;
        private static Texture2D haloTexture;
        private static Sprite haloSprite;

        private static Sprite HaloSprite()
        {
            if (haloSprite != null) return haloSprite;
            var tex = HaloTexture();
            haloSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            haloSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return haloSprite;
        }

        /// <summary>Ombre ronde et subtile (degrade du centre au bord), posee derriere les joueurs.</summary>
        private static Texture2D HaloTexture()
        {
            if (haloTexture != null) return haloTexture;
            const int size = 64;
            haloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "MgHalo", hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float a = 1f - Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy)); // degrade lineaire du centre au bord
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            haloTexture.SetPixels32(px);
            haloTexture.Apply(false, false);
            return haloTexture;
        }

        /// <summary>
        /// Un halo sombre derriere chaque joueur (corps et pseudo), pour les detacher de la photo. Les halos sont dans le
        /// canvas du decor, juste au-dessus de la photo, et suivent chaque joueur (MgHaloFollow).
        /// </summary>
        private static readonly HashSet<Guy> haloed = new HashSet<Guy>();

        private static void AddHalos()
        {
            var pm = PlayManager.Instance;
            var bg = SubsceneManager.Instance != null ? SubsceneManager.Instance.BackgroundCanvas : null;
            var photo = bg != null ? bg.transform.Find(ImageName) : null;
            if (pm == null || photo == null) return;
            haloed.RemoveWhere(g => g == null);
            foreach (var guy in pm.GuysList)
            {
                if (guy == null || haloed.Contains(guy)) continue;
                haloed.Add(guy);
                Halo(bg, photo, guy, new Vector2(6f, -40f), new Vector2(240f, 240f), 0.8f); // zone ronde, plutot basse (personnages petits ou couches, pseudo)
            }
        }

        private static void Halo(Canvas bg, Transform photo, Guy guy, Vector2 offset, Vector2 size, float alpha)
        {
            var go = new GameObject(HaloName, typeof(RectTransform));
            go.layer = photo.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(bg.transform, false);
            rt.SetSiblingIndex(photo.GetSiblingIndex() + 1); // juste au-dessus de la photo, sous le reste
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var g = go.AddComponent<Image>();
            g.sprite = HaloSprite();
            g.color = new Color(0f, 0f, 0f, alpha);
            g.raycastTarget = false;
            var f = go.AddComponent<MgHaloFollow>();
            f.Target = (RectTransform)guy.transform;
            f.Offset = offset;
            f.Size = size;
            f.Canvas = bg;
        }

        private static void Apply(SubsceneManager sub)
        {
            HideScene(sub);
            var tex = Texture();
            if (tex == null) return;
            var go = new GameObject(ImageName, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(sub.BackgroundCanvas.transform, false);
            rt.SetAsFirstSibling(); // sous tout le reste du decor
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(tex.width, tex.height);
            var img = go.AddComponent<RawImage>();
            img.texture = tex;
            img.color = new Color(Dim, Dim, Dim, 1f); // assombrie : la photo est tres claire, les personnages ressortent mieux
            img.raycastTarget = false;
            var fit = go.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; // tout l'ecran, sans bandes noires (rogne l'exces)
            fit.aspectRatio = (float)tex.width / tex.height;
            Plugin.Log.LogInfo("More Game Modes: " + GodName + " background shown.");
        }

        /// <summary>Masque le decor de la map du serveur (images, particules, pluie, sons de meteo), sauf la machine du noeud.</summary>
        private static void HideScene(SubsceneManager sub)
        {
            var node = sub.NodeController != null ? sub.NodeController.transform : null;
            foreach (var root in sub.gameObject.scene.GetRootGameObjects())
            {
                if (root.GetComponent<SubsceneManager>() != null || root.GetComponent<Camera>() != null) continue;
                Hide(root.transform, node);
            }
        }

        private static void Hide(Transform t, Transform node)
        {
            if (t.name == ImageName || t.name == HaloName) return;
            if (t == node) return; // la machine du noeud reste
            bool keepPath = node != null && node.IsChildOf(t);
            if (!keepPath)
            {
                var canvas = t.GetComponent<Canvas>();
                if (canvas != null) { canvas.enabled = false; MuteAndStop(t); return; }
            }
            foreach (var g in t.GetComponents<Graphic>()) g.enabled = false;
            foreach (var r in t.GetComponents<Renderer>()) r.enabled = false;
            foreach (var a in t.GetComponents<AudioSource>()) a.mute = true;
            foreach (Transform c in t) Hide(c, node);
        }

        /// <summary>Sous un canvas cache : les particules et les sons restent actifs, on les coupe aussi.</summary>
        private static void MuteAndStop(Transform t)
        {
            foreach (var r in t.GetComponentsInChildren<ParticleSystemRenderer>(true)) r.enabled = false;
            foreach (var a in t.GetComponentsInChildren<AudioSource>(true)) a.mute = true;
        }
    }

    /// <summary>Halo de God Francisc : suit un joueur (canvas de la partie) dans le canvas du decor.</summary>
    public class MgHaloFollow : MonoBehaviour
    {
        public RectTransform Target;
        public Vector2 Offset, Size; // en unites locales du joueur, depuis le centre de son rectangle
        public Canvas Canvas;
        private Graphic img;

        private void LateUpdate()
        {
            if (Target == null || Canvas == null) { Destroy(gameObject); return; }
            if (img == null) img = GetComponent<Graphic>();
            bool on = Target.gameObject.activeInHierarchy;
            if (img.enabled != on) img.enabled = on;
            if (!on) return;
            var targetCanvas = Target.GetComponentInParent<Canvas>();
            var tcam = targetCanvas != null && targetCanvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? targetCanvas.rootCanvas.worldCamera : null;
            var bcam = Canvas.renderMode != RenderMode.ScreenSpaceOverlay ? Canvas.worldCamera : null;
            Vector2 c = Target.rect.center + Offset;
            Vector2 a = Local(Target.TransformPoint(c - Size * 0.5f), tcam, bcam);
            Vector2 b = Local(Target.TransformPoint(c + Size * 0.5f), tcam, bcam);
            var rt = (RectTransform)transform;
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        }

        private Vector2 Local(Vector3 world, Camera from, Camera to)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(from, world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)Canvas.transform, screen, to, out var local);
            return local;
        }
    }

    [HarmonyPatch(typeof(MapSelectionScreen), "Start")]
    internal static class Patch_MapSelectionStart
    {
        private static void Prefix(MapSelectionScreen __instance) => Plugin.Safe("custom maps", () => CustomMaps.Ensure(__instance));
    }

    [HarmonyPatch(typeof(MapSelectionScreen), nameof(MapSelectionScreen.GetSelectedMaps))]
    internal static class Patch_MapSelectionSelected
    {
        private static void Postfix(List<Map> __result) => CustomMaps.FilterSelected(__result);
    }

    [HarmonyPatch(typeof(CustomGameScreen), "OnSubmitMaps")]
    internal static class Patch_SubmitMaps
    {
        private static bool Prefix(CustomGameScreen __instance)
        {
            bool runOriginal = true;
            Plugin.Safe("custom maps submit", () => runOriginal = CustomMaps.OnSubmit(__instance));
            return runOriginal;
        }
    }
}
