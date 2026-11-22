using Mindnight;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MoreGamemodes
{
    /// <summary>
    /// Infobulle immediate, avec l'apparence de celles du jeu : affichee des que la souris entre (meme si elle bouge,
    /// le jeu attend sinon une seconde d'immobilite) et au premier plan, devant les listes deroulantes (qui ont leur
    /// propre ordre d'affichage).
    /// </summary>
    internal class HoverTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Text;
        private TooltipTrigger key; // sert d'identifiant aupres du systeme d'infobulles du jeu (desactive)

        public void OnPointerEnter(PointerEventData eventData)
        {
            var sys = TooltipSystem.Instance;
            if (sys == null || string.IsNullOrEmpty(Text)) return;
            if (key == null)
            {
                // le TooltipTrigger du jeu veut une image ou un texte sur son objet : on le pose sur le premier enfant qui en a
                var host = GetComponent<UnityEngine.UI.Graphic>() ?? GetComponentInChildren<UnityEngine.UI.Graphic>();
                key = (host != null ? host.gameObject : gameObject).AddComponent<TooltipTrigger>();
                key.enabled = false;
            }
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            sys.ShowTooltip(key, canvas.rootCanvas, Text);
            var tip = sys.activeTooltip;
            if (tip == null) return;
            var c = tip.GetComponent<Canvas>() ?? tip.gameObject.AddComponent<Canvas>();
            c.overrideSorting = true;
            c.sortingOrder = 32000; // la liste deroulante est a 30000
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        private void Hide()
        {
            if (key != null && TooltipSystem.Instance != null) TooltipSystem.Instance.HideTooltip(key);
        }
    }
}
