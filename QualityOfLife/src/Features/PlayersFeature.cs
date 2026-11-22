using System.Collections.Generic;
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
    /// Pastilles de suspicion qu'on pose sur un joueur. Les numeros sont ceux enregistres dans les parties
    /// sauvegardees (on ajoute a la fin) ; Order donne l'ordre d'affichage, du plus sur agent au plus sur hacker.
    /// </summary>
    internal static class Tags
    {
        private static readonly TagInfo[] infos =
        {
            new TagInfo { Label = "CLEAR", Color = Theme.Hex("#5A5A5A") },
            new TagInfo { Label = "TRUST", Color = Theme.Hex("#1DA61D"), Hint = "You trust this player." },
            new TagInfo { Label = "UNSURE", Color = Theme.Hex("#D9A514"), Hint = "You are not sure about this player." },
            new TagInfo { Label = "SUSPECT", Color = Theme.Hex("#F15A29"), Hint = "This player looks suspicious." },
            new TagInfo { Label = "HACKER", Color = Theme.Hex("#ED1C25"), Hint = "You are sure this player is a hacker." },
            new TagInfo { Label = "AGENT", Color = Theme.Hex("#3DD13D"), Hint = "You are sure this player is an agent." },
            new TagInfo { Label = "LIKE", Color = Theme.Hex("#E0569B"), Hint = "You like this player: a feeling, not a proof." },
        };

        /// <summary>Ordre des boutons : AGENT, TRUST, LIKE, puis UNSURE, SUSPECT, HACKER.</summary>
        public static readonly int[] Order = { 5, 1, 6, 2, 3, 4 };

        public static int Count => infos.Length;

        public static TagInfo Get(int tag) => infos[Mathf.Clamp(tag, 0, infos.Length - 1)];
    }

    /// <summary>Clic droit sur un joueur : ouvre sa fenetre de notes.</summary>
    public class QolGuyClick : MonoBehaviour, IPointerClickHandler
    {
        public Guy Guy;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right && Guy != null)
                NotesPopup.Toggle(Guy);
        }
    }

    /// <summary>Numero devant le pseudo, badge de tag et clic droit sur les joueurs.</summary>
    internal static class PlayersFeature
    {
        private static readonly Dictionary<int, Image> badges = new Dictionary<int, Image>();
        private static readonly Dictionary<int, Image> alignBadges = new Dictionary<int, Image>();

        public static void Attach(PlayManager pm)
        {
            badges.Clear();
            alignBadges.Clear();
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
                    var img = UIKit.Image(g.txtUsername.transform, "QolTag", null, Color.white);
                    img.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18));
                    img.gameObject.SetActive(false);
                    badges[g.Slot] = img;
                    var al = UIKit.Image(g.txtUsername.transform, "QolAlign", null, Color.white);
                    al.preserveAspect = true;
                    al.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18));
                    al.gameObject.SetActive(false);
                    alignBadges[g.Slot] = al;
                }
            }
            Refresh();
        }

        public static void Detach()
        {
            badges.Clear();
            alignBadges.Clear();
        }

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

        public static void UpdateBadge(Guy g)
        {
            if (g == null || !badges.TryGetValue(g.Slot, out var img) || img == null) return;
            var p = Game.Player(g.Slot);
            int tag = p != null ? p.Tag : 0;
            bool show = Settings.PlayerTags.Value && tag > 0;
            if (img.gameObject.activeSelf != show) img.gameObject.SetActive(show);
            float w = g.txtUsername.GetPreferredValues(g.txtUsername.text).x;
            w = Mathf.Min(w, g.txtUsername.rectTransform.rect.width);
            if (show)
            {
                img.sprite = PixelArt.TagBadge(tag);
                img.rectTransform.anchoredPosition = new Vector2(-w / 2f - 14f, 1f);
            }

            // tag Alpha / Beta (partie Alphas), a gauche du tag de suspicion
            if (!alignBadges.TryGetValue(g.Slot, out var al) || al == null) return;
            int align = p != null ? p.Align : 0;
            bool showAlign = Settings.PlayerTags.Value && align > 0 && MoreGamemodesLink.IsAlphasGame;
            if (al.gameObject.activeSelf != showAlign) al.gameObject.SetActive(showAlign);
            if (!showAlign) return;
            al.sprite = AlignArt.Badge(align == AlignArt.Alpha);
            al.rectTransform.anchoredPosition = new Vector2(-w / 2f - 14f - (show ? 21f : 0f), 1f);
        }
    }
}
