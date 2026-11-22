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
            if (!show && ModsPanel.IsOpen) ModsPanel.Close(); // le panneau des mods est reserve au menu principal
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

        /// <summary>Un clic sur les lignes des mods ouvre le panneau des mods (activer / desactiver au prochain lancement).</summary>
        private static void MakeClickable(RectTransform stack)
        {
            if (stack.GetComponent<Button>() != null) return;
            var img = stack.gameObject.GetComponent<Image>() ?? stack.gameObject.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = true;
            var btn = stack.gameObject.AddComponent<Button>();
            var cb = btn.colors;
            cb.normalColor = new Color(1, 1, 1, 0f);
            cb.highlightedColor = new Color(1, 1, 1, 0.08f);
            cb.pressedColor = new Color(1, 1, 1, 0.14f);
            cb.selectedColor = new Color(1, 1, 1, 0f);
            cb.colorMultiplier = 1f;
            btn.colors = cb;
            btn.onClick.AddListener(ModsPanel.Toggle);
            UIKit.Tooltip(stack.gameObject, "Click to turn mods on or off.");
        }

        private static void Build()
        {
            var stack = Stack();
            MakeClickable(stack);
            line = UIKit.Rect("QualityOfLife", stack);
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

            var txt = UIKit.Text(line, "Text", $"{ModInfo.Name} v{ModInfo.Version}  <color=#6A6A6A>loaded</color>", 20, Theme.Hex("#B4B4B4"), TextAnchor.MiddleLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = txt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(2, -2);
        }
    }
}
