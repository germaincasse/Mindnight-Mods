using System.Collections.Generic;
using System.Linq;
using Mindnight;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    internal struct TagInfo
    {
        public string Label;
        public Color Color;
        public string Hint;
    }

    /// <summary>
    /// Opinion sur un joueur (une seule a la fois), du rouge au vert en passant par le jaune. Les numeros sont ceux
    /// enregistres dans les parties sauvegardees (on ajoute a la fin) ; Order donne l'ordre d'affichage.
    /// </summary>
    internal static class Tags
    {
        private static readonly TagInfo[] infos =
        {
            new TagInfo { Label = "", Color = Theme.Hex("#5A5A5A"), Hint = "" }, // 0 : aucune
            new TagInfo { Label = "TRUST", Color = Theme.Hex("#62BE2C"), Hint = "You trust this player." },
            new TagInfo { Label = "UNSURE", Color = Theme.Hex("#F0BE1A"), Hint = "You are not sure about this player." },
            new TagInfo { Label = "SUSPECT", Color = Theme.Hex("#F0681C"), Hint = "This player looks suspicious." },
            new TagInfo { Label = "HACKER", Color = Theme.Hex("#E0211F"), Hint = "You are sure this player is a hacker." },
            new TagInfo { Label = "AGENT", Color = Theme.Hex("#1C9C34"), Hint = "You are sure this player is an agent." },
            new TagInfo { Label = "LIKE", Color = Theme.Hex("#B4CE24"), Hint = "You like this player: a feeling, not a proof." },
            new TagInfo { Label = "A BIT SUS", Color = Theme.Hex("#F2941B"), Hint = "This player looks slightly suspicious." },
        };

        /// <summary>Ordre des boutons : du plus hacker (rouge) au plus agent (vert).</summary>
        public static readonly int[] Order = { Hacker, 3, 7, 2, 6, 1, Agent };

        public const int Hacker = 4, Agent = 5;

        public static int Count => infos.Length;

        public static TagInfo Get(int tag) => infos[Mathf.Clamp(tag, 0, infos.Length - 1)];
    }

    /// <summary>
    /// Traits d'un joueur (autant qu'on veut, en plus de l'opinion). L'ordre fixe le bit de chaque trait dans les
    /// parties sauvegardees : on ajoute a la fin.
    /// </summary>
    internal static class Traits
    {
        public static readonly TagInfo[] All =
        {
            new TagInfo { Label = "CHAOTIC", Hint = "Plays in a chaotic way, hard to read." },
            new TagInfo { Label = "SILENT", Hint = "Barely talks." },
            new TagInfo { Label = "CHATTY", Hint = "Talks a lot." },
            new TagInfo { Label = "LEADER", Hint = "Leads the discussion." },
            new TagInfo { Label = "FOLLOWER", Hint = "Follows what the others say." },
            new TagInfo { Label = "SMART", Hint = "Good reads, finds the truth." },
            new TagInfo { Label = "ROOKIE", Hint = "New to the game." },
            new TagInfo { Label = "EMOTIONAL", Hint = "Plays with their emotions." },
            new TagInfo { Label = "STUBBORN", Hint = "Never changes their mind." },
            new TagInfo { Label = "TROLL", Hint = "Not here to play seriously." },
        };

        public static bool Has(PlayerData p, int trait) => p != null && (p.Traits & (1 << trait)) != 0;

        /// <summary>Opinion et traits en texte ("TRUST, SILENT"), vide si aucun.</summary>
        public static string Describe(PlayerData p)
        {
            var parts = new List<string>();
            if (p.Tag > 0) parts.Add(Tags.Get(p.Tag).Label);
            for (int i = 0; i < All.Length; i++) if (Has(p, i)) parts.Add(All[i].Label);
            return string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>Clic droit sur un joueur (ou sur une de ses icones) : ouvre sa fenetre de notes.</summary>
    public class QolGuyClick : MonoBehaviour, IPointerClickHandler
    {
        public Guy Guy;
        /// <summary>Icone posee devant le joueur : le clic gauche reste une selection du joueur.</summary>
        public bool ForwardSelect;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (Guy == null) return;
            if (eventData.button == PointerEventData.InputButton.Right) NotesPopup.Toggle(Guy);
            else if (ForwardSelect && eventData.button == PointerEventData.InputButton.Left
                && Guy.selectButton != null && Guy.selectButton.IsActive() && Guy.selectButton.interactable)
                Guy.selectButton.onClick.Invoke();
        }
    }

    /// <summary>
    /// Numero devant le pseudo, clic droit sur les joueurs, et sous leur pseudo la rangee de leurs icones : opinion,
    /// traits, Alpha / Beta (partie Alphas) et feuille si on a pris des notes sur eux.
    /// </summary>
    internal static class PlayersFeature
    {
        private const float Gap = 4f;
        private const int PerLine = 5;
        // Du centre du pseudo au haut de la rangee
        private const float RowTop = -17f;

        private static readonly Dictionary<int, RectTransform> rows = new Dictionary<int, RectTransform>();

        private struct Icon
        {
            public Sprite Sprite;
            public string Tip;
        }

        public static void Attach(PlayManager pm)
        {
            rows.Clear();
            foreach (var g in pm.GuysList)
            {
                if (g.selectButton != null)
                {
                    var click = g.selectButton.gameObject.GetComponent<QolGuyClick>();
                    if (click == null) click = g.selectButton.gameObject.AddComponent<QolGuyClick>();
                    click.Guy = g;
                }
                if (g.txtUsername != null)
                {
                    var row = UIKit.Rect("QolBadges", g.txtUsername.transform);
                    row.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, RowTop), new Vector2(0f, TagArt.Size));
                    rows[g.Slot] = row;
                }
            }
            Refresh();
        }

        public static void Detach() => rows.Clear();

        public static void Refresh()
        {
            if (!Game.Active) return;
            foreach (var g in Game.PM.GuysList)
            {
                if (g.txtUsername == null) continue;
                g.txtUsername.text = Settings.PlayerNumbers.Value ? Game.RichLabel(g) : PlayerColors.GuyName(g);
                UpdateBadge(g);
            }
        }

        private static List<Icon> IconsOf(Guy g)
        {
            var list = new List<Icon>();
            var p = Game.Player(g.Slot);
            if (p == null) return list;
            if (Settings.PlayerTags.Value)
            {
                if (p.Tag > 0)
                {
                    var t = Tags.Get(p.Tag);
                    list.Add(new Icon { Sprite = TagArt.Opinion(p.Tag), Tip = t.Label + ": " + t.Hint });
                }
                if (p.Align > 0 && MoreGamemodesLink.IsAlphasGame)
                {
                    bool alpha = p.Align == AlignArt.Alpha;
                    list.Add(new Icon { Sprite = AlignArt.Badge(alpha), Tip = alpha ? "ALPHA: your guess." : "BETA: your guess." });
                }
                for (int i = 0; i < Traits.All.Length; i++)
                    if (Traits.Has(p, i)) list.Add(new Icon { Sprite = TagArt.Trait(i), Tip = Traits.All[i].Label + ": " + Traits.All[i].Hint });
            }
            if (Settings.PlayerNotes.Value && !string.IsNullOrEmpty(p.Notes?.Trim()))
                list.Add(new Icon { Sprite = TagArt.Notes(), Tip = "Your notes: " + Short(p.Notes) });
            return list;
        }

        private static string Short(string notes)
        {
            string s = notes.Trim().Replace('<', '(').Replace('>', ')');
            return s.Length > 220 ? s.Substring(0, 217) + "..." : s;
        }

        /// <summary>Refait la rangee d'icones d'un joueur (centree sous son pseudo, 5 par ligne).</summary>
        public static void UpdateBadge(Guy g)
        {
            if (g == null || !rows.TryGetValue(g.Slot, out var row) || row == null) return;
            var icons = IconsOf(g);
            while (row.childCount < icons.Count)
            {
                var img = UIKit.Image(row, "Icon", null, Color.white, true);
                img.preserveAspect = true;
                var click = img.gameObject.AddComponent<QolGuyClick>();
                click.Guy = g;
                click.ForwardSelect = true;
            }
            for (int i = 0; i < row.childCount; i++)
            {
                var child = (RectTransform)row.GetChild(i);
                bool show = i < icons.Count;
                if (child.gameObject.activeSelf != show) child.gameObject.SetActive(show);
                if (!show) continue;
                child.GetComponent<Image>().sprite = icons[i].Sprite;
                UIKit.Tooltip(child.gameObject, icons[i].Tip);
                int line = i / PerLine;
                int inLine = Mathf.Min(PerLine, icons.Count - line * PerLine);
                float x = (i % PerLine - (inLine - 1) / 2f) * (TagArt.Size + Gap);
                float y = -TagArt.Size / 2f - line * (TagArt.Size + Gap);
                child.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(TagArt.Size, TagArt.Size));
            }
        }
    }
}
