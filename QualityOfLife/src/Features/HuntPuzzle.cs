using System;
using System.Collections.Generic;
using System.Linq;

namespace QualityOfLife
{
    /// <summary>
    /// Une enigme de HACKER HUNT (sans Unity : testable a part). Chaque noeud montre son equipe et son nombre de hacks.
    /// Un hacker peut securiser pour se cacher : un noeud a N hacks contient AU MOINS N hackers, un noeud vert n'apprend
    /// rien. Garanties :
    ///   - une seule solution (un seul ensemble de hackers compatible avec tous les noeuds) ;
    ///   - au moins un noeud rouge ou un hacker s'est cache (plus de hackers dans l'equipe que de hacks) ;
    ///   - au plus 2 noeuds verts (des leurres, ils ne servent pas a la solution).
    /// </summary>
    internal sealed class HuntPuzzle
    {
        public sealed class Node
        {
            public int[] Team;
            public int Hacks;
        }

        public sealed class Spec
        {
            public int Players, Hackers, SizeMin, SizeMax, MaxNodes;
            public double HackChance; // chance qu'un hacker hacke (sinon il securise pour se cacher)
            public bool Prune;        // on retire les noeuds rouges dont la solution n'a pas besoin
        }

        public const int MaxSecured = 2;

        public HashSet<int> Hackers;
        public List<Node> Nodes;

        /// <summary>
        /// Essaie jusqu'a trouver une enigme qui tient toutes les garanties. Null si le temps (ms) est depasse : il faut
        /// alors prendre un niveau plus simple. Sans limite (budgetMs &lt;= 0), cherche jusqu'a trouver.
        /// </summary>
        public static HuntPuzzle Create(Spec s, Random rng, double budgetMs)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (budgetMs <= 0 || sw.Elapsed.TotalMilliseconds < budgetMs)
            {
                var p = TryCreate(s, rng);
                if (p != null) return p;
            }
            return null;
        }

        private static HuntPuzzle TryCreate(Spec s, Random rng)
        {
            var hackers = new HashSet<int>(Enumerable.Range(0, s.Players).OrderBy(_ => rng.Next()).Take(s.Hackers));
            var reds = new List<Node>();
            var greens = new List<Node>();
            bool unique = false;
            int cap = s.MaxNodes * 3;
            var teams = new HashSet<int>(); // jamais deux noeuds avec la meme equipe
            for (int tries = 0; !unique && reds.Count + greens.Count < cap && tries < cap * 4; tries++)
            {
                var nd = RandomNode(s, hackers, rng);
                if (!teams.Add(Mask(nd))) continue;
                if (nd.Hacks == 0) { greens.Add(nd); continue; }
                reds.Add(nd);
                unique = Solutions(s, reds) == 1;
            }
            if (!unique) return null;

            if (s.Prune)
            {
                // les noeuds ou un hacker s'est cache sont essayes en dernier : on les garde plus volontiers
                var order = reds.Where(n => !Hidden(n, hackers)).OrderBy(_ => rng.Next())
                    .Concat(reds.Where(n => Hidden(n, hackers)).OrderBy(_ => rng.Next())).ToList();
                foreach (var nd in order)
                {
                    reds.Remove(nd);
                    if (Solutions(s, reds) != 1) reds.Add(nd);
                }
            }
            if (reds.Count < 2 || reds.Count > s.MaxNodes || !reds.Any(n => Hidden(n, hackers))) return null;

            int keep = Math.Min(greens.Count, rng.Next(0, MaxSecured + 1));
            var nodes = reds.Concat(greens.OrderBy(_ => rng.Next()).Take(keep)).OrderBy(_ => rng.Next()).ToList();
            return new HuntPuzzle { Hackers = hackers, Nodes = nodes };
        }

        /// <summary>Une equipe au hasard ; chaque hacker de l'equipe hacke selon le niveau, sinon il securise.</summary>
        private static Node RandomNode(Spec s, HashSet<int> hackers, Random rng)
        {
            int size = rng.Next(s.SizeMin, Math.Min(s.SizeMax, s.Players - 1) + 1);
            var team = Enumerable.Range(0, s.Players).OrderBy(_ => rng.Next()).Take(size).OrderBy(x => x).ToArray();
            int hacks = team.Count(p => hackers.Contains(p) && rng.NextDouble() < s.HackChance);
            return new Node { Team = team, Hacks = hacks };
        }

        /// <summary>Un hacker de l'equipe a securise : plus de hackers que de hacks.</summary>
        public static bool Hidden(Node n, HashSet<int> hackers) => n.Team.Count(hackers.Contains) > n.Hacks;

        public static bool Hidden(Node n, HuntPuzzle p) => Hidden(n, p.Hackers);

        /// <summary>Nombre d'ensembles de hackers compatibles avec les noeuds (arrete a 2).</summary>
        public static int Solutions(Spec s, List<Node> nodes)
        {
            int count = 0;
            var masks = nodes.Select(nd => nd.Team.Aggregate(0, (m, p) => m | (1 << p))).ToArray();
            for (int mask = 0; mask < 1 << s.Players; mask++)
            {
                if (Bits(mask) != s.Hackers) continue;
                bool ok = true;
                for (int i = 0; i < masks.Length && ok; i++) ok = Bits(mask & masks[i]) >= nodes[i].Hacks;
                if (ok && ++count > 1) return count;
            }
            return count;
        }

        private static int Mask(Node n) => n.Team.Aggregate(0, (m, p) => m | (1 << p));

        private static int Bits(int m)
        {
            int b = 0;
            for (; m != 0; m &= m - 1) b++;
            return b;
        }
    }
}
