namespace Payload
{
    /// <summary>Etat du mod Payload pour les autres mods (Quality Of Life l'affiche dans son encart GAME MODE).</summary>
    public static class PayloadApi
    {
        /// <summary>La partie en cours est une partie Payload (lobby "Payload" ou partie de test en mode PAYLOAD, 7+ joueurs).</summary>
        public static bool IsPayloadGame => PayloadGame.IsPayloadGame;
    }
}
