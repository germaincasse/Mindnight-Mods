using System.Collections.Generic;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>Petite icone pixel art devant chaque option du panneau (11 x 11, affichee 2 fois plus grande).</summary>
    internal static class OptionIcons
    {
        public const float Size = 22f;

        private static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
        {
            ['w'] = new Color32(205, 205, 205, 255),
            ['d'] = new Color32(120, 120, 120, 255),
            ['g'] = new Color32(61, 209, 61, 255),
            ['r'] = new Color32(237, 28, 37, 255),
            ['b'] = new Color32(60, 120, 230, 255),
            ['y'] = new Color32(255, 216, 74, 255),
            ['p'] = new Color32(201, 160, 255, 255),
        };

        private static readonly Dictionary<string, string[]> Glyphs = new Dictionary<string, string[]>
        {
            // "1." devant les noms
            ["Numbers"] = new[]
            {
                "...........",
                "...w...w...",
                "...w...w...",
                ".wwwwwwwww.",
                "...w...w...",
                "...w...w...",
                ".wwwwwwwww.",
                "...w...w...",
                "...w...w...",
                "...........",
                "...........",
            },
            // drapeau sur son mat
            ["CountryFlags"] = new[]
            {
                "d..........",
                "dbbbwwwrrr.",
                "dbbbwwwrrr.",
                "dbbbwwwrrr.",
                "dbbbwwwrrr.",
                "dbbbwwwrrr.",
                "d..........",
                "d..........",
                "d..........",
                "d..........",
                "dd.........",
            },
            // un noeud et les pastilles de son equipe
            ["TeamPips"] = new[]
            {
                "...........",
                "..www...r..",
                ".wwwww.....",
                "wwwwwww.b..",
                "wwwwwww....",
                "wwwwwww.y..",
                ".wwwww.....",
                "..www...g..",
                "...........",
                "...........",
                "...........",
            },
            // chronometre
            ["Timer"] = new[]
            {
                "....www....",
                ".....w.....",
                "...wwwww...",
                "..w.....w..",
                ".w...w...w.",
                ".w...w...w.",
                ".w...ww..w.",
                ".w.......w.",
                "..w.....w..",
                "...wwwww...",
                "...........",
            },
            // manette
            ["ModeBadge"] = new[]
            {
                "...........",
                "...........",
                "..wwwwwww..",
                ".wwwwwwwww.",
                "wwdwwwwwrww",
                "wdddwwwwwww",
                "wwdwwwwgwww",
                "wwwwwwwwwww",
                "www.....www",
                "ww.......ww",
                "...........",
            },
            // liste de propositions, votes pour et contre
            ["DetailedVoteHistory"] = new[]
            {
                "...........",
                "gg.wwwwwww.",
                "gg.........",
                "...........",
                "rr.wwwwww..",
                "rr.........",
                "...........",
                "gg.wwwwwww.",
                "gg.........",
                "...........",
                "...........",
            },
            // horloge
            ["Timestamps"] = new[]
            {
                "...wwwww...",
                "..w.....w..",
                ".w...w...w.",
                "w....w....w",
                "w....w....w",
                "w....www..w",
                "w.........w",
                ".w.......w.",
                "..w.....w..",
                "...wwwww...",
                "...........",
            },
            // horloge avec la trotteuse
            ["TimestampSeconds"] = new[]
            {
                "...wwwww...",
                "..w.....w..",
                ".w...w...w.",
                "w....w....w",
                "w....w....w",
                "w....w....w",
                "w.....r...w",
                ".w.....r.w.",
                "..w.....w..",
                "...wwwww...",
                "...........",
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
            // poignee de redimensionnement du chat
            ["Resize"] = new[]
            {
                "...........",
                ".....wwwww.",
                "........ww.",
                ".......w.w.",
                "......w..w.",
                ".w...w...w.",
                ".w..w......",
                ".w.w.......",
                ".ww........",
                ".wwwww.....",
                "...........",
            },
            // fleche qui revient
            ["RESET_CHAT_SIZE"] = new[]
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

        /// <summary>Icone de l'option (cle de config ou libelle d'une ligne-bouton), null si elle n'en a pas.</summary>
        public static Sprite For(string key)
        {
            if (key == "Hammer") return PixelArt.HammerIcon();
            return Glyphs.TryGetValue(key, out var rows) ? PixelArt.Build("opt_" + key, rows, Palette) : null;
        }
    }
}
