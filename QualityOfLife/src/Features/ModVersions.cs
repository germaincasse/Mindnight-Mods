using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>En partie : les versions des mods, en tout petit en bas a droite ("QoL 7.1 | MG 2.3").</summary>
    internal static class ModVersions
    {
        private static Text label;

        private static string Line()
        {
            string s = "QoL " + ModInfo.Version;
            if (Chainloader.PluginInfos.TryGetValue("plimpton.mindnight.moregamemodes", out var mg) && mg?.Metadata != null)
                s += " | MG " + mg.Metadata.Version;
            return s;
        }

        public static void Tick()
        {
            bool show = Game.Active;
            if (label == null)
            {
                if (!show) return;
                label = UIKit.Text(Overlay.Root, "QolModVersions", Line(), 17, Theme.White, TextAnchor.LowerRight);
                label.rectTransform.Place(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-6f, 4f), new Vector2(260f, 22f));
                label.raycastTarget = false;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.transform.SetAsFirstSibling(); // sous les fenetres du mod
            }
            if (label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
        }
    }
}
