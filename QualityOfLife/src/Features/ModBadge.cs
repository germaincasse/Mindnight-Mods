using Mindnight;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Ligne "QualityOfLife vX loaded" en bas de l'ecran, a droite du compteur de joueurs, hors partie.
    /// Convention pour les futurs mods : un conteneur partage "MindnightModBadges" ou chaque mod empile sa ligne.
    /// </summary>
    internal static class ModBadge
    {
        public const string StackName = "MindnightModBadges";

        private static RectTransform line;

        public static void Tick()
        {
            bool show = PlayManager.Instance == null && !Sandbox.Active;
            if (line == null)
            {
                if (!show) return;
                Build();
            }
            if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
        }

        /// <summary>Conteneur commun (cree par le premier mod qui en a besoin), qui grandit vers le haut.</summary>
        private static RectTransform Stack()
        {
            var existing = GameObject.Find(StackName);
            if (existing != null) return (RectTransform)existing.transform;
            var stack = UIKit.Rect(StackName, Overlay.Root)
                .Place(new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(205f, 6f), new Vector2(560f, 30f));
            var vl = stack.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 2;
            vl.childAlignment = TextAnchor.LowerLeft;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = false;
            vl.childForceExpandHeight = false;
            var fit = stack.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            return stack;
        }

        private static void Build()
        {
            line = UIKit.Rect("QualityOfLife", Stack());
            var hl = line.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var dot = UIKit.Image(line, "Dot", PixelArt.Pip(Theme.Hex("#3DD13D")), Color.white);
            var le = dot.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 14;
            le.preferredHeight = 14;

            var txt = UIKit.Text(line, "Text", $"{ModInfo.Name} v{ModInfo.Version}  <color=#6A6A6A>loaded ({Settings.PanelKey.Value}: settings)</color>", 20, Theme.Hex("#B4B4B4"), TextAnchor.MiddleLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(2, -2);
        }
    }
}
