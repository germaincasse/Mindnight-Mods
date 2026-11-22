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
    }

    /// <summary>Pastilles de suspicion qu'on pose sur un joueur.</summary>
    internal static class Tags
    {
        private static readonly TagInfo[] infos =
        {
            new TagInfo { Label = "CLEAR", Color = Theme.Hex("#5A5A5A") },
            new TagInfo { Label = "TRUST", Color = Theme.Hex("#1DA61D") },
            new TagInfo { Label = "UNSURE", Color = Theme.Hex("#D9A514") },
            new TagInfo { Label = "SUSPECT", Color = Theme.Hex("#F15A29") },
            new TagInfo { Label = "HACKER", Color = Theme.Hex("#ED1C25") },
        };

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

        public static void Attach(PlayManager pm)
        {
            badges.Clear();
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
                }
            }
            Refresh();
        }

        public static void Detach() => badges.Clear();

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
            if (!show) return;
            img.sprite = PixelArt.TagBadge(tag);
            float w = g.txtUsername.GetPreferredValues(g.txtUsername.text).x;
            w = Mathf.Min(w, g.txtUsername.rectTransform.rect.width);
            img.rectTransform.anchoredPosition = new Vector2(-w / 2f - 14f, 1f);
        }
    }
}
