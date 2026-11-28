// Modele : copie-le en Secrets.cs et remplace les cles (32 octets au hasard chacune). Tant que Secrets.cs manque,
// ce fichier sert de cles (toutes a zero) : le mod marche, mais ses messages codes ne se lisent qu'entre copies
// compilees avec les memes cles.
namespace QualityOfLife
{
    /// <summary>
    /// Cles des messages codes du chat. Elles sont masquees (pas de texte lisible dans la DLL), ce qui gene une lecture
    /// rapide sans empecher une retro-ingenierie determinee : chaque copie du mod doit pouvoir lire les messages.
    /// </summary>
    internal static class Secrets
    {
        public static byte[] Rules => Unmask(new byte[] { 0x0C, 0x9B, 0xA2, 0x14, 0x87, 0x9D, 0x5E, 0xC8, 0x2B, 0x83, 0x83, 0xFB, 0x5E, 0x65, 0xF3, 0x9F, 0xB4, 0x7A, 0xA3, 0x31, 0x4D, 0x17, 0xA3, 0x65, 0x9B, 0xE7, 0x05, 0xA7, 0xCD, 0x82, 0x1D, 0xEC });

        private static readonly byte[] Mask = new byte[] { 0x0C, 0x9B, 0xA2, 0x14, 0x87, 0x9D, 0x5E, 0xC8, 0x2B, 0x83, 0x83, 0xFB, 0x5E, 0x65, 0xF3, 0x9F, 0xB4, 0x7A, 0xA3, 0x31, 0x4D, 0x17, 0xA3, 0x65, 0x9B, 0xE7, 0x05, 0xA7, 0xCD, 0x82, 0x1D, 0xEC };

        private static byte[] Unmask(byte[] masked)
        {
            var k = new byte[masked.Length];
            for (int i = 0; i < k.Length; i++) k[i] = (byte)(masked[i] ^ Mask[i % Mask.Length]);
            return k;
        }
    }
}
