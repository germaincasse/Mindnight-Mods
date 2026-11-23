using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Illustration de la tuile OFFLINE TEST du menu PLAY, composee uniquement de sprites du jeu deja charges
    /// dans le menu (comme les tuiles Search Game et Custom Games) : une rangee de noeuds (securise, hacke, a venir)
    /// au-dessus d'une rangee de joueurs, des skins de robots autour du skin de base (toi contre les bots).
    /// </summary>
    internal static class OfflineArt
    {
        // les apercus de skins font 30 x 51 : affiches 4 fois plus grands, comme les decors des autres tuiles
        private const float SkinScale = 4f;
        private const float NodeSize = 44f;

        private static readonly string[] Nodes = { "node_secured", "node_compromised", "node_secured", "node_inactive", "node_inactive" };
        // gauche a droite ; les deux de droite sont retournes pour regarder vers le centre
        private static readonly string[] Players = { "skin_mr_robot", "skin_robopants", "skin_default", "skin_hacker_man", "skin_tvguy" };

        /// <summary>Construit la scene dans "images" (560 x 300, le bas est cache par le bandeau du titre). Faux si rien n'est trouve.</summary>
        public static bool Build(RectTransform images)
        {
            var sprites = Find(Nodes, Players);
            if (sprites.Count == 0) return false;

            // noeuds en haut, centres
            float x0 = -(Nodes.Length - 1) * (NodeSize + 10f) / 2f;
            for (int i = 0; i < Nodes.Length; i++)
                if (sprites.TryGetValue(Nodes[i], out var s))
                    Add(images, "Node" + i, s, new Vector2(x0 + i * (NodeSize + 10f), 120f), new Vector2(NodeSize, NodeSize), false);

            // joueurs en dessous, pieds juste au-dessus du bandeau
            for (int i = 0; i < Players.Length; i++)
            {
                if (!sprites.TryGetValue(Players[i], out var s)) continue;
                var size = new Vector2(s.rect.width, s.rect.height) * SkinScale;
                float bottom = -92f; // 150 - 242 : bas de la zone visible, en coordonnees de "images"
                Add(images, "Player" + i, s, new Vector2((i - 2) * 104f, bottom + size.y / 2f), size, i > 2);
            }
            return true;
        }

        private static Dictionary<string, Sprite> Find(params string[][] names)
        {
            var wanted = new HashSet<string>();
            foreach (var list in names) foreach (var n in list) wanted.Add(n);
            var res = new Dictionary<string, Sprite>();
            foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
                if (s != null && wanted.Contains(s.name) && !res.ContainsKey(s.name)) res[s.name] = s;
            foreach (var n in wanted)
                if (!res.ContainsKey(n)) Plugin.Log.LogWarning("Offline tile: game sprite not found: " + n);
            return res;
        }

        private static void Add(RectTransform parent, string name, Sprite sprite, Vector2 pos, Vector2 size, bool flip)
        {
            var img = UIKit.Image(parent, "QolArt_" + name, sprite, Color.white);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            if (flip) rt.localScale = new Vector3(-1f, 1f, 1f);
            img.raycastTarget = false;
        }
    }
}
