using System.Collections.Generic;
using UnityEngine;

namespace Payload
{
    /// <summary>
    /// Icone du role Payload, dans le style des icones de role du jeu (28x28) : carre vert des agents,
    /// fleche "livraison" et "PAY / LOAD" en vert clair sur une bande, comme "ADMIN" sur l'icone de l'Admin.
    /// </summary>
    internal static class Icons
    {
        private static Sprite payload;

        // 3x5, comme les lettres de l'icone ADMIN du jeu
        private static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
        {
            ['P'] = new[] { "fff", "f.f", "fff", "f..", "f.." },
            ['A'] = new[] { "fff", "f.f", "fff", "f.f", "f.f" },
            ['Y'] = new[] { "f.f", "f.f", ".f.", ".f.", ".f." },
            ['L'] = new[] { "f..", "f..", "f..", "f..", "fff" },
            ['O'] = new[] { "fff", "f.f", "f.f", "f.f", "fff" },
            ['D'] = new[] { "ff.", "f.f", "f.f", "f.f", "ff." },
        };

        private static readonly string[] Arrow = { "..f..", "..f..", "f.f.f", ".fff.", "..f.." };

        // couleurs relevees sur les icones du jeu (ntf_logo_blank, ntf_admin_logo_text)
        private static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
        {
            ['a'] = new Color32(0x6D, 0xF7, 0x6D, 0x00),
            ['b'] = new Color32(0x6D, 0xF7, 0x6D, 0xFF),
            ['c'] = new Color32(0x6D, 0xF7, 0x6D, 0x91),
            ['d'] = new Color32(0x6D, 0xF7, 0x6D, 0x80),
            ['e'] = new Color32(0x6B, 0xF7, 0x6B, 0x80),
            ['f'] = new Color32(0xDE, 0xFF, 0xB5, 0xFF),
        };

        public static Sprite Payload()
        {
            if (payload != null) return payload;
            const int n = 28;
            var grid = new char[n, n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    char c = 'a';
                    if (y == 2 || y == 25) c = x >= 3 && x <= 24 ? 'b' : 'a';
                    else if (y == 3 || y == 24) c = x == 2 || x == 25 ? 'b' : x >= 3 && x <= 24 ? 'c' : 'a';
                    else if (y >= 4 && y <= 23) c = x == 2 || x == 25 ? 'b' : x == 3 || x == 24 ? 'c' : x >= 4 && x <= 23 ? 'd' : 'a';
                    grid[y, x] = c;
                }
            for (int y = 11; y <= 23; y++)
                for (int x = 4; x <= 23; x++) grid[y, x] = 'e';

            Stamp(grid, Arrow, 12, 5);
            Word(grid, "PAY", 9, 12);
            Word(grid, "LOAD", 7, 18);

            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
                name = "payload_logo",
            };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[(n - 1 - y) * n + x] = Palette[grid[y, x]]; // la texture a son origine en bas
            tex.SetPixels32(px);
            tex.Apply(false, false);
            payload = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            payload.name = "payload_logo";
            payload.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return payload;
        }

        private static void Word(char[,] grid, string word, int x, int y)
        {
            foreach (char ch in word)
            {
                Stamp(grid, Font[ch], x, y);
                x += 4;
            }
        }

        private static void Stamp(char[,] grid, string[] glyph, int x, int y)
        {
            for (int gy = 0; gy < glyph.Length; gy++)
                for (int gx = 0; gx < glyph[gy].Length; gx++)
                    if (glyph[gy][gx] == 'f') grid[y + gy, x + gx] = 'f';
        }
    }
}
