using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Mindnight;
using Mindnight.DataAssets;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Controls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Skins favoris : une etoile sur chaque skin possede (boutique, inventaire, selecteur de skin) l'ajoute ou le retire,
    /// et un bouton dans le coin du selecteur de skin (menu principal et lobby custom) ouvre la liste des favoris pour
    /// changer de skin d'un clic, ou retirer un favori par son etoile. La liste est gardee dans la config.
    /// "Random Favorite" (sous "Random Skin") : le serveur recoit un favori tire au hasard, un nouveau apres chaque partie,
    /// pendant que le selecteur continue d'afficher le skin choisi ; decoche, le serveur reprend le skin affiche.
    /// </summary>
    internal static class FavoriteSkins
    {
        private const string DefaultSkin = "skin_default";
        private const float StarSize = 30f;

        private static ConfigEntry<string> stored;
        private static readonly List<int> favorites = new List<int>();

        public static void Bind(ConfigFile cfg)
        {
            stored = cfg.Bind("Skins", "Favorites", "", "Favorite skins (item ids), set with the stars on the skins.");
            randomFav = cfg.Bind("Skins", "RandomFavorite", false, "Wear a random favorite skin in each game (the skin selector keeps showing the chosen skin).");
            shownSkin = cfg.Bind("Skins", "ShownSkin", -1, "Skin chosen in the selector while Random Favorite is on (the server wears a random favorite).");
            favorites.Clear();
            foreach (var part in stored.Value.Split(','))
                if (int.TryParse(part.Trim(), out int id) && !favorites.Contains(id)) favorites.Add(id);
        }

        private static bool On => true; // toujours actif (plus d'option)

        private static List<ItemData> AllSkins => AccountControl.Instance?.SkinDataList?.Items;

        public static bool Owned(ItemData skin) =>
            skin != null && (IsDefault(skin) || AccountControl.Instance?.Stats?.ClaimedItems != null
            && AccountControl.Instance.Stats.ClaimedItems.Contains(skin.DatabaseAttributes.ItemId));

        private static bool IsDefault(ItemData skin) => skin != null && skin.InternalName == DefaultSkin;

        public static bool IsFavorite(ItemData skin) => skin != null && favorites.Contains(skin.DatabaseAttributes.ItemId);

        /// <summary>Ajoute ou retire un favori (jamais un skin qu'on n'a pas).</summary>
        public static void Toggle(ItemData skin)
        {
            if (skin == null || !Owned(skin)) return;
            int id = skin.DatabaseAttributes.ItemId;
            if (!favorites.Remove(id)) favorites.Add(id);
            stored.Value = string.Join(",", favorites.Select(i => i.ToString()).ToArray());
            RefreshStars();
            FavoritesPopup.RefreshIfOpen();
        }

        /// <summary>Favoris possedes, dans l'ordre d'ajout.</summary>
        public static List<SkinData> List()
        {
            var all = AllSkins;
            var res = new List<SkinData>();
            if (all == null) return res;
            foreach (int id in favorites)
                if (all.FirstOrDefault(s => s != null && s.DatabaseAttributes.ItemId == id) is SkinData sd && Owned(sd)) res.Add(sd);
            return res;
        }

        // ------------------------------------------------------------------ etoiles

        private static readonly List<QolFavoriteStar> stars = new List<QolFavoriteStar>();

        private static readonly string[] StarRows =
        {
            "....kk....",
            "...kffk...",
            "...kffk...",
            "kkkkffkkkk",
            "kffffffffk",
            ".kffffffk.",
            "..kffffk..",
            ".kffkkffk.",
            ".kfk..kfk.",
            ".kk....kk.",
        };

        public static Sprite StarSprite(bool full) => PixelArt.Build(full ? "fav_star_on" : "fav_star_off", StarRows, new Dictionary<char, Color32>
        {
            ['k'] = full ? new Color32(70, 48, 0, 255) : new Color32(160, 160, 160, 255),
            ['f'] = full ? new Color32(255, 214, 35, 255) : new Color32(30, 30, 30, 200),
        });

        /// <summary>Etoile dans un coin d'un element de skin ; elle suit le skin donne par getSkin.</summary>
        public static QolFavoriteStar Star(Transform parent, Func<ItemData> getSkin, Vector2 corner, Vector2 offset)
        {
            var img = UIKit.Image(parent, "QolFavoriteStar", StarSprite(false), Color.white, true);
            img.preserveAspect = true;
            img.rectTransform.Place(corner, corner, offset, new Vector2(StarSize, StarSize));
            var b = img.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.ColorTint;
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(1f, 1f, 0.75f, 1f);
            b.colors = cb;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            var star = img.gameObject.AddComponent<QolFavoriteStar>();
            star.GetSkin = getSkin;
            b.onClick.AddListener(() => Toggle(getSkin()));
            stars.Add(star);
            star.Refresh();
            return star;
        }

        public static void RefreshStars()
        {
            stars.RemoveAll(s => s == null);
            foreach (var s in stars) s.Refresh();
        }

        /// <summary>Etat d'une etoile : cachee pour un skin qu'on n'a pas (ou si l'option est coupee).</summary>
        public static void RefreshStar(QolFavoriteStar star)
        {
            var skin = star.GetSkin?.Invoke();
            bool show = On && skin != null && Owned(skin);
            if (star.gameObject.activeSelf != show) star.gameObject.SetActive(show);
            if (!show) return;
            bool fav = IsFavorite(skin);
            star.GetComponent<Image>().sprite = StarSprite(fav);
            UIKit.Tooltip(star.gameObject, fav ? "Favorite skin. Click to remove it from your favorites." : "Click to add this skin to your favorite skins.");
        }

        // ------------------------------------------------------------------ boutique et inventaire

        /// <summary>Case d'un skin (boutique ou inventaire) : etoile en haut a gauche (le bouton "i" du jeu est a droite).</summary>
        public static void OnStoreItem(ItemData item, StoreItem storeItem)
        {
            if (!(item is SkinData) || storeItem == null) return;
            var star = storeItem.GetComponentsInChildren<QolFavoriteStar>(true).FirstOrDefault();
            if (star == null) star = Star(storeItem.transform, () => storeItem != null ? storeItem.ItemRef : null, new Vector2(0f, 1f), new Vector2(20f, -20f));
            star.transform.SetAsLastSibling();
            star.Refresh();
        }

        // ------------------------------------------------------------------ selecteur de skin

        /// <summary>Selecteur de skin : etoile du skin affiche en haut a gauche, liste des favoris en haut a droite.</summary>
        public static void OnSkinSelector(SkinSelector selector)
        {
            if (selector == null) return;
            var t = selector.transform;
            var star = t.Find("QolFavoriteStar")?.GetComponent<QolFavoriteStar>();
            if (star == null)
            {
                var sel = selector;
                star = Star(t, () => sel != null ? Traverse.Create(sel).Field("m_currentSkin").GetValue<ItemData>() : null, new Vector2(0f, 1f), new Vector2(22f, -22f));

                var open = UIKit.Image(t, "QolFavoritesButton", Theme.GameSprite("whitepixel"), new Color(0f, 0f, 0f, 0.45f), true);
                open.rectTransform.Place(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-6f, -6f), new Vector2(40f, 34f));
                var icon = UIKit.Image(open.transform, "Star", StarSprite(true), Color.white);
                icon.preserveAspect = true;
                icon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-5f, 0f), new Vector2(24f, 24f));
                var arrow = UIKit.Text(open.transform, "Arrow", "v", 16, Theme.White, TextAnchor.MiddleCenter);
                arrow.rectTransform.Place(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-2f, -1f), new Vector2(12f, 20f));
                var b = open.gameObject.AddComponent<Button>();
                var cb = ColorBlock.defaultColorBlock;
                cb.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1f);
                b.colors = cb;
                b.navigation = new Navigation { mode = Navigation.Mode.None };
                b.onClick.AddListener(() => FavoritesPopup.Toggle((RectTransform)sel.transform));
                UIKit.Tooltip(open.gameObject, "Your favorite skins: pick one to wear it.");
            }
            star.Refresh();
            AddRandomToggle(selector);
            var button = t.Find("QolFavoritesButton");
            if (button != null && button.gameObject.activeSelf != On) button.gameObject.SetActive(On);
        }

        // ------------------------------------------------------------------ favori au hasard

        private static ConfigEntry<bool> randomFav;
        private static ConfigEntry<int> shownSkin;
        private static int sentSkin = -1;
        private static bool sessionReady, shownRestored, wasInGame;
        private static readonly System.Random rng = new System.Random();
        private static readonly List<Toggle> randomToggles = new List<Toggle>();
        private static readonly List<Toggle> gameRandomToggles = new List<Toggle>();

        public static bool RandomOn => randomFav != null && randomFav.Value;

        private static bool Online => NetworkManager.Instance != null && NetworkManager.Instance.IsAuthorized && AccountControl.Instance?.Stats != null;

        /// <summary>Un favori au hasard (pas le meme que le precedent s'il y en a plusieurs) ; null si la liste est vide.</summary>
        private static SkinData Pick()
        {
            var list = List();
            if (list.Count == 0) return null;
            var pool = list.Count > 1 ? list.Where(s => s.DatabaseAttributes.ItemId != sentSkin).ToList() : list;
            return pool[rng.Next(pool.Count)];
        }

        /// <summary>Tire un favori et l'envoie au serveur, sans toucher au skin affiche. Faux si rien n'est parti.</summary>
        public static bool Reroll()
        {
            if (!RandomOn || !Online) return false;
            var skin = Pick();
            if (skin == null)
            {
                if (AllSkins == null) return false; // liste des skins pas encore chargee : on reessaiera
                // aucun favori : le serveur reprend le skin affiche
                int shown = AccountControl.Instance.Stats.CurrentSkin;
                if (sentSkin != shown && sentSkin >= 0) NetworkManager.Instance.Send(new ChangeSkinPacket { SkinId = shown });
                sentSkin = shown;
                return true;
            }
            sentSkin = skin.DatabaseAttributes.ItemId;
            NetworkManager.Instance.Send(new ChangeSkinPacket { SkinId = sentSkin });
            Plugin.Log.LogInfo("Random favorite skin sent to the server: " + skin.DisplayName + ".");
            return true;
        }

        /// <summary>
        /// Partie de test hors ligne (elle habille le joueur sans le serveur) : le favori tire, sinon le skin affiche.
        /// </summary>
        public static string SandboxSkin()
        {
            if (!RandomOn) return null;
            var skin = Pick();
            if (skin == null) return null;
            sentSkin = skin.DatabaseAttributes.ItemId;
            return skin.InternalName;
        }

        /// <summary>Case "Random Favorite" cochee ou decochee.</summary>
        public static void SetRandom(bool on)
        {
            if (randomFav == null) return;
            if (randomFav.Value != on)
            {
                randomFav.Value = on;
                var ac = AccountControl.Instance;
                if (on)
                {
                    if (ac?.Stats != null) shownSkin.Value = ac.Stats.CurrentSkin;
                    // le hasard du jeu (parmi tous les skins, tire par le serveur) passerait avant le notre
                    foreach (var g in gameRandomToggles.Where(g => g != null && g.isOn).ToList()) g.isOn = false;
                    Reroll();
                }
                else
                {
                    sentSkin = -1;
                    if (Online) NetworkManager.Instance.Send(new ChangeSkinPacket { SkinId = ac.Stats.CurrentSkin }); // retour au skin affiche
                }
            }
            randomToggles.RemoveAll(t => t == null);
            foreach (var t in randomToggles) if (t.isOn != RandomOn) t.SetIsOnWithoutNotify(RandomOn);
        }

        /// <summary>Le serveur confirme le skin tire : on ne l'affiche pas (le selecteur garde le skin choisi).</summary>
        public static bool HideServerSkin(SkinChangedPacket packet)
        {
            if (!RandomOn || packet == null || packet.SkinId != sentSkin) return false;
            Plugin.Log.LogInfo("Random favorite skin confirmed by the server.");
            return true;
        }

        /// <summary>Un skin choisi au selecteur (ou dans la liste des favoris) : c'est le nouveau skin affiche, et on retire.</summary>
        public static void OnSkinChosen(int skinId)
        {
            if (!RandomOn) return;
            shownSkin.Value = skinId;
            Reroll();
        }

        /// <summary>
        /// A la connexion, le serveur renvoie le dernier skin porte (le favori tire) : on remet le skin choisi a l'ecran,
        /// puis on tire. Apres chaque partie, un nouveau tirage pour la suivante.
        /// </summary>
        public static void Tick()
        {
            if (PlayManager.Instance != null && FavoritesPopup.IsOpen) FavoritesPopup.Close(); // jamais en partie
            if (!Online) { sessionReady = shownRestored = false; return; }
            bool inGame = PlayManager.Instance != null;
            if (wasInGame && !inGame) Reroll();
            wasInGame = inGame;
            if (sessionReady || !RandomOn || inGame) return;
            var ac = AccountControl.Instance;
            if (!shownRestored)
            {
                var shown = AllSkins?.FirstOrDefault(s => s != null && s.DatabaseAttributes.ItemId == shownSkin.Value);
                if (shown == null) return; // skins pas encore charges : on reessaiera
                shownRestored = true;
                if (Owned(shown) && ac.Stats.CurrentSkin != shownSkin.Value)
                {
                    ac.Stats.CurrentSkin = shownSkin.Value;
                    ac.NotifyChange();
                }
            }
            sessionReady = Reroll();
        }

        /// <summary>Case "Random Favorite" sous la case "Random Skin" du jeu, dans le meme style.</summary>
        private static void AddRandomToggle(SkinSelector selector)
        {
            var game = Traverse.Create(selector).Field("tglRandomSkin").GetValue<Toggle>();
            if (game == null || game.transform.parent.Find("QolRandomFavorite") != null) return;
            var go = UnityEngine.Object.Instantiate(game.gameObject, game.transform.parent, false);
            go.name = "QolRandomFavorite";
            var tg = go.GetComponent<Toggle>();
            tg.onValueChanged = new Toggle.ToggleEvent();
            // les deux cases remontees juste sous SELECT, pour tenir dans le cadre du selecteur
            var grt = (RectTransform)game.transform;
            grt.anchoredPosition = new Vector2(grt.anchoredPosition.x, 43f);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = grt.anchoredPosition + new Vector2(0f, -24f);
            var label = go.GetComponentInChildren<Text>(true);
            if (label != null)
            {
                label.text = "Random Favorite";
                label.horizontalOverflow = HorizontalWrapMode.Overflow; // plus long que "Random Skin"
                label.raycastTarget = true; // pour l'infobulle (le clic remonte a la case)
                UIKit.Tooltip(label.gameObject, "Wear a random skin among your favorites: a new one each game. This selector keeps showing the skin you chose.");
            }
            tg.SetIsOnWithoutNotify(RandomOn);
            tg.onValueChanged.AddListener(SetRandom);
            game.onValueChanged.AddListener(v => { if (v) SetRandom(false); });
            randomToggles.Add(tg);
            gameRandomToggles.Add(game);
        }

        /// <summary>Met le skin choisi, comme le bouton SELECT du jeu.</summary>
        public static void Wear(SkinData skin)
        {
            if (skin == null || !Owned(skin) || AccountControl.Instance == null) return;
            if (AccountControl.Instance.Stats.CurrentSkin != skin.DatabaseAttributes.ItemId)
                AccountControl.Instance.SetCurrentSkin(skin.DatabaseAttributes.ItemId);
        }

        public static bool Wearing(SkinData skin) =>
            skin != null && AccountControl.Instance?.Stats != null && AccountControl.Instance.Stats.CurrentSkin == skin.DatabaseAttributes.ItemId;
    }

    /// <summary>Etoile de favori posee sur un element de skin.</summary>
    public class QolFavoriteStar : MonoBehaviour
    {
        public Func<ItemData> GetSkin;

        public void Refresh() => FavoriteSkins.RefreshStar(this);

        private void OnEnable() => Refresh();
    }

    /// <summary>Liste des skins favoris, ouverte depuis le coin du selecteur de skin : un clic met le skin.</summary>
    internal static class FavoritesPopup
    {
        private const float Cell = 150f, CellHeight = 232f, Gap = 12f;
        private const int Columns = 4;

        private static RectTransform blocker, panel, grid;
        private static RectTransform anchor;

        public static bool IsOpen => blocker != null && blocker.gameObject.activeSelf;

        public static void Toggle(RectTransform selector)
        {
            if (IsOpen) Close();
            else Open(selector);
        }

        public static void Close()
        {
            if (blocker != null) blocker.gameObject.SetActive(false);
        }

        public static void RefreshIfOpen()
        {
            if (IsOpen) Fill();
        }

        private static void Open(RectTransform selector)
        {
            anchor = selector;
            Build();
            Fill();
            blocker.gameObject.SetActive(true);
            blocker.SetAsLastSibling();
        }

        private static void Build()
        {
            if (blocker != null) return;
            var dim = UIKit.Image(Overlay.Root, "QolFavoriteSkins", null, new Color(0f, 0f, 0f, 0.35f), true);
            blocker = dim.rectTransform.Stretch();
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(Close);

            var frame = UIKit.Image(blocker, "Panel", PixelArt.PanelFrame(), Color.white, true);
            frame.gameObject.AddComponent<QolClickSink>();
            panel = frame.rectTransform;
            var title = UIKit.Text(panel, "Title", "Favorite skins", 40, Theme.White, TextAnchor.MiddleCenter);
            title.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(560f, 46f));
            var hint = UIKit.Text(panel, "Hint", "Click a skin to wear it, or its star to remove it. Add more with the stars on your skins (selector, inventory, shop).", 22, Theme.TextGray, TextAnchor.MiddleCenter);
            hint.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(580f, 56f));

            var view = UIKit.Image(panel, "View", Theme.GameSprite("whitepixel"), new Color(1f, 1f, 1f, 0.003f), true);
            view.rectTransform.Stretch(20f, 72f, 20f, 62f);
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            grid = UIKit.Rect("Grid", view.rectTransform);
            grid.anchorMin = grid.anchorMax = new Vector2(0.5f, 1f);
            grid.pivot = new Vector2(0.5f, 1f);
            scroll.content = grid;
            scroll.viewport = view.rectTransform;
            blocker.gameObject.SetActive(false);
        }

        private static void Fill()
        {
            for (int i = grid.childCount - 1; i >= 0; i--)
            {
                var ch = grid.GetChild(i).gameObject;
                ch.SetActive(false);
                UnityEngine.Object.Destroy(ch);
            }
            var list = FavoriteSkins.List();
            int cols = Mathf.Clamp(list.Count, 2, Columns), rows = Mathf.Max(1, (list.Count + cols - 1) / cols);
            float w = cols * Cell + (cols - 1) * Gap, h = rows * CellHeight + (rows - 1) * Gap;
            grid.sizeDelta = new Vector2(w, h);
            grid.anchoredPosition = Vector2.zero;
            float viewH = Mathf.Min(h, 2f * CellHeight + Gap + 60f); // au-dela de 2 lignes et quart, on fait defiler
            panel.sizeDelta = new Vector2(Mathf.Max(w + 40f, 620f), viewH + 134f);
            Position();

            if (list.Count == 0)
            {
                var empty = UIKit.Text(grid, "Empty", "No favorite skins yet.", 26, Theme.TextGray, TextAnchor.MiddleCenter);
                empty.rectTransform.Stretch();
            }
            for (int i = 0; i < list.Count; i++)
            {
                var skin = list[i];
                bool wearing = FavoriteSkins.Wearing(skin);
                var cell = UIKit.FlatButton(grid, "Skin_" + skin.InternalName, null, 0, wearing ? Theme.Hex("#3A4F6B") : Theme.Hex("#2E2E2E"), Theme.White, () =>
                {
                    FavoriteSkins.Wear(skin);
                    Close();
                });
                var rt = (RectTransform)cell.transform;
                rt.Place(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2((i % cols) * (Cell + Gap), -(i / cols) * (CellHeight + Gap)), new Vector2(Cell, CellHeight));
                if (skin.Preview != null)
                {
                    var img = UIKit.Image(rt, "Preview", skin.Preview, Color.white);
                    img.preserveAspect = true;
                    img.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(108f, 184f));
                }
                var name = UIKit.Text(rt, "Name", skin.DisplayName, 22, wearing ? Theme.Hex("#6A90FD") : Theme.White, TextAnchor.MiddleCenter);
                name.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(Cell - 6f, 36f));
                UIKit.Tooltip(cell.gameObject, wearing ? skin.DisplayName + " (you wear it)" : "Wear " + skin.DisplayName);
                // etoile pleine en haut a gauche : un clic retire le skin des favoris (la liste se refait)
                FavoriteSkins.Star(rt, () => skin, new Vector2(0f, 1f), new Vector2(20f, -20f)).transform.SetAsLastSibling();
            }
        }

        /// <summary>A cote du selecteur de skin, dans l'ecran.</summary>
        private static void Position()
        {
            var middle = new Vector2(0.5f, 0.5f);
            panel.anchorMin = panel.anchorMax = middle;
            panel.pivot = middle;
            Vector2 pos = anchor != null ? Overlay.FromWorld(anchor) : Vector2.zero;
            var root = (RectTransform)Overlay.Root;
            float halfW = root.rect.width / 2f - panel.sizeDelta.x / 2f - 10f, halfH = root.rect.height / 2f - panel.sizeDelta.y / 2f - 10f;
            panel.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, -halfW, halfW), Mathf.Clamp(pos.y, -halfH, halfH));
        }
    }

    [HarmonyPatch(typeof(StoreItemList), "UpdateUI")]
    internal static class Patch_FavoriteStoreItem
    {
        private static void Postfix(ItemData item, StoreItem storeItem) => Features.Safe("favorite star", () => FavoriteSkins.OnStoreItem(item, storeItem), once: true);
    }

    [HarmonyPatch(typeof(SkinSelector), "UpdateSkinSection")]
    internal static class Patch_FavoriteSelector
    {
        private static void Postfix(SkinSelector __instance) => Features.Safe("favorite selector", () => FavoriteSkins.OnSkinSelector(__instance), once: true);
    }

    [HarmonyPatch(typeof(AccountControl), "OnSkinChanged")]
    internal static class Patch_RandomFavoriteServerSkin
    {
        private static bool Prefix(SkinChangedPacket packet)
        {
            bool hide = false;
            Features.Safe("random favorite skin", () => hide = FavoriteSkins.HideServerSkin(packet));
            return !hide;
        }
    }

    [HarmonyPatch(typeof(AccountControl), nameof(AccountControl.SetCurrentSkin))]
    internal static class Patch_RandomFavoriteChosen
    {
        private static void Postfix(int skinId) => Features.Safe("random favorite chosen", () => FavoriteSkins.OnSkinChosen(skinId));
    }
}
