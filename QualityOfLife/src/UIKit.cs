using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>Petites fabriques uGUI, stylees avec la police et les sprites du jeu.</summary>
    internal static class UIKit
    {
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            if (parent != null) rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, bool raycast = false)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
            return img;
        }

        public static Text Text(Transform parent, string name, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Theme.Font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        public static TextMeshProUGUI Tmp(Transform parent, string name, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Theme.TmpFont;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.richText = true;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>Bouton au style du jeu (button_normal / hover / click), texte sombre.</summary>
        public static Button GameButton(Transform parent, string name, string label, int fontSize, Action onClick)
        {
            // Style copie d'un vrai bouton du jeu (plusieurs sprites "button_normal" existent, de couleurs differentes).
            var template = Theme.ButtonTemplate();
            var tImg = template != null ? template.targetGraphic as Image : null;
            var sprite = tImg != null ? tImg.sprite : PixelArt.Frame(Theme.Hex("#C8C8C8"), Theme.Hex("#F0F0F0"), Theme.Hex("#7A7A7A"));
            var img = Image(parent, name, sprite, Color.white, true);
            img.type = UnityEngine.UI.Image.Type.Sliced;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            // Teinte au survol plutot qu'echange de sprite : les sprites "button_hover" / "button_click" du jeu
            // n'ont pas de bordures de decoupe et se deforment sur nos boutons plus petits.
            btn.transition = Selectable.Transition.ColorTint;
            var tint = ColorBlock.defaultColorBlock;
            tint.normalColor = Color.white;
            tint.highlightedColor = new Color(0.78f, 0.95f, 1f, 1f);
            tint.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1f);
            tint.selectedColor = Color.white;
            tint.colorMultiplier = 1f;
            tint.fadeDuration = 0.06f;
            btn.colors = tint;
            var txt = Text(img.transform, "Text", label, fontSize, Theme.TextDark, TextAnchor.MiddleCenter);
            txt.rectTransform.Stretch();
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            return btn;
        }

        /// <summary>Bouton plat facon onglet du chat (fond uni + texte MUNRO).</summary>
        public static Button FlatButton(Transform parent, string name, string label, int fontSize, Color bg, Color fg, Action onClick)
        {
            var img = Image(parent, name, Theme.GameSprite("whitepixel"), bg, true);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.colorMultiplier = 1.5f;
            btn.colors = cb;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (label != null)
            {
                var txt = Text(img.transform, "Text", label, fontSize, fg, TextAnchor.MiddleCenter);
                txt.rectTransform.Stretch();
            }
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }

        /// <summary>Champ de saisie (InputField legacy + MUNRO), multi-ligne si demande.</summary>
        /// <summary>Change la taille du texte d'un champ (texte tape et texte d'aide).</summary>
        public static void SetFontSize(QolInputField field, int size)
        {
            if (field == null) return;
            if (field.textComponent != null && field.textComponent.fontSize != size) field.textComponent.fontSize = size;
            if (field.placeholder is Text ph && ph.fontSize != size) ph.fontSize = size;
        }

        public static QolInputField Input(Transform parent, string name, string placeholder, int fontSize, bool multiline)
        {
            var bg = Image(parent, name, PixelArt.InputFrame(), Color.white, true);

            var area = Rect("TextArea", bg.transform).Stretch(8, 6, 8, 6);
            area.gameObject.AddComponent<RectMask2D>();

            var text = Text(area, "Text", "", fontSize, Theme.White, multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft);
            text.rectTransform.Stretch();
            text.supportRichText = false;
            text.verticalOverflow = multiline ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            text.horizontalOverflow = multiline ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;

            var ph = Text(area, "Placeholder", placeholder, fontSize, Theme.TextDim, multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft);
            ph.rectTransform.Stretch();
            ph.fontStyle = FontStyle.Italic;

            var field = bg.gameObject.AddComponent<QolInputField>();
            field.textComponent = text;
            field.placeholder = ph;
            field.targetGraphic = bg;
            field.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            field.caretColor = Theme.White;
            field.customCaretColor = true;
            field.caretWidth = 2;
            field.selectionColor = new Color(0.3f, 0.55f, 0.9f, 0.5f);
            field.characterLimit = 4000;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
            field.colors = cb;
            return field;
        }

        /// <summary>Slider facon reglages du jeu : rail clair (sprite "slider-bg"), remplissage et poignee sombres.</summary>
        public static Slider Slider(Transform parent, string name, float min, float max, float value, bool whole, Action<float> onChange)
        {
            var root = Rect(name, parent);
            // zone invisible sur toute la largeur : un clic n'importe ou sur le slider place la valeur a cet endroit
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            var rail = Theme.GameSprite("slider-bg");
            var bg = Image(root, "Background", rail, rail != null ? Color.white : Theme.Hex("#BDBDBD"));
            bg.rectTransform.anchorMin = new Vector2(0f, 0.25f);
            bg.rectTransform.anchorMax = new Vector2(1f, 0.75f);
            bg.rectTransform.offsetMin = Vector2.zero;
            bg.rectTransform.offsetMax = Vector2.zero;
            if (rail != null) bg.type = UnityEngine.UI.Image.Type.Sliced;

            var fillArea = Rect("Fill Area", root);
            fillArea.anchorMin = new Vector2(0f, 0.25f);
            fillArea.anchorMax = new Vector2(1f, 0.75f);
            fillArea.offsetMin = new Vector2(3f, 3f);
            fillArea.offsetMax = new Vector2(-3f, -3f);
            var fill = Image(fillArea, "Fill", Theme.GameSprite("whitepixel"), Theme.Hex("#3DD13D"));
            fill.rectTransform.sizeDelta = Vector2.zero;

            var handleArea = Rect("Handle Slide Area", root).Stretch(7, 0, 7, 0);
            var handle = Image(handleArea, "Handle", Theme.GameSprite("whitepixel"), Theme.Hex("#323232"), true);
            handle.rectTransform.sizeDelta = new Vector2(14f, 0f);

            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.wholeNumbers = whole;
            s.value = value;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            var cb = ColorBlock.defaultColorBlock;
            cb.highlightedColor = new Color(1.4f, 1.4f, 1.4f, 1f);
            cb.colorMultiplier = 1.5f;
            s.colors = cb;
            if (onChange != null) s.onValueChanged.AddListener(v => onChange(v));
            return s;
        }

        public static void Tooltip(GameObject go, string text)
        {
            if (go.GetComponent<Graphic>() == null) return;
            var tt = go.GetComponent<TooltipTrigger>();
            if (tt == null) tt = go.AddComponent<TooltipTrigger>();
            tt.tooltipString = text;
        }
    }

    /// <summary>
    /// Arrete les clics sur un cadre : sans lui, un clic dans le cadre (hors bouton) remonte jusqu'au fond assombri,
    /// qui ferme la fenetre quand on clique a cote.
    /// </summary>
    public class QolClickSink : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public void OnPointerDown(PointerEventData e) { }
        public void OnPointerUp(PointerEventData e) { }
        public void OnPointerClick(PointerEventData e) { }
    }

    /// <summary>Deplace une fenetre en la glissant a la souris (clic gauche).</summary>
    public class QolDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Target;
        public Action OnBegin;
        public Action OnEnd;
        public Action OnMove; // apres chaque deplacement (pour garder la fenetre a l'ecran)
        public static bool Dragging;

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || Target == null) return;
            Dragging = true;
            OnBegin?.Invoke();
        }

        public void OnDrag(PointerEventData e)
        {
            if (!Dragging || e.button != PointerEventData.InputButton.Left || Target == null) return;
            var canvas = Target.GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            Target.anchoredPosition += e.delta / scale;
            OnMove?.Invoke();
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!Dragging || e.button != PointerEventData.InputButton.Left) return;
            Dragging = false;
            OnEnd?.Invoke();
        }

        private void OnDisable() => Dragging = false;
    }

    /// <summary>
    /// InputField du mod. Echap valide la saisie au lieu de l'annuler (l'InputField de base
    /// restaurerait le texte d'avant), et sert de marqueur pour bloquer les raccourcis du jeu.
    /// </summary>
    public class QolInputField : InputField
    {
        /// <summary>Champ court (un nombre) : tout est selectionne au clic, on tape par-dessus.</summary>
        public bool SelectAllOnFocus;

        private bool wasFocused;

        // Unity selectionne tout le texte a la prise de focus : taper ecraserait la note. On place le curseur a la fin.
        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (isFocused && !wasFocused && !SelectAllOnFocus) MoveTextEnd(false);
            wasFocused = isFocused;
        }

        public override void OnUpdateSelected(BaseEventData eventData)
        {
            if (isFocused && UnityEngine.Input.GetKeyDown(KeyCode.Escape))
            {
                InputGuard.ConsumeEscape();
                DeactivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                eventData.Use();
                return;
            }
            base.OnUpdateSelected(eventData);
        }
    }
}

namespace QualityOfLife
{
    /// <summary>
    /// Infobulles pres du bord de l'ecran (ex. lignes des mods en bas du menu) : le jeu les ouvre sous le curseur, elles
    /// sortaient de l'ecran. En bas, elles s'ouvrent au-dessus ; a droite, a gauche du curseur.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(TooltipSystem), nameof(TooltipSystem.ShowTooltip))]
    internal static class Patch_TooltipEdges
    {
        private static void Prefix(ref bool showOnLeftSide, ref bool showOnTop)
        {
            var m = UnityEngine.Input.mousePosition;
            if (m.y < UnityEngine.Screen.height * 0.3f) showOnTop = true;
            if (m.x > UnityEngine.Screen.width * 0.75f) showOnLeftSide = true;
        }
    }
}
