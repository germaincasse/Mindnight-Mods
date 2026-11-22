using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Canvas superpose persistant (panneau de parametres, fenetre de notes, toasts).</summary>
    internal static class Overlay
    {
        private static Canvas canvas;

        public static RectTransform Root
        {
            get
            {
                if (canvas == null) Create();
                return (RectTransform)canvas.transform;
            }
        }

        private static void Create()
        {
            var go = new GameObject("QolOverlay");
            Object.DontDestroyOnLoad(go);
            // Calque Default (pas UI) : GenericDialogFactory du jeu ne doit jamais choisir notre canvas.
            go.layer = 0;
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            go.AddComponent<GraphicRaycaster>();
        }

        /// <summary>Convertit une position monde d'un element d'un autre canvas en position locale de l'overlay.</summary>
        public static Vector2 FromWorld(Transform t)
        {
            var c = t.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (c != null)
            {
                c = c.rootCanvas;
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) cam = c.worldCamera;
            }
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, t.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Root, screen, null, out var local);
            return local;
        }
    }

    /// <summary>Message temporaire en bas de l'ecran.</summary>
    internal static class Toast
    {
        private static Text text;
        private static float hideAt;

        public static void Show(string message, float seconds = 5f)
        {
            if (text == null)
            {
                var bg = UIKit.Image(Overlay.Root, "QolToast", PixelArt.PanelFrame(), Color.white);
                bg.rectTransform.Place(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 120), new Vector2(900, 48));
                text = UIKit.Text(bg.transform, "Text", "", 24, Theme.White, TextAnchor.MiddleCenter);
                text.rectTransform.Stretch(12, 4, 12, 4);
            }
            text.text = message;
            text.transform.parent.gameObject.SetActive(true);
            text.transform.parent.SetAsLastSibling();
            hideAt = Time.unscaledTime + seconds;
        }

        public static void Tick()
        {
            if (text != null && text.transform.parent.gameObject.activeSelf && Time.unscaledTime > hideAt)
                text.transform.parent.gameObject.SetActive(false);
        }
    }
}
