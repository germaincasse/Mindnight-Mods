using Mindnight;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Poignee de redimensionnement : glisser pour agrandir le chat, double-clic pour revenir a la taille d'origine.</summary>
    public class QolChatResizer : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        private Vector2 grabOffset;

        public void OnPointerEnter(PointerEventData e) => CursorUtil.SetCursorHighlight();

        public void OnPointerExit(PointerEventData e) => CursorUtil.SetCursorNormal();

        public void OnBeginDrag(PointerEventData e)
        {
            if (ChatResize.Chat == null || !ChatResize.MouseInParent(e, out var mouse)) return;
            var corner = (Vector2)ChatResize.Chat.localPosition + ChatResize.Chat.sizeDelta;
            grabOffset = corner - mouse;
        }

        public void OnDrag(PointerEventData e)
        {
            if (ChatResize.Chat == null || !ChatResize.MouseInParent(e, out var mouse)) return;
            ChatResize.SetSize(mouse + grabOffset - (Vector2)ChatResize.Chat.localPosition);
        }

        public void OnEndDrag(PointerEventData e) => ChatResize.SaveSize();

        public void OnPointerClick(PointerEventData e)
        {
            if (e.clickCount == 2) ChatResize.ResetSize();
        }
    }

    /// <summary>Garde la poignee collee au coin haut droit du chat, et cachee quand le chat l'est.</summary>
    public class QolChatHandleFollower : MonoBehaviour
    {
        private void LateUpdate() => ChatResize.Follow();
    }

    /// <summary>
    /// Chat en jeu redimensionnable ; la taille d'origine est la taille minimale, et il ne depasse pas une grande partie
    /// de l'ecran. La poignee est sur son propre canvas, devant toute l'interface du jeu (sinon elle peut se retrouver
    /// derriere un panneau et ne plus etre attrapable), mais derriere l'overlay du mod (panneau de parametres, notes).
    /// La taille choisie ne dure que le temps de la session : au lancement du jeu, le chat reprend sa taille d'origine.
    /// </summary>
    internal static class ChatResize
    {
        // Taille maximale, en part de l'ecran.
        private const float MaxWidthRatio = 0.7f;
        private const float MaxHeightRatio = 0.75f;
        // Juste sous l'overlay du mod (32000).
        private const int HandleSortingOrder = 31000;

        public static RectTransform Chat;
        public static Vector2 MinSize;
        private static Canvas handleCanvas;
        private static RectTransform handle;
        private static Vector2 sessionSize; // zero : taille d'origine
        private static readonly Vector3[] corners = new Vector3[4];

        private static readonly string[] IconRows =
        {
            "....ggggg",
            ".......gg",
            "......g.g",
            ".....g..g",
            "g...g...g",
            "g..g.....",
            "g.g......",
            "gg.......",
            "ggggg....",
        };

        /// <summary>Dessin de la poignee.</summary>
        public static Sprite Icon() => PixelArt.Build("icon_resize", IconRows,
            new System.Collections.Generic.Dictionary<char, Color32> { ['g'] = new Color32(170, 170, 170, 255) });

        public static void Attach(PlayManager pm)
        {
            Detach();
            Chat = (RectTransform)pm.ui.ChatControl.transform;
            MinSize = Chat.sizeDelta;

            // Canvas racine de la scene de jeu (detruit avec elle), calque Default comme l'overlay du mod.
            var go = new GameObject("QolChatHandleCanvas");
            go.layer = 0;
            handleCanvas = go.AddComponent<Canvas>();
            handleCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            handleCanvas.sortingOrder = HandleSortingOrder;
            // Meme mise a l'echelle que le canvas du chat : la poignee garde sa taille d'avant.
            var scaler = go.AddComponent<CanvasScaler>();
            var gameScaler = Chat.GetComponentInParent<Canvas>()?.rootCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = gameScaler != null ? gameScaler.uiScaleMode : CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = gameScaler != null ? gameScaler.referenceResolution : new Vector2(1920, 1080);
            scaler.screenMatchMode = gameScaler != null ? gameScaler.screenMatchMode : CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = gameScaler != null ? gameScaler.matchWidthOrHeight : 1f;
            if (gameScaler != null) scaler.scaleFactor = gameScaler.scaleFactor;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<QolChatHandleFollower>();

            var bg = UIKit.Image(go.transform, "QolChatResize", Theme.GameSprite("whitepixel"), Theme.TabIdle, true);
            handle = bg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(1f, 0f), Vector2.zero, new Vector2(24f, 24f));
            var icon = UIKit.Image(handle, "Icon", Icon(), Color.white);
            icon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 18f));
            bg.gameObject.AddComponent<QolChatResizer>();
            UIKit.Tooltip(bg.gameObject, "Drag to resize the chat. Double-click to reset.");

            Refresh();
            Follow();
        }

        public static void Detach()
        {
            if (handleCanvas != null) Object.Destroy(handleCanvas.gameObject);
            handleCanvas = null;
            handle = null;
            Chat = null;
        }

        public static void Refresh()
        {
            if (Chat == null) return;
            SetSize(Settings.ChatResize.Value ? sessionSize : MinSize);
            Follow();
        }

        /// <summary>Taille d'origine (bouton du panneau de parametres, double-clic sur la poignee).</summary>
        public static void ResetSize()
        {
            sessionSize = Vector2.zero;
            if (Chat != null) SetSize(MinSize);
        }

        /// <summary>Place la poignee au coin haut droit du chat, a l'ecran.</summary>
        public static void Follow()
        {
            if (handle == null) return;
            if (Chat == null)
            {
                Detach();
                return;
            }
            bool show = Settings.ChatResize.Value && Chat.gameObject.activeInHierarchy;
            if (handle.gameObject.activeSelf != show) handle.gameObject.SetActive(show);
            if (!show) return;
            Chat.GetWorldCorners(corners);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(ChatCamera(), corners[2]);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)handleCanvas.transform, screen, null, out var local))
                handle.anchoredPosition = local + new Vector2(0f, 3f);
        }

        public static void SetSize(Vector2 size)
        {
            if (Chat == null) return;
            var parent = Chat.parent as RectTransform;
            Vector2 max = new Vector2(10000f, 10000f);
            if (parent != null)
            {
                var r = parent.rect;
                // Une grande partie de l'ecran au plus, et jamais au-dela du bord (marge pour la poignee).
                max.x = Mathf.Min(r.width * MaxWidthRatio, r.xMax - Chat.localPosition.x - 30f);
                max.y = Mathf.Min(r.height * MaxHeightRatio, r.yMax - Chat.localPosition.y - 40f);
            }
            size.x = Mathf.Clamp(size.x, MinSize.x, Mathf.Max(MinSize.x, max.x));
            size.y = Mathf.Clamp(size.y, MinSize.y, Mathf.Max(MinSize.y, max.y));
            if (Chat.sizeDelta != size)
            {
                Chat.sizeDelta = size;
                ChatFeature.ScrollToBottomPublic();
            }
        }

        public static void SaveSize()
        {
            if (Chat != null) sessionSize = Chat.sizeDelta;
        }

        public static bool MouseInParent(PointerEventData e, out Vector2 local)
        {
            local = Vector2.zero;
            var parent = Chat != null ? Chat.parent as RectTransform : null;
            return parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, ChatCamera(), out local);
        }

        /// <summary>Commande de test "chatinfo".</summary>
        public static void LogInfo()
        {
            var parent = Chat != null ? Chat.parent as RectTransform : null;
            var root = Chat != null ? Chat.GetComponentInParent<Canvas>()?.rootCanvas : null;
            Plugin.Log.LogInfo($"Chat: size {Chat?.sizeDelta} min {MinSize} session {sessionSize} pos {Chat?.localPosition} parent {parent?.rect} " +
                $"canvas {root?.renderMode} order {root?.sortingOrder} | handle active {handle?.gameObject.activeInHierarchy} at {handle?.anchoredPosition} " +
                $"canvas {(handleCanvas != null ? ((RectTransform)handleCanvas.transform).rect.ToString() : "none")}");
            foreach (var c in Object.FindObjectsOfType<Canvas>())
                if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                    Plugin.Log.LogInfo($"  overlay canvas {c.name} order {c.sortingOrder} active {c.isActiveAndEnabled}");
        }

        /// <summary>Camera du canvas du chat (null si le jeu l'affiche en overlay).</summary>
        private static Camera ChatCamera()
        {
            var c = Chat != null ? Chat.GetComponentInParent<Canvas>() : null;
            if (c == null) return null;
            c = c.rootCanvas;
            return c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
        }
    }
}
