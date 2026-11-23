using HarmonyLib;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Ecran de chargement d'une partie : un conseil du mod, au-dessus de celui du jeu.</summary>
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
            t.fontSize = 22;
            // Juste au-dessus du conseil du jeu (rien au-dessus ; en dessous, l'animation de chargement)
            var corners = new Vector3[4];
            tip.rectTransform.GetWorldCorners(corners);
            float top = ((RectTransform)root).InverseTransformPoint(corners[1]).y;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(1600f, 30f);
            rt.anchoredPosition = new Vector2(0f, top + 16f);
            go.transform.SetAsLastSibling();
            if (DebugCapture) { DebugCapture = false; VoteHistoryDump.DumpTransform(root); Plugin.Instance.StartCoroutine(Shot()); }
        }

        public static bool DebugCapture;

        private static System.Collections.IEnumerator Shot()
        {
            yield return new WaitForSecondsRealtime(0.15f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Plugin.DataDir, "screenshots", "loading.png"));
        }
    }
}
