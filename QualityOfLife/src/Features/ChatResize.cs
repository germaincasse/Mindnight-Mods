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
            if (e.clickCount == 2)
            {
                ChatResize.SetSize(ChatResize.MinSize);
                ChatResize.SaveSize();
            }
        }
    }

    /// <summary>Chat en jeu redimensionnable ; la taille d'origine est la taille minimale.</summary>
    internal static class ChatResize
    {
        public static RectTransform Chat;
        public static Vector2 MinSize;
        private static RectTransform handle;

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

        public static void Attach(PlayManager pm)
        {
            Chat = (RectTransform)pm.ui.ChatControl.transform;
            MinSize = Chat.sizeDelta;

            var bg = UIKit.Image(Chat, "QolChatResize", Theme.GameSprite("whitepixel"), Theme.TabIdle, true);
            handle = bg.rectTransform.Place(new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 3f), new Vector2(24f, 24f));
            var pal = new System.Collections.Generic.Dictionary<char, Color32> { ['g'] = new Color32(170, 170, 170, 255) };
            var icon = UIKit.Image(handle, "Icon", PixelArt.Build("icon_resize", IconRows, pal), Color.white);
            icon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 18f));
            bg.gameObject.AddComponent<QolChatResizer>();
            UIKit.Tooltip(bg.gameObject, "Drag to resize the chat. Double-click to reset.");

            Refresh();
        }

        public static void Detach()
        {
            Chat = null;
            handle = null;
        }

        public static void Refresh()
        {
            if (Chat == null) return;
            bool on = Settings.ChatResize.Value;
            if (handle != null) handle.gameObject.SetActive(on);
            SetSize(on ? new Vector2(Settings.ChatWidth.Value, Settings.ChatHeight.Value) : MinSize);
        }

        public static void SetSize(Vector2 size)
        {
            if (Chat == null) return;
            var parent = Chat.parent as RectTransform;
            Vector2 max = new Vector2(10000f, 10000f);
            if (parent != null)
            {
                // Ne pas depasser le bord de l'ecran (marge pour la poignee).
                max.x = parent.rect.xMax - Chat.localPosition.x - 30f;
                max.y = parent.rect.yMax - Chat.localPosition.y - 40f;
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
            if (Chat == null) return;
            Settings.ChatWidth.Value = Chat.sizeDelta.x;
            Settings.ChatHeight.Value = Chat.sizeDelta.y;
        }

        public static bool MouseInParent(PointerEventData e, out Vector2 local)
        {
            local = Vector2.zero;
            var parent = Chat != null ? Chat.parent as RectTransform : null;
            return parent != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out local);
        }
    }
}
