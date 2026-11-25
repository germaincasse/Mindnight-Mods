using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Icone devant chaque option, la meme dans le menu Echap et dans la fenetre QoL Rules. Autant que possible, ce qu'on
    /// voit en partie : marteau, horloge du chrono, icone de mode et coche / croix des votes du jeu, drapeau du joueur,
    /// pastilles, poignee du chat, boutons du filtre... Sinon un pixel art de 11 x 11 affiche 2 fois plus grand.
    /// </summary>
    internal static class OptionIcons
    {
        /// <summary>Largeur reservee a l'icone devant le libelle (Wide : assez pour les boutons du filtre de chat).</summary>
        public const float Slot = 30f, WideSlot = 62f, Gap = 8f;

        /// <summary>Options qui n'ont pas de ligne dans le menu Echap, seulement dans les regles.</summary>
        public const string NotesAndTags = "NotesAndTags", ChatFilter = "ChatFilter", OtherMods = "OtherMods";

        private const float Size = 22f;
        private const int SuspectTag = 3;

        private static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
        {
            ['w'] = new Color32(205, 205, 205, 255),
            ['d'] = new Color32(120, 120, 120, 255),
            ['v'] = new Color32(61, 209, 61, 255),
            ['r'] = new Color32(237, 28, 37, 255),
            ['b'] = new Color32(60, 120, 230, 255),
            ['y'] = new Color32(255, 216, 74, 255),
            ['p'] = new Color32(201, 160, 255, 255),
            ['G'] = new Color32(41, 174, 24, 255),
            ['g'] = new Color32(33, 138, 16, 255),
            ['R'] = new Color32(200, 18, 48, 255),
            ['q'] = new Color32(132, 16, 33, 255),
        };

        private static readonly Dictionary<string, string[]> Glyphs = new Dictionary<string, string[]>
        {
            // manette
            ["ModeBadge"] = new[]
            {
                "...........",
                "...........",
                "..wwwwwww..",
                ".wwwwwwwww.",
                "wwdwwwwwrww",
                "wdddwwwwwww",
                "wwdwwwwvwww",
                "wwwwwwwwwww",
                "www.....www",
                "ww.......ww",
                "...........",
            },
            // coche et croix de l'historique des votes, tant que celles du jeu ne sont pas chargees (avant la 1re partie)
            ["VoteFor"] = new[]
            {
                ".........G.",
                "........GGg",
                ".......GGgg",
                ".G....GGgg.",
                "GGG..GGgg..",
                "gGGGGGgg...",
                ".gGGGgg....",
                "..gGgg.....",
                "...gg......",
            },
            ["VoteAgainst"] = new[]
            {
                ".R.....R.",
                "RRR...RRR",
                "qRRR.RRRq",
                ".qRRRRRq.",
                "..RRRRR..",
                ".RRRRRRR.",
                "RRRq.qRRR",
                "qRq...qRq",
                ".q.....q.",
            },
            // grand A, petit a
            ["TextSize"] = new[]
            {
                "...........",
                "..w........",
                ".w.w.......",
                "w...w......",
                "w...w..ww..",
                "wwwww....w.",
                "w...w..www.",
                "w...w.w..w.",
                "w...w..ww.w",
                "...........",
                "...........",
            },
            // piece de puzzle
            [OtherMods] = new[]
            {
                "....ww.....",
                "...wwww....",
                "....ww.....",
                ".wwwwwww...",
                ".wwwwwww.w.",
                ".wwwwwwwwww",
                ".wwwwwwwwww",
                ".wwwwwww.w.",
                ".www.www...",
                ".ww...ww...",
                ".www.www...",
            },
            // fleche qui revient
            ["Reset_chat_size"] = new[]
            {
                "...........",
                "...wwww.w..",
                "..w....ww..",
                ".w....www..",
                ".w.........",
                ".w.......w.",
                ".w.......w.",
                "..w.....w..",
                "...wwwww...",
                "...........",
                "...........",
            },
        };

        // ------------------------------------------------------------------ construction

        // images dont le sprite peut se charger ou changer apres la creation du panneau
        private static readonly List<KeyValuePair<Image, Func<Sprite>>> live = new List<KeyValuePair<Image, Func<Sprite>>>();
        // sprites du jeu gardes d'une scene a l'autre (l'icone de mode vient du menu, les votes de la partie)
        private static readonly Dictionary<string, Sprite> kept = new Dictionary<string, Sprite>();

        /// <summary>Icone de l'option (cle de config, ou libelle d'une ligne-bouton) centree a cet endroit de la ligne. Faux si elle n'en a pas.</summary>
        public static bool Add(Transform row, string key, float centerX)
        {
            var rt = UIKit.Rect("Icon", row).Place(new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(centerX, 0f), new Vector2(Slot, 36f));
            switch (key)
            {
                case "Numbers": // comme devant les pseudos
                    Label(rt, "1.", 28, PlayerColors.GetTextColor(0), 0f);
                    break;
                case "Hammer": // son dessin ne remplit pas son image
                    Live(rt, () => FromGame("emoji_hammer") ?? PixelArt.HammerIcon(), 0f, 0f, 36f, 36f);
                    break;
                case "CountryFlags":
                    Live(rt, CountryFlags.MyFlag, 0f, 0f, 26f, 20f);
                    break;
                case "TeamPips":
                    Pic(rt, PixelArt.Pip(PlayerColors.GetTextColor(0)), 0f, 9.5f, 16f, 16f);
                    Pic(rt, PixelArt.Pip(PlayerColors.GetTextColor(4)), 0f, -9.5f, 16f, 16f);
                    break;
                case "Timer": // horloge a cote de GAME TIME
                    Pic(rt, PixelArt.ClockIcon(Theme.Hex("#CDCDCD")), 0f, 0f, 21f, 21f);
                    break;
                case "ModeBadge": // icone du mode DEFAULT dans la liste des lobbys
                    Live(rt, () => FromGame("default_gamemode") ?? Glyph(key), 0f, 0f, 28f, 28f);
                    break;
                case "DetailedVoteHistory":
                    Live(rt, () => Kept("VoteFor") ?? Glyph("VoteFor"), -8f, 0f, 15f, 12f);
                    Live(rt, () => Kept("VoteAgainst") ?? Glyph("VoteAgainst"), 8f, 0f, 13f, 13f);
                    break;
                case "Timestamps": // l'heure comme dans le chat
                    Label(rt, "12:34", 16, Theme.Hex("#9A9A9A"), 0f);
                    break;
                case "TimestampSeconds":
                    Label(rt, ":56", 18, Theme.Hex("#9A9A9A"), 0f);
                    break;
                case "Resize": // la poignee en haut a droite du chat
                    Box(rt, Theme.TabIdle, 0f, 24f, 24f);
                    Pic(rt, ChatResize.Icon(), 0f, 0f, 18f, 18f);
                    break;
                case NotesAndTags:
                    Pic(rt, TagArt.Opinion(SuspectTag), -15f, 0f, 27f, 27f);
                    Pic(rt, TagArt.Notes(), 15f, 0f, 27f, 27f);
                    break;
                case ChatFilter: // quelques boutons du filtre, un joueur choisi
                    for (int i = 0; i < 3; i++)
                    {
                        float x = (i - 1) * 21f;
                        Box(rt, i == 1 ? ChatFeature.FilterOn : Theme.TabIdle, x, 18f, 22f);
                        Label(rt, (i + 1).ToString(), 18, PlayerColors.GetTextColor(i), x);
                    }
                    break;
                default:
                    var sprite = Glyph(key);
                    if (sprite == null)
                    {
                        UnityEngine.Object.Destroy(rt.gameObject);
                        return false;
                    }
                    Pic(rt, sprite, 0f, 0f, Size, Size);
                    break;
            }
            return true;
        }

        /// <summary>Icone d'une fonction que l'hote peut interdire : celle de son option.</summary>
        public static string KeyOf(Ban ban)
        {
            switch (ban)
            {
                case Ban.PlayerNumbers: return "Numbers";
                case Ban.HammerIcon: return "Hammer";
                case Ban.NodePips: return "TeamPips";
                case Ban.GameTimer: return "Timer";
                case Ban.GameMode: return "ModeBadge";
                case Ban.DetailedVotes: return "DetailedVoteHistory";
                case Ban.ChatTimestamps: return "Timestamps";
                case Ban.ChatTextSize: return "TextSize";
                case Ban.ChatResize: return "Resize";
                case Ban.NotesAndTags: return NotesAndTags;
                case Ban.ChatFilter: return ChatFilter;
                default: return "";
            }
        }

        /// <summary>Le marteau du jeu, le drapeau du joueur, les votes... peuvent changer ou se charger apres la creation du panneau.</summary>
        public static void Refresh()
        {
            live.RemoveAll(kv => kv.Key == null);
            foreach (var kv in live)
            {
                var s = kv.Value();
                if (s != null && kv.Key.sprite != s) kv.Key.sprite = s;
            }
        }

        /// <summary>Menu principal : garde les sprites qui n'existent que la.</summary>
        public static void OnMainMenu()
        {
            FromGame("default_gamemode");
            FromGame("emoji_hammer");
        }

        /// <summary>Partie : garde la coche et la croix de l'historique des votes du jeu.</summary>
        public static void KeepVotes(Sprite votedFor, Sprite votedAgainst)
        {
            if (votedFor != null) kept["VoteFor"] = votedFor;
            if (votedAgainst != null) kept["VoteAgainst"] = votedAgainst;
        }

        private static Sprite Kept(string name) => kept.TryGetValue(name, out var s) && s != null ? s : null;

        private static Sprite FromGame(string name)
        {
            var s = Kept(name);
            if (s != null) return s;
            s = Theme.GameSprite(name);
            if (s != null) kept[name] = s;
            return s;
        }

        private static Sprite Glyph(string key) => Glyphs.TryGetValue(key, out var rows) ? PixelArt.Build("opt_" + key, rows, Palette) : null;

        private static Image Pic(RectTransform parent, Sprite sprite, float x, float y, float w, float h)
        {
            var img = UIKit.Image(parent, "Image", sprite, Color.white);
            img.preserveAspect = true;
            var middle = new Vector2(0.5f, 0.5f);
            img.rectTransform.Place(middle, middle, new Vector2(x, y), new Vector2(w, h));
            return img;
        }

        /// <summary>Petit fond uni de bouton.</summary>
        private static void Box(RectTransform parent, Color color, float x, float w, float h)
        {
            var middle = new Vector2(0.5f, 0.5f);
            UIKit.Image(parent, "Box", null, color).rectTransform.Place(middle, middle, new Vector2(x, 0f), new Vector2(w, h));
        }

        private static void Live(RectTransform parent, Func<Sprite> sprite, float x, float y, float w, float h) =>
            live.Add(new KeyValuePair<Image, Func<Sprite>>(Pic(parent, sprite(), x, y, w, h), sprite));

        private static void Label(RectTransform parent, string text, int size, Color color, float x)
        {
            var t = UIKit.Text(parent, "Text", text, size, color, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var middle = new Vector2(0.5f, 0.5f);
            t.rectTransform.Place(middle, middle, new Vector2(x, 0f), new Vector2(Slot, 30f));
        }
    }
}
