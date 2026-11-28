using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.Data;
using Mindnight.Packets.Clientbound;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Drapeau du pays de chaque joueur, lu sur son profil Steam public (le petit drapeau a cote de sa localisation).
    /// Lobby : a gauche de l'avatar et du pseudo. En partie : a droite du nom, seulement pour un nom affiche qui est un
    /// vrai pseudo connu (le sien, ou ceux du lobby). Pseudos anonymes (partie rapide, noms d'animaux...) et bots : pas
    /// de drapeau. "Shuffled nicknames" : le drapeau suit le pseudo affiche, pas la personne derriere.
    /// </summary>
    internal static class CountryFlags
    {
        // Un pays connu reste affiche, mais on relit le profil tous les 2 jours (un joueur peut changer de pays).
        private const float RefreshDays = 2f;
        // Apres un echec reseau, on ne reessaie pas ce profil avant 10 minutes.
        private const float RetryMinutes = 10f;
        private static readonly Dictionary<string, DateTime> lastAttempt = new Dictionary<string, DateTime>();

        private static Texture2D atlas;
        private static readonly Dictionary<string, Rect> cells = new Dictionary<string, Rect>();
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        private class Entry { public string Country; public long Ticks; }
        private static Dictionary<string, Entry> cache;
        private static readonly Queue<string> queue = new Queue<string>();
        private static readonly HashSet<string> queued = new HashSet<string>();
        private static int inFlight;

        private static readonly Dictionary<string, string> steamIdByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, string> steamIdBySlot = new Dictionary<int, string>();
        private static readonly Dictionary<int, Image> gameFlags = new Dictionary<int, Image>();
        private static readonly Dictionary<int, string> fakeCountryBySlot = new Dictionary<int, string>();

        private static bool realNames; // vrais pseudos a leur vraie place : la fin de partie peut completer les SteamID

        /// <summary>Type de la derniere partie trouvee (le jeu ne le garde pas dans GameSession).</summary>
        public static MatchType LastMatchType = MatchType.Custom;

        /// <summary>
        /// Conventions ou un nom affiche peut etre un vrai pseudo : vrais pseudos, pseudos melanges, et "None"
        /// (parties avec des bots "NTF Agent" ou les humains gardent leur pseudo). Animaux, nourriture... : jamais.
        /// </summary>
        private static bool NamesCanBeReal(NamingConvention n) =>
            n == NamingConvention.RealUsernames || n == NamingConvention.NicknamesShuffled || n == NamingConvention.None;

        private static string MyName()
        {
            try { return SteamFriends.GetPersonaName(); } catch { return null; }
        }

        private static string MyId()
        {
            try { return SteamUser.GetSteamID().m_SteamID.ToString(); } catch { return null; }
        }

        /// <summary>Drapeau du joueur lui-meme (icone de l'option) ; celui de la Norvege si on ne le connait pas.</summary>
        public static Sprite MyFlag()
        {
            string cc = null, id = MyId();
            if (!string.IsNullOrEmpty(id))
            {
                if (cache == null) LoadCache();
                if (cache.TryGetValue(id, out var e)) cc = e.Country;
                else if (Settings.CountryFlags.Value) Request(id);
            }
            return Flag(cc) ?? Flag("no");
        }

        /// <summary>Codes pays disponibles (pour donner des drapeaux aleatoires aux bots du bac a sable).</summary>
        public static List<string> Codes()
        {
            if (atlas == null) LoadAtlas();
            return new List<string>(cells.Keys);
        }

        /// <summary>Pays impose pour un siege (bots du bac a sable, sans compte Steam).</summary>
        public static void SetFakeCountry(int slot, string cc)
        {
            fakeCountryBySlot[slot] = cc;
            Refresh();
        }
        private static readonly List<KeyValuePair<Image, string>> lobbyFlags = new List<KeyValuePair<Image, string>>();

        private static readonly AccessTools.FieldRef<LobbyUserPanel, Image> AvatarRef = AccessTools.FieldRefAccess<LobbyUserPanel, Image>("imgAvatar");
        private static readonly AccessTools.FieldRef<LobbyUserPanel, TextMeshProUGUI> NicknameRef = AccessTools.FieldRefAccess<LobbyUserPanel, TextMeshProUGUI>("txtNickname");
        private static readonly AccessTools.FieldRef<LobbyUserPanel, Text> ReadyRef = AccessTools.FieldRefAccess<LobbyUserPanel, Text>("txtReady");

        private static string CachePath => Path.Combine(Plugin.DataDir, "countries.json");

        // ------------------------------------------------------------------ drapeaux (planche embarquee)

        public static Sprite Flag(string cc)
        {
            if (string.IsNullOrEmpty(cc)) return null;
            if (sprites.TryGetValue(cc, out var s) && s != null) return s;
            if (atlas == null) LoadAtlas();
            if (!cells.TryGetValue(cc, out var r)) return null;
            s = Sprite.Create(atlas, r, new Vector2(0.5f, 0.5f), 100f);
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            sprites[cc] = s;
            return s;
        }

        private static void LoadAtlas()
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            using (var png = asm.GetManifestResourceStream("flags.png"))
            using (var txt = asm.GetManifestResourceStream("flags.txt"))
            {
                if (png == null || txt == null) return;
                var data = new byte[png.Length];
                png.Read(data, 0, data.Length);
                atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                ImageConversion.LoadImage(atlas, data);
                atlas.filterMode = FilterMode.Point;
                string[] codes = new StreamReader(txt).ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                const int w = 26, h = 20, cols = 16;
                for (int i = 0; i < codes.Length; i++)
                {
                    int x = (i % cols) * w;
                    int yTop = (i / cols) * h;
                    cells[codes[i].Trim()] = new Rect(x, atlas.height - yTop - h, w, h); // la texture a son origine en bas
                }
            }
        }

        // ------------------------------------------------------------------ pays des joueurs (profil Steam)

        private static void LoadCache()
        {
            cache = new Dictionary<string, Entry>();
            try
            {
                if (!File.Exists(CachePath)) return;
                if (!(MiniJson.Read(File.ReadAllText(CachePath)) is Dictionary<string, object> o)) return;
                foreach (var kv in o)
                    if (kv.Value is Dictionary<string, object> e)
                        cache[kv.Key] = new Entry { Country = MiniJson.Str(e, "cc"), Ticks = MiniJson.Long(e, "t") };
            }
            catch { }
        }

        private static void SaveCache()
        {
            try
            {
                var o = new Dictionary<string, object>();
                foreach (var kv in cache) o[kv.Key] = new Dictionary<string, object> { ["cc"] = kv.Value.Country, ["t"] = kv.Value.Ticks };
                File.WriteAllText(CachePath, MiniJson.Write(o));
            }
            catch { }
        }

        /// <summary>
        /// Code pays ("fr") si connu, "" si le profil n'en indique pas, null si pas encore lu (la lecture est lancee).
        /// Un pays deja connu est rendu tout de suite ; s'il date de plus de 2 jours, le profil est relu en fond.
        /// </summary>
        public static string CountryOf(string steamId)
        {
            if (string.IsNullOrEmpty(steamId) || !Settings.CountryFlags.Value) return null;
            if (cache == null) LoadCache();
            if (cache.TryGetValue(steamId, out var e))
            {
                if ((DateTime.UtcNow - new DateTime(e.Ticks, DateTimeKind.Utc)).TotalDays >= RefreshDays) Request(steamId);
                return e.Country;
            }
            Request(steamId);
            return null;
        }

        private static void Request(string steamId)
        {
            if (lastAttempt.TryGetValue(steamId, out var at) && (DateTime.UtcNow - at).TotalMinutes < RetryMinutes) return;
            if (queued.Add(steamId)) queue.Enqueue(steamId);
        }

        public static void Tick()
        {
            while (inFlight < 2 && queue.Count > 0 && Plugin.Instance != null)
            {
                inFlight++;
                Plugin.Instance.StartCoroutine(Fetch(queue.Dequeue()));
            }
        }

        private static IEnumerator Fetch(string steamId)
        {
            lastAttempt[steamId] = DateTime.UtcNow;
            string cc = null;
            using (var req = UnityWebRequest.Get("https://steamcommunity.com/profiles/" + steamId))
            {
                req.timeout = 12;
                yield return req.SendWebRequest();
                if (!req.isNetworkError && !req.isHttpError)
                {
                    var m = Regex.Match(req.downloadHandler.text ?? "", @"countryflags/([a-z]{2})\.gif");
                    cc = m.Success ? m.Groups[1].Value : "";
                }
            }
            inFlight--;
            queued.Remove(steamId);
            if (cc == null) yield break; // erreur reseau : on reessaiera plus tard
            cache[steamId] = new Entry { Country = cc, Ticks = DateTime.UtcNow.Ticks };
            SaveCache();
            Features.Safe("flags refresh", Refresh);
        }

        // ------------------------------------------------------------------ lobby

        public static void OnLobbyPanel(LobbyUserPanel panel, LobbyPlayer player)
        {
            if (panel == null || player == null) return;
            if (!string.IsNullOrEmpty(player.Nickname) && !string.IsNullOrEmpty(player.SteamId))
            {
                steamIdByName[player.Nickname] = player.SteamId;
            }

            var avatar = AvatarRef(panel);
            if (avatar == null) return;
            var row = avatar.transform.parent;
            var slot = row.Find("QolFlag");
            Image img;
            if (slot == null)
            {
                if (!Settings.CountryFlags.Value) return;
                WidenLobby(row);
                // La rangee n'a pas de mise en page automatique : avatar, drapeau, puis le pseudo decale d'autant
                var art = avatar.rectTransform;
                float flagX = art.anchoredPosition.x + art.sizeDelta.x * (1f - art.pivot.x) + 5f;
                var wrap = UIKit.Rect("QolFlag", row);
                wrap.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(flagX, 0f), new Vector2(26f, 20f));
                img = UIKit.Image(wrap, "Flag", null, Color.white);
                img.rectTransform.Stretch();
                PlaceName(panel, (RectTransform)row, flagX + 26f + 7f);
            }
            else img = slot.GetComponentInChildren<Image>(true);

            lobbyFlags.RemoveAll(kv => kv.Key == null || kv.Key == img);
            lobbyFlags.Add(new KeyValuePair<Image, string>(img, player.SteamId));
            Apply(img, player.SteamId);
        }

        private const float LobbyExtra = 60f;

        /// <summary>Elargit (une fois) la liste des joueurs du lobby custom vers la droite, avec les boutons du dessous.</summary>
        private static void WidenLobby(Transform row)
        {
            var list = row.parent as RectTransform;
            var panel = list != null ? list.parent as RectTransform : null;
            if (panel == null || panel.name != "PlayerList" || panel.Find("QolWide") != null) return;
            UIKit.Rect("QolWide", panel).sizeDelta = Vector2.zero; // deja elargie
            panel.sizeDelta += new Vector2(LobbyExtra, 0f);
            panel.anchoredPosition += new Vector2(LobbyExtra * (1f - panel.pivot.x), 0f);
            var layout = list.GetComponent<VerticalLayoutGroup>();
            if (layout != null)
            {
                layout.childControlWidth = true;
                layout.childForceExpandWidth = true;
            }
            var functions = panel.parent != null ? panel.parent.Find("Functions") : null;
            if (functions == null) return;
            foreach (var name in new[] { "btnCopyCode", "btnInvite" })
            {
                if (!(functions.Find(name) is RectTransform b)) continue;
                b.sizeDelta += new Vector2(LobbyExtra, 0f);
                b.anchoredPosition += new Vector2(LobbyExtra * b.pivot.x, 0f);
            }
        }

        /// <summary>Pseudo entre le drapeau et l'etat READY (le jeu reduit deja la taille d'un pseudo trop long).</summary>
        private static void PlaceName(LobbyUserPanel panel, RectTransform row, float left)
        {
            var name = NicknameRef(panel);
            if (name == null) return;
            var rt = name.rectTransform;
            float right = rt.anchoredPosition.x + rt.sizeDelta.x * (1f - rt.pivot.x);
            var ready = ReadyRef(panel);
            if (ready != null && row.parent is RectTransform list && list.rect.width > 0f)
            {
                var r = ready.rectTransform; // ancre a droite de la rangee
                right = list.rect.width + r.anchoredPosition.x - r.sizeDelta.x * r.pivot.x - 4f;
            }
            float width = Mathf.Max(60f, right - left);
            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(left + width * rt.pivot.x, rt.anchoredPosition.y);
        }

        // ------------------------------------------------------------------ partie

        public static void AttachGame(PlayManager pm)
        {
            gameFlags.Clear();
            steamIdBySlot.Clear();
            fakeCountryBySlot.Clear();
            var options = pm.GameSession != null ? pm.GameSession.Options : null;
            var naming = options != null ? options.NamingConvention : NamingConvention.Animals;
            bool custom = LastMatchType == MatchType.Custom;
            realNames = custom && naming == NamingConvention.RealUsernames;
            if (!NamesCanBeReal(naming))
            {
                Plugin.Log.LogInfo($"Flags: anonymous names ({naming}), no flags in game.");
                return;
            }
            // Un drapeau seulement pour un nom affiche qui est un vrai pseudo connu : le notre, ou ceux du lobby
            // (partie custom). Les bots et les noms anonymes n'en ont pas. En "shuffled", c'est le drapeau du
            // pseudo affiche, pas de la personne derriere.
            string myName = MyName(), myId = MyId();
            int shown = 0;
            foreach (var g in pm.GuysList)
            {
                string id = null;
                if (!string.IsNullOrEmpty(myName) && string.Equals(g.Username, myName, StringComparison.OrdinalIgnoreCase)) id = myId;
                else if (custom && !string.IsNullOrEmpty(g.Username)) steamIdByName.TryGetValue(g.Username, out id);
                if (!string.IsNullOrEmpty(id))
                {
                    steamIdBySlot[g.Slot] = id;
                    shown++;
                }

                if (g.txtUsername == null) continue;
                var img = UIKit.Image(g.txtUsername.transform, "QolFlag", null, Color.white);
                img.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 20f));
                img.gameObject.SetActive(false);
                gameFlags[g.Slot] = img;
            }
            Plugin.Log.LogInfo($"Flags: {shown}/{pm.GuysList.Count} players with a known Steam account ({naming}, {LastMatchType}).");
            Refresh();
        }

        public static void Detach() => gameFlags.Clear();

        /// <summary>Fin de partie : le jeu donne enfin les SteamID de tout le monde (utile en partie rapide).</summary>
        public static void OnGameEnd(GameEndPacket packet)
        {
            if (packet?.PlayerIdentities == null) return;
            if (!realNames) return;
            foreach (var id in packet.PlayerIdentities)
                if (!string.IsNullOrEmpty(id.Steamid)) steamIdBySlot[id.Slot] = id.Steamid;
            Refresh();
        }

        public static void Refresh()
        {
            SettingsPanel.RefreshIcons();
            lobbyFlags.RemoveAll(kv => kv.Key == null);
            foreach (var kv in lobbyFlags) Apply(kv.Key, kv.Value);

            if (!Game.Active) return;
            foreach (var kv in gameFlags)
            {
                var img = kv.Value;
                if (img == null) continue;
                steamIdBySlot.TryGetValue(kv.Key, out var id);
                if (fakeCountryBySlot.TryGetValue(kv.Key, out var fake)) ApplyCountry(img, fake);
                else Apply(img, id);
                if (!img.gameObject.activeSelf) continue;
                var guy = Game.PM.GuyArray[kv.Key];
                if (guy == null) continue;
                float w = Mathf.Min(guy.txtUsername.GetPreferredValues(guy.txtUsername.text).x, guy.txtUsername.rectTransform.rect.width);
                img.rectTransform.anchoredPosition = new Vector2(w / 2f + 16f, 1f);
            }
        }

        private static void Apply(Image img, string steamId) => ApplyCountry(img, CountryOf(steamId));

        private static void ApplyCountry(Image img, string cc)
        {
            var sprite = Flag(cc);
            bool show = Settings.CountryFlags.Value && sprite != null;
            if (show) img.sprite = sprite;
            var target = img.transform.parent != null && img.transform.parent.name == "QolFlag" ? img.transform.parent.gameObject : img.gameObject;
            if (target.activeSelf != show) target.SetActive(show);
        }
    }

    [HarmonyPatch(typeof(GameSession), nameof(GameSession.Load))]
    internal static class Patch_GameSessionLoad
    {
        private static void Prefix(GameFoundPacket gameFoundPacket)
        {
            if (gameFoundPacket != null) CountryFlags.LastMatchType = gameFoundPacket.MatchType;
            Features.Safe("favorites close", FavoritesPopup.Close); // partie trouvee : le panneau des favoris disparait
        }
    }

    [HarmonyPatch(typeof(LobbyUserPanel), nameof(LobbyUserPanel.SetPlayer))]
    internal static class Patch_LobbyUserPanel
    {
        private static void Postfix(LobbyUserPanel __instance, LobbyPlayer lobbyPlayer) =>
            Features.Safe("lobby flag", () => CountryFlags.OnLobbyPanel(__instance, lobbyPlayer));
    }
}
