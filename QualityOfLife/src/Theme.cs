using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Ressources visuelles du jeu (police pixel MUNRO, sprites de boutons) recuperees a l'execution,
    /// plus la palette utilisee par le mod. Tout est retrouve par nom, avec repli si absent.
    /// </summary>
    internal static class Theme
    {
        public static readonly Color White = Hex("#FFFFFF");
        public static readonly Color TextDark = Hex("#323232");
        public static readonly Color TextGray = Hex("#8A8A8A");
        public static readonly Color TextDim = Hex("#5E5E5E");
        public static readonly Color PanelBg = Hex("#262626F0");
        public static readonly Color TabActive = Hex("#4C4C4CD9");
        public static readonly Color TabIdle = Hex("#1A1A1A");
        public static readonly Color InputBg = Hex("#1A1A1AE6");
        public static readonly Color Agent = Hex("#1DA61D");
        public static readonly Color Hacker = Hex("#ED1C25");
        public static readonly Color Blocker = Hex("#000000A1");

        private static Font font;
        private static TMP_FontAsset tmpFont;
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> missing = new HashSet<string>();

        public static Font Font
        {
            get
            {
                if (font == null)
                {
                    font = FindByName<Font>("MUNRO");
                    if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
                return font;
            }
        }

        public static TMP_FontAsset TmpFont
        {
            get
            {
                if (tmpFont == null)
                {
                    tmpFont = FindByName<TMP_FontAsset>("MUNRO SDF");
                    if (tmpFont == null) tmpFont = TMP_Settings.defaultFontAsset;
                }
                return tmpFont;
            }
        }

        /// <summary>Sprite du jeu par nom (null si introuvable dans les assets charges).</summary>
        public static Sprite GameSprite(string name)
        {
            if (sprites.TryGetValue(name, out var s) && s != null) return s;
            if (missing.Contains(name)) return null;
            sprites.Clear();
            foreach (var sp in Resources.FindObjectsOfTypeAll<Sprite>())
            {
                if (sp != null && !sprites.ContainsKey(sp.name)) sprites[sp.name] = sp;
            }
            if (sprites.TryGetValue(name, out s)) return s;
            missing.Add(name);
            return null;
        }

        private static UnityEngine.UI.Button buttonTemplate;

        /// <summary>
        /// Un bouton clair standard du jeu (sprite "button_normal", teinte blanche, survol "button_hover"),
        /// pris dans la scene chargee : sert de modele de style a nos boutons.
        /// </summary>
        public static UnityEngine.UI.Button ButtonTemplate()
        {
            if (buttonTemplate != null) return buttonTemplate;
            foreach (var b in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>())
            {
                if (b == null || !b.gameObject.scene.IsValid()) continue;
                var img = b.targetGraphic as UnityEngine.UI.Image;
                if (img == null || img.sprite == null || img.sprite.name != "button_normal") continue;
                if (img.color != Color.white || b.spriteState.highlightedSprite == null) continue;
                if (b.spriteState.highlightedSprite.name != "button_hover") continue;
                buttonTemplate = b;
                Plugin.Log.LogInfo("Button style template: " + b.name);
                break;
            }
            return buttonTemplate;
        }

        /// <summary>A appeler au changement de scene : les sprites d'une scene peuvent etre decharges.</summary>
        public static void ResetCache()
        {
            missing.Clear();
            sprites.Clear();
            buttonTemplate = null;
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        public static string ToHex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        private static T FindByName<T>(string name) where T : Object
        {
            foreach (var o in Resources.FindObjectsOfTypeAll<T>())
            {
                if (o != null && o.name == name) return o;
            }
            return null;
        }
    }
}
