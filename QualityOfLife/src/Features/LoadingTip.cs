using HarmonyLib;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Ecran de chargement d'une partie : un conseil du mod tout en bas de l'ecran.</summary>
    [HarmonyPatch(typeof(LoadingManager), "Start")]
    internal static class LoadingTip
    {
        private static void Postfix(LoadingManager __instance) => Features.Safe("loading tip", () => Add(__instance));

        private static void Add(LoadingManager lm)
        {
            if (lm.sceneToLoadNext != Scenes.PLAY || lm.tipText == null) return;
            var tip = lm.tipText;
            var root = tip.canvas != null ? tip.canvas.rootCanvas.transform : tip.transform.parent;
            var go = Object.Instantiate(tip.gameObject, root, false);
            go.name = "QolTip";
            foreach (var fitter in go.GetComponents<ContentSizeFitter>()) Object.Destroy(fitter);
            var t = go.GetComponent<Text>();
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.alignment = TextAnchor.LowerCenter;
            t.text = "<color=#3DD13D>" + ModInfo.Name + ":</color> right-click a player to take notes, tag them and see the nodes they went on.";
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(1600f, Mathf.Max(30f, tip.rectTransform.rect.height));
            rt.anchoredPosition = new Vector2(0f, 34f);
            go.transform.SetAsLastSibling();
        }
    }
}
