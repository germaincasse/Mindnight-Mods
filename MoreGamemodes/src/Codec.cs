using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Mindnight;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Messages codes des modes de jeu, de la forme "[PREFIXE] XXXXXXXXXXXXXXXXXXXX" (20 caracteres illisibles, meme taille
    /// pour tous). Contenu : un type de message, quatre octets de donnees et deux octets au hasard, masques par une cle
    /// commune a tous les mods (Secrets) et 4 octets au hasard : le meme contenu ne donne jamais deux fois le meme message.
    /// </summary>
    internal sealed class Codec
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const byte Magic = 0xA5;
        private const int Plain = 8; // octets masques
        private static readonly System.Random rng = new System.Random();

        public readonly string Prefix;
        private readonly byte[] key;
        private readonly byte maxKind;

        public Codec(string prefix, byte[] sharedKey, byte maxKind)
        {
            Prefix = prefix;
            key = sharedKey;
            this.maxKind = maxKind;
        }

        /// <summary>4 octets aleatoires + 8 octets masques : magie, type, deux donnees, deux octets de bourrage, deux au hasard.</summary>
        public string Encode(byte kind, byte d0, byte d1)
        {
            var pad = new byte[2];
            rng.NextBytes(pad);
            return Encode(kind, d0, d1, pad[0], pad[1]);
        }

        /// <summary>
        /// Meme format, les deux octets de bourrage portant des donnees. Le serveur remplace certaines suites de caracteres
        /// par un emoji ("X3", "XO"...), ce qui rend le message illisible pour les mods : on retire au sort jusqu'a obtenir
        /// un code sans X (les autres emojis contiennent tous un signe, absent de l'alphabet).
        /// </summary>
        public string Encode(byte kind, byte d0, byte d1, byte d2, byte d3)
        {
            while (true)
            {
                string code = EncodeOnce(kind, d0, d1, d2, d3);
                if (code.IndexOf('X', Prefix.Length) < 0) return code;
            }
        }

        private string EncodeOnce(byte kind, byte d0, byte d1, byte d2, byte d3)
        {
            var nonce = new byte[4];
            rng.NextBytes(nonce);
            var salt = new byte[2];
            rng.NextBytes(salt);
            var plain = new byte[] { Magic, kind, d0, d1, d2, d3, salt[0], salt[1] };
            var ks = KeyStream(nonce);
            var bytes = new byte[4 + Plain];
            Array.Copy(nonce, bytes, 4);
            for (int i = 0; i < Plain; i++) bytes[4 + i] = (byte)(plain[i] ^ ks[i]);
            return Prefix + Base32(bytes);
        }

        public bool Decode(string message, out byte kind, out byte d0, out byte d1) => Decode(message, out kind, out d0, out d1, out _, out _);

        public bool Decode(string message, out byte kind, out byte d0, out byte d1, out byte d2, out byte d3)
        {
            kind = d0 = d1 = d2 = d3 = 0;
            if (message == null || !message.StartsWith(Prefix)) return false;
            var bytes = FromBase32(message.Substring(Prefix.Length).Trim());
            if (bytes == null || bytes.Length != 4 + Plain) return false;
            var nonce = new byte[4];
            Array.Copy(bytes, nonce, 4);
            var ks = KeyStream(nonce);
            var plain = new byte[Plain];
            for (int i = 0; i < Plain; i++) plain[i] = (byte)(bytes[4 + i] ^ ks[i]);
            if (plain[0] != Magic || plain[1] > maxKind) return false;
            kind = plain[1];
            d0 = plain[2];
            d1 = plain[3];
            d2 = plain[4];
            d3 = plain[5];
            return true;
        }

        private byte[] KeyStream(byte[] nonce)
        {
            using (var sha = SHA256.Create())
            {
                var buf = new byte[key.Length + nonce.Length];
                Array.Copy(key, buf, key.Length);
                Array.Copy(nonce, 0, buf, key.Length, nonce.Length);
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
            foreach (char c in s.ToUpperInvariant())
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

    /// <summary>Outils de chat communs aux modes de jeu.</summary>
    internal static class ChatOut
    {
        public const int MaxLength = 140; // limite du chat du jeu

        /// <summary>Envoie un message comme si le joueur l'avait tape (le jeu refuse deux messages a moins de 0,25 s).</summary>
        public static IEnumerator Send(string text)
        {
            var nm = NetworkManager.Instance;
            if (nm == null || nm.gameSession == null) yield break;
            while (Time.time - nm.gameSession.lastChatSend < 0.35f) yield return null;
            nm.SendChat(text.Length <= MaxLength ? text : text.Substring(0, MaxLength));
        }

        /// <summary>Message + liste de noms, raccourcie avec "..." pour tenir dans les 140 caracteres du chat.</summary>
        public static string Fit(string head, string listLabel, List<string> names, string tail)
        {
            if (listLabel == null || names.Count == 0) return head;
            var sb = new StringBuilder(head + listLabel);
            for (int i = 0; i < names.Count; i++)
            {
                string next = (i > 0 ? ", " : "") + names[i];
                if (sb.Length + next.Length + tail.Length + 5 > MaxLength) { sb.Append(", ..."); break; }
                sb.Append(next);
            }
            sb.Append(tail);
            return sb.Length <= MaxLength ? sb.ToString() : sb.ToString().Substring(0, MaxLength);
        }

        /// <summary>Message local (rien n'est envoye), dans le chat de la partie.</summary>
        public static void System(string text)
        {
            var pm = PlayManager.Instance;
            if (pm != null && pm.ui != null && pm.ui.ChatControl != null) pm.ui.ChatControl.SystemMessage(ChatColors.TagModes(text));
        }
    }
}
