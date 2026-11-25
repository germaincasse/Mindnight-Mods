using System.Reflection;
using HarmonyLib;

namespace QualityOfLife
{
    /// <summary>
    /// Lecture de l'etat du mod More Game Modes (MoreGamemodes.Api), par reflexion : Quality Of Life marche sans lui.
    /// </summary>
    internal static class MoreGamemodesLink
    {
        private static bool looked;
        private static PropertyInfo modeProperty;
        private static MethodInfo knownAlignment;

        private static void Look()
        {
            if (looked) return;
            looked = true;
            var api = AccessTools.TypeByName("MoreGamemodes.Api");
            if (api == null) return;
            modeProperty = api.GetProperty("Mode", BindingFlags.Public | BindingFlags.Static);
            knownAlignment = api.GetMethod("KnownAlignment", BindingFlags.Public | BindingFlags.Static);
        }

        /// <summary>"PAYLOAD", "ALPHAS", ou null (mode du jeu, ou mod absent).</summary>
        public static string Mode
        {
            get
            {
                Look();
                try { return modeProperty?.GetValue(null) as string; }
                catch { return null; }
            }
        }

        public static bool IsAlphasGame => Mode == "ALPHAS";

        /// <summary>Alignement que le joueur connait vraiment pour ce siege (1 Alpha, 2 Beta, 0 inconnu).</summary>
        public static int KnownAlignment(int slot)
        {
            Look();
            try { return knownAlignment != null ? (int)knownAlignment.Invoke(null, new object[] { slot }) : 0; }
            catch { return 0; }
        }
    }
}
