using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace MoreGamemodes
{
    /// <summary>Paire de cles d'un joueur pour une partie (tiree au debut, jamais enregistree).</summary>
    internal sealed class Identity
    {
        public readonly byte[] Private, Public;

        private Identity(byte[] priv)
        {
            Private = priv;
            Public = X25519.PublicKey(priv);
        }

        public static Identity New() => new Identity(X25519.NewPrivateKey());
    }

    /// <summary>
    /// Messages secrets d'un mode de jeu, sans cle commune aux mods :
    ///   1. Au debut de la partie, chaque mod tire une paire de cles et publie sa cle publique ("[PREFIXE] " + 53 caracteres).
    ///   2. Ensuite, chaque message contient un champ pour chaque siege, chiffre avec le secret que seuls l'envoyeur et ce
    ///      siege peuvent calculer (X25519). Chacun ne lit que le sien ; tous les champs ont la meme forme, et tout le monde
    ///      envoie le meme nombre de messages : de l'exterieur, on ne voit ni qui dit quoi, ni a qui.
    /// Le serveur attribue chaque message du chat a son siege : personne ne peut publier une cle a la place d'un autre.
    /// </summary>
    internal sealed class SecretChannel
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        public const byte KeyType = 1;
        private const int FieldSize = 3;   // 2 octets de controle + 1 octet de donnee
        private const ushort Check = 0x5C93;
        private static readonly System.Random rng = new System.Random();

        public readonly string Prefix;
        private readonly byte[] label;
        private Identity me;
        private readonly Dictionary<int, byte[]> keys = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> shared = new Dictionary<int, byte[]>();

        public SecretChannel(string prefix, string label)
        {
            Prefix = prefix;
            this.label = Encoding.UTF8.GetBytes(label);
        }

        /// <summary>Nouvelle partie (ou relance) : nouvelle paire de cles, celles des autres oubliees.</summary>
        public void Reset()
        {
            me = NewIdentity();
            keys.Clear();
            shared.Clear();
        }

        /// <summary>Paire dont l'annonce ne contient pas de X (le serveur change "X3" en emoji).</summary>
        public Identity NewIdentity()
        {
            while (true)
            {
                var id = Identity.New();
                if (KeyMessage(id).IndexOf('X', Prefix.Length) < 0) return id;
            }
        }

        public Identity Me => me ?? (me = NewIdentity());

        public bool HasKey(int slot) => keys.ContainsKey(slot);

        public int KeyCount => keys.Count;

        public string KeyMessage() => KeyMessage(Me);

        public string KeyMessage(Identity id)
        {
            var bytes = new byte[33];
            bytes[0] = KeyType;
            Array.Copy(id.Public, 0, bytes, 1, 32);
            return Prefix + Base32(bytes);
        }

        /// <summary>
        /// Message de ce type avec une donnee par siege (0..seats-1). Le champ de l'envoyeur, et celui d'un siege dont
        /// on n'a pas la cle, est rempli au hasard.
        /// </summary>
        public string Vector(byte type, int senderSlot, int seats, Func<int, byte> data) => Vector(Me, type, senderSlot, seats, data);

        public string Vector(Identity sender, byte type, int senderSlot, int seats, Func<int, byte> data)
        {
            var values = new byte[seats];
            for (int r = 0; r < seats; r++) values[r] = r == senderSlot ? (byte)0 : data(r);
            var secrets = new byte[seats][];
            for (int r = 0; r < seats; r++)
                if (r != senderSlot && keys.TryGetValue(r, out var pub))
                    secrets[r] = sender == me ? SharedWith(r) : Derive(X25519.SharedSecret(sender.Private, pub));
            string text = null;
            for (int attempt = 0; attempt < 400; attempt++)
            {
                var bytes = new byte[3 + seats * FieldSize];
                bytes[0] = type;
                bytes[1] = (byte)rng.Next(256);
                bytes[2] = (byte)rng.Next(256);
                for (int r = 0; r < seats; r++)
                {
                    int o = 3 + r * FieldSize;
                    if (secrets[r] == null)
                    {
                        for (int i = 0; i < FieldSize; i++) bytes[o + i] = (byte)rng.Next(256);
                        continue;
                    }
                    var ks = Stream(secrets[r], type, bytes[1], bytes[2], senderSlot, r);
                    bytes[o] = (byte)((Check >> 8) ^ ks[0]);
                    bytes[o + 1] = (byte)((Check & 0xFF) ^ ks[1]);
                    bytes[o + 2] = (byte)(values[r] ^ ks[2]);
                }
                text = Prefix + Base32(bytes);
                if (text.IndexOf('X', Prefix.Length) < 0) break;
            }
            return text;
        }

        /// <summary>Lecture d'un message du chat (type 0 : pas un message de ce canal).</summary>
        public struct Received
        {
            public byte Type;
            /// <summary>Le champ de notre siege a ete dechiffre (envoye pour nous, avec notre cle).</summary>
            public bool HasField;
            public byte Data;
        }

        public Received Read(int senderSlot, int mySlot, string message)
        {
            var res = new Received();
            if (message == null || !message.StartsWith(Prefix)) return res;
            var bytes = FromBase32(message.Substring(Prefix.Length).Trim());
            if (bytes == null || bytes.Length < 1) return res;
            if (bytes[0] == KeyType)
            {
                if (bytes.Length != 33) return res;
                var pub = new byte[32];
                Array.Copy(bytes, 1, pub, 0, 32);
                keys[senderSlot] = pub;
                shared.Remove(senderSlot);
                res.Type = KeyType;
                return res;
            }
            if ((bytes.Length - 3) % FieldSize != 0 || bytes.Length < 3 + FieldSize) return res;
            res.Type = bytes[0];
            int seats = (bytes.Length - 3) / FieldSize;
            if (mySlot < 0 || mySlot >= seats || senderSlot == mySlot || !keys.ContainsKey(senderSlot)) return res;
            var ks = Stream(SharedWith(senderSlot), bytes[0], bytes[1], bytes[2], senderSlot, mySlot);
            int o = 3 + mySlot * FieldSize;
            int check = ((bytes[o] ^ ks[0]) << 8) | (bytes[o + 1] ^ ks[1]);
            if (check != Check) return res;
            res.HasField = true;
            res.Data = (byte)(bytes[o + 2] ^ ks[2]);
            return res;
        }

        /// <summary>Le texte a la forme d'un message de ce canal (pour le cacher du chat).</summary>
        public bool Looks(string message)
        {
            if (message == null || !message.StartsWith(Prefix)) return false;
            var bytes = FromBase32(message.Substring(Prefix.Length).Trim());
            return bytes != null && bytes.Length >= 1 && (bytes[0] == KeyType ? bytes.Length == 33 : bytes.Length >= 3 + FieldSize && (bytes.Length - 3) % FieldSize == 0);
        }

        private byte[] SharedWith(int slot)
        {
            if (shared.TryGetValue(slot, out var s)) return s;
            s = Derive(X25519.SharedSecret(Me.Private, keys[slot]));
            shared[slot] = s;
            return s;
        }

        private byte[] Derive(byte[] dh)
        {
            using (var sha = SHA256.Create())
            {
                var buf = new byte[label.Length + dh.Length];
                Array.Copy(label, buf, label.Length);
                Array.Copy(dh, 0, buf, label.Length, dh.Length);
                return sha.ComputeHash(buf);
            }
        }

        private static byte[] Stream(byte[] secret, byte type, byte n0, byte n1, int sender, int recipient)
        {
            using (var sha = SHA256.Create())
            {
                var buf = new byte[secret.Length + 5];
                Array.Copy(secret, buf, secret.Length);
                buf[secret.Length] = type;
                buf[secret.Length + 1] = n0;
                buf[secret.Length + 2] = n1;
                buf[secret.Length + 3] = (byte)sender;
                buf[secret.Length + 4] = (byte)recipient;
                return sha.ComputeHash(buf);
            }
        }

        private static string Base32(byte[] data)
        {
            var sb = new StringBuilder();
            int buffer = 0, bits = 0;
            foreach (var b in data)
            {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5)
                {
                    sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        private static byte[] FromBase32(string s)
        {
            var bytes = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char c in s)
            {
                int v = Alphabet.IndexOf(c);
                if (v < 0) return null;
                buffer = (buffer << 5) | v;
                bits += 5;
                if (bits >= 8)
                {
                    bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                    bits -= 8;
                }
            }
            return bytes.ToArray();
        }
    }
}
