using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Serverbound;
using Mindnight.PlayStates;
using Mindnight.UI.Screens;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Colonne "Mod Options" a gauche des options du lobby custom, au-dessus du chat : le bouton QoL Rules (PASSING,
    /// passes autorisees ou non, est mis de cote : ShowPassing). Les elements sont copies de ceux du jeu (titre et liste
    /// de HAMMER), dans le meme style.
    /// Seul l'hote peut changer les options : chez les autres joueurs, tout est en lecture seule.
    /// </summary>
    internal static class LobbyColumn
    {
        private const float ItemHeight = 80f;

        /// <summary>Option PASSING retiree pour l'instant (le code reste, desactive).</summary>
        private const bool ShowPassing = false;
        public static bool PassingEnabled => ShowPassing;

        private static RectTransform column;
        private static Dropdown passing;

        /// <summary>Cree la colonne (une fois par menu) ; rend la place du bouton QoL Rules, null si les modeles manquent.</summary>
        public static RectTransform Build(CustomGameScreen screen)
        {
            var options = screen.transform.Find("GameOptions") as RectTransform;
            var hammer = screen.transform.Find("GameOptions/Items/Hammer") as RectTransform;
            var title = screen.transform.Find("GameOptions/Title")?.GetComponent<Text>();
            if (options == null || hammer == null)
            {
                Plugin.Log.LogWarning("Lobby options not found, no Mod Options column.");
                return null;
            }

            // meme largeur et meme hauteur que les options du jeu, a leur gauche
            float width = options.sizeDelta.x, top = options.anchoredPosition.y + options.sizeDelta.y / 2f;
            column = UIKit.Rect("QolModOptions", screen.transform)
                .Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(options.anchoredPosition.x - width - 44f, top), new Vector2(width, 2f * ItemHeight + 20f));
            if (title != null)
            {
                var t = Object.Instantiate(title.gameObject, column, false).GetComponent<Text>();
                t.text = "Mod Options";
            }

            var rules = Item(hammer, "QoL Rules", 0);
            var drop = rules.GetComponentInChildren<Dropdown>(true);
            var slot = UIKit.Rect("Button", rules);
            if (drop != null)
            {
                var d = (RectTransform)drop.transform;
                slot.anchorMin = d.anchorMin;
                slot.anchorMax = d.anchorMax;
                slot.pivot = d.pivot;
                slot.anchoredPosition = d.anchoredPosition;
                slot.sizeDelta = new Vector2(d.sizeDelta.x, d.sizeDelta.y + 6f);
                Object.Destroy(drop.gameObject);
            }

            if (!ShowPassing) return slot;
            var pass = Item(hammer, "Passing", 1);
            passing = pass.GetComponentInChildren<Dropdown>(true);
            if (passing != null)
            {
                passing.onValueChanged = new Dropdown.DropdownEvent();
                passing.onValueChanged.AddListener(v => TimeLimit.SetNoPassing(v == 0)); // 0 Disabled, 1 Enabled (comme HAMMER)
                UIKit.Tooltip(passing.gameObject, "Can the proposer pass their turn? Disabled: players who have the mod can't pass (the server still passes for a player whose time runs out). Only the host can change it.");
            }
            return slot;
        }

        /// <summary>Un element copie de HAMMER (titre + liste), a la ligne voulue de la colonne.</summary>
        private static RectTransform Item(RectTransform model, string name, int index)
        {
            var go = Object.Instantiate(model.gameObject, column, false);
            go.name = "Qol" + name.Replace(" ", "");
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -16f - index * ItemHeight);
            var label = go.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.text = name.ToUpperInvariant();
            return rt;
        }

        /// <summary>Etat affiche : la valeur du lobby, et rien de modifiable hors de l'hote.</summary>
        public static void Refresh()
        {
            if (passing == null) return;
            passing.SetValueWithoutNotify(TimeLimit.LobbyNoPassing ? 0 : 1);
            passing.RefreshShownValue();
            passing.interactable = TimeLimit.IsHost;
        }
    }

    /// <summary>
    /// Option PASSING du lobby : quand l'hote l'a desactivee, le bouton Pass reste visible mais barre d'une croix (comme
    /// les boutons hack / secure interdits du mode Alphas), F1 ne fait plus rien, et une passe n'est jamais envoyee.
    /// </summary>
    internal static class Passing
    {
        public static bool Disabled => Game.Active && Game.S.NoPassing;

        /// <summary>Vrai pour une passe a bloquer (envoi d'une proposition vide avec Pass).</summary>
        public static bool Blocks(object packet)
        {
            if (!(packet is UpdateSelectPacket p) || !p.Pass || !Disabled) return false;
            Toast.Show("Passing is disabled in this lobby: propose a team.", 5f);
            return true;
        }

        /// <summary>Debut d'une phase de proposition : bouton Pass barre (ou remis normal si les passes sont permises).</summary>
        public static void OnSelectPhase(PlayManager pm)
        {
            var b = pm?.ui?.selectionPanel?.btnPass;
            if (b == null) return;
            bool off = Disabled;
            var fill = b.GetComponent<ButtonOptionalFill>(); // maintien de F1
            if (fill != null) fill.enabled = !off;
            b.interactable = !off;
            var cross = b.transform.Find("QolNoPass");
            if (cross == null)
            {
                if (!off) return;
                var img = UIKit.Image(b.transform, "QolNoPass", Cross(), Color.white, true);
                img.rectTransform.Stretch(4f, 2f, 4f, 2f);
                UIKit.Tooltip(img.gameObject, "Passing is disabled in this lobby: propose a team.");
                cross = img.transform;
            }
            if (cross.gameObject.activeSelf != off) cross.gameObject.SetActive(off);
        }

        private static Sprite cross;

        /// <summary>Croix noire a lisere gris de la largeur du bouton, comme celle des boutons interdits du mode Alphas.</summary>
        private static Sprite Cross()
        {
            if (cross != null) return cross;
            const int w = 69, h = 20;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // distance verticale aux deux diagonales du rectangle
                    float y1 = x * (h - 1) / (float)(w - 1), y2 = (h - 1) - y1;
                    float d = Mathf.Min(Mathf.Abs(y - y1), Mathf.Abs(y - y2));
                    px[y * w + x] = d <= 1.6f ? new Color32(0, 0, 0, 255) : d <= 2.6f ? new Color32(0x5A, 0x5A, 0x5A, 255) : new Color32(0, 0, 0, 0);
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            cross = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            cross.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return cross;
        }
    }

    [HarmonyPatch(typeof(SelectPhase), "OnSelectPhaseStart")]
    internal static class Patch_PassingSelect
    {
        private static void Postfix() => Features.Safe("passing", () => Passing.OnSelectPhase(PlayManager.Instance));
    }
}
