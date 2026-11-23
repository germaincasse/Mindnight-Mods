using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.DataAssets;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Couleurs de joueur 9 et 10 (blanc et rouge) pour les parties de test a 9 ou 10 joueurs : le jeu n'en a plus que 8.
    /// Le fichier de palettes des skins ne garde que la palette de base (les couleurs d'origine des textures, rouges)
    /// et 8 variantes. On ajoute a chaque skin : le blanc (variante grise eclaircie) et le rouge (la palette de base,
    /// donc le skin tel qu'il est dessine). Plus les deux couleurs de texte (pseudos, chat).
    /// </summary>
    internal static class ExtraColors
    {
        public const int White = 8, Red = 9, Count = 10;
        private static bool done;

        /// <summary>Ajoute les deux couleurs si besoin. Faux si les donnees du jeu ne sont pas encore pretes.</summary>
        public static bool Ensure()
        {
            if (done) return true;
            var text = Traverse.Create(typeof(PlayerColors)).Field("TextColors").GetValue<List<Color>>();
            var skins = AccountControl.Instance?.SkinDataList?.Items;
            if (text == null || skins == null) return false;
            if (text.Count == 8)
            {
                text.Add(Theme.Hex("#EDEDED")); // blanc
                text.Add(Theme.Hex("#FF4F4F")); // rouge
            }
            int added = 0;
            // les versions femmes ont leurs propres palettes et ne sont pas dans la liste
            var all = new List<SkinData>();
            foreach (var item in skins)
                if (item is SkinData sd0)
                {
                    all.Add(sd0);
                    if (sd0.FemaleVersion != null) all.Add(sd0.FemaleVersion);
                }
            foreach (var sd in all.Distinct())
            {
                if (sd.ColorPalettes == null || sd.ColorPalettes.Count != 9) continue;
                // la palette 0 est la base, la palette k + 1 est la couleur k (3 gris)
                var white = new ColorPalette();
                foreach (var c in sd.ColorPalettes[4].PaletteColors) white.PaletteColors.Add(Color.Lerp(c, Color.white, 0.6f));
                var red = new ColorPalette();
                red.PaletteColors.AddRange(sd.ColorPalettes[0].PaletteColors);
                sd.ColorPalettes.Add(white);
                sd.ColorPalettes.Add(red);
                added++;
            }
            done = true;
            Plugin.Log.LogInfo($"Extra player colors: white and red added ({added} skins).");
            return true;
        }

        /// <summary>
        /// Le skin (et sa version femme si demandee) a-t-il une palette pour cette couleur ? Certaines versions femmes
        /// (skin_girlscout) n'en ont aucune : le jeu plante en faisant apparaitre le joueur.
        /// </summary>
        public static bool Supports(string skin, bool female, int color)
        {
            var sd = AccountControl.Instance?.SkinDataList?.Items?.FirstOrDefault(s => s != null && s.InternalName == skin) as SkinData;
            if (sd == null) return false;
            if (female && sd.FemaleVersion != null) sd = sd.FemaleVersion;
            return sd.ColorPalettes != null && sd.ColorPalettes.Count > color + 1;
        }
    }
}
