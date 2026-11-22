using HarmonyLib;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Ecran de chargement d'une partie : un conseil du mod sous le conseil du jeu ("Tip: ...").</summary>
    [HarmonyPatch(typeof(LoadingManager), "Start")]
    internal static class LoadingTip
    {
        private static void Postfix(LoadingManager __instance) => Features.Safe("loading tip", () => Add(__instance));

        private static void Add(LoadingManager lm)
        {
            if (lm.sceneToLoadNext != Scenes.PLAY || lm.tipText == null) return;
            var tip = lm.tipText;
            var go = Object.Instantiate(tip.gameObject, tip.transform.parent, false);
            go.name = "QolTip";
            var t = go.GetComponent<Text>();
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = "<color=#3DD13D>" + ModInfo.Name + ":</color> right-click a player to take notes, tag them and see the nodes they went on.";
            var rt = (RectTransform)go.transform;
            var trt = tip.rectTransform;
            rt.anchoredPosition = trt.anchoredPosition - new Vector2(0f, trt.rect.height + 14f);
        }
    }
}
