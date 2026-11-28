namespace MoreGamemodes
{
    /// <summary>Etat des modes de jeu pour les autres mods (Quality Of Life, par reflexion).</summary>
    public static class Api
    {
        /// <summary>La partie en cours est une partie Payload (lobby "Payload" ou partie de test en mode PAYLOAD, 5+ joueurs).</summary>
        public static bool IsPayloadGame => PayloadGame.IsPayloadGame;

        /// <summary>La partie en cours est une partie Alphas (lobby "Alphas" ou partie de test en mode ALPHAS, 5 a 7 joueurs).</summary>
        public static bool IsAlphasGame => AlphasGame.IsAlphasGame;

        /// <summary>Nom du mode en cours ("PAYLOAD", "ALPHAS"), null pour un mode du jeu.</summary>
        public static string Mode => AlphasGame.IsAlphasGame ? "ALPHAS" : PayloadGame.IsPayloadGame ? "PAYLOAD" : null;

        /// <summary>
        /// Alignement que le joueur a le droit de voir pour ce siege : 1 Alpha, 2 Beta, 0 inconnu
        /// (soi-meme, ses coequipiers s'il est hacker, tout le monde a la fin).
        /// </summary>
        public static int KnownAlignment(int slot) => AlphasGame.KnownAlignment(slot);

        /// <summary>Alignement reel d'un siege (pour les bots de la partie de test) : 1 Alpha, 2 Beta, 0 pas encore distribue.</summary>
        public static int Alignment(int slot)
        {
            if (!AlphasGame.IsAlphasGame) return 0;
            int truth = SandboxBridge.AlphasTruth(slot); // notre mod ne connait que ses coequipiers : les bots lisent le tirage
            return truth != 0 ? truth : AlphasGame.AlignmentOf(slot);
        }

        /// <summary>"2 Alphas, 2 Betas, 1 random" pour n joueurs (vide hors de 5 a 8).</summary>
        public static string Composition(int players) => AlphasGame.CompositionText(players, false);
    }
}
