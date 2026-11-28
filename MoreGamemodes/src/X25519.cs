using System.Security.Cryptography;

namespace MoreGamemodes
{
    /// <summary>
    /// Echange de cles X25519 (RFC 7748), d'apres TweetNaCl : le Mono du jeu n'en fournit pas. Deux joueurs qui
    /// publient leur cle publique obtiennent chacun le meme secret, que personne d'autre ne peut calculer.
    /// </summary>
    internal static class X25519
    {
        private static readonly long[] K121665 = { 0xDB41, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        private static readonly byte[] BasePoint = Base();

        private static byte[] Base()
        {
            var b = new byte[32];
            b[0] = 9;
            return b;
        }

        /// <summary>Cle privee au hasard (generateur cryptographique).</summary>
        public static byte[] NewPrivateKey()
        {
            var k = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
            return k;
        }

        public static byte[] PublicKey(byte[] privateKey) => ScalarMult(privateKey, BasePoint);

        /// <summary>Secret partage avec le joueur de cette cle publique.</summary>
        public static byte[] SharedSecret(byte[] privateKey, byte[] otherPublicKey) => ScalarMult(privateKey, otherPublicKey);

        public static byte[] ScalarMult(byte[] n, byte[] p)
        {
            var z = new byte[32];
            for (int i = 0; i < 31; i++) z[i] = n[i];
            z[31] = (byte)((n[31] & 127) | 64);
            z[0] &= 248;
            var x = new long[16];
            Unpack(x, p);
            long[] a = new long[16], b = new long[16], c = new long[16], d = new long[16], e = new long[16], f = new long[16];
            for (int i = 0; i < 16; i++) b[i] = x[i];
            a[0] = d[0] = 1;
            for (int i = 254; i >= 0; --i)
            {
                long r = (z[i >> 3] >> (i & 7)) & 1;
                Sel(a, b, r);
                Sel(c, d, r);
                Add(e, a, c);
                Sub(a, a, c);
                Add(c, b, d);
                Sub(b, b, d);
                Mul(d, e, e);
                Mul(f, a, a);
                Mul(a, c, a);
                Mul(c, b, e);
                Add(e, a, c);
                Sub(a, a, c);
                Mul(b, a, a);
                Sub(c, d, f);
                Mul(a, c, K121665);
                Add(a, a, d);
                Mul(c, c, a);
                Mul(a, d, f);
                Mul(d, b, x);
                Mul(b, e, e);
                Sel(a, b, r);
                Sel(c, d, r);
            }
            Inv(c, c);
            Mul(a, a, c);
            var q = new byte[32];
            Pack(q, a);
            return q;
        }

        private static void Carry(long[] o)
        {
            for (int i = 0; i < 16; i++)
            {
                o[i] += 1L << 16;
                long c = o[i] >> 16;
                if (i < 15) o[i + 1] += c - 1;
                else o[0] += 38 * (c - 1);
                o[i] -= c << 16;
            }
        }

        private static void Sel(long[] p, long[] q, long b)
        {
            long c = ~(b - 1);
            for (int i = 0; i < 16; i++)
            {
                long t = c & (p[i] ^ q[i]);
                p[i] ^= t;
                q[i] ^= t;
            }
        }

        private static void Pack(byte[] o, long[] n)
        {
            var m = new long[16];
            var t = (long[])n.Clone();
            Carry(t);
            Carry(t);
            Carry(t);
            for (int j = 0; j < 2; j++)
            {
                m[0] = t[0] - 0xffed;
                for (int i = 1; i < 15; i++)
                {
                    m[i] = t[i] - 0xffff - ((m[i - 1] >> 16) & 1);
                    m[i - 1] &= 0xffff;
                }
                m[15] = t[15] - 0x7fff - ((m[14] >> 16) & 1);
                long b = (m[15] >> 16) & 1;
                m[14] &= 0xffff;
                Sel(t, m, 1 - b);
            }
            for (int i = 0; i < 16; i++)
            {
                o[2 * i] = (byte)(t[i] & 0xff);
                o[2 * i + 1] = (byte)((t[i] >> 8) & 0xff);
            }
        }

        private static void Unpack(long[] o, byte[] n)
        {
            for (int i = 0; i < 16; i++) o[i] = n[2 * i] + ((long)n[2 * i + 1] << 8);
            o[15] &= 0x7fff;
        }

        private static void Add(long[] o, long[] a, long[] b)
        {
            for (int i = 0; i < 16; i++) o[i] = a[i] + b[i];
        }

        private static void Sub(long[] o, long[] a, long[] b)
        {
            for (int i = 0; i < 16; i++) o[i] = a[i] - b[i];
        }

        private static void Mul(long[] o, long[] a, long[] b)
        {
            var t = new long[31];
            for (int i = 0; i < 16; i++)
                for (int j = 0; j < 16; j++) t[i + j] += a[i] * b[j];
            for (int i = 0; i < 15; i++) t[i] += 38 * t[i + 16];
            for (int i = 0; i < 16; i++) o[i] = t[i];
            Carry(o);
            Carry(o);
        }

        private static void Inv(long[] o, long[] i)
        {
            var c = (long[])i.Clone();
            for (int a = 253; a >= 0; a--)
            {
                Mul(c, c, c);
                if (a != 2 && a != 4) Mul(c, c, i);
            }
            for (int a = 0; a < 16; a++) o[a] = c[a];
        }
    }
}
