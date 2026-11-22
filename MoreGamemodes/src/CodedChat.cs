using System.Text.RegularExpressions;
using HarmonyLib;
using Mindnight;
using Mindnight.UI.Chat;
using TMPro;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// Messages codes "[ALPHAS] XXXXXXXXXXXXXXXX" / "[PAYLOAD] ...". Une fois le mode bien initialise, ils ne servent
    /// plus a rien : on retire ceux du chat, et ceux qui arrivent encore ne s'affichent plus (ni ligne ni bulle). Si la
    /// distribution echoue, on les laisse (utile pour comprendre et relancer).
    /// </summary>
    internal static class CodedChat
    {
        private static readonly Regex coded = new Regex(@"\[(ALPHAS|PAYLOAD)\]\s+[0-9A-Z]{16}\s*$");
        private static readonly Regex tags = new Regex("<[^>]*>");
        private static readonly AccessTools.FieldRef<ChatLog, RectTransform> ContentRef = AccessTools.FieldRefAccess<ChatLog, RectTransform>("ChatContent");
        private static float next;
        private static int cleanedFor; // PlayManager deja nettoye (identifiant Unity), pour ne pas tout reparcourir

        public static bool IsCoded(string message) => message != null && coded.IsMatch(message.Trim());

        private static bool Ready(string message)
        {
            var m = coded.Match(message.Trim());
            if (!m.Success) return false;
            return m.Groups[1].Value == "ALPHAS" ? AlphasGame.Ready : PayloadGame.Ready;
        }

        /// <summary>Message code arrive apres l'initialisation du mode : on ne l'affiche pas (il a deja ete lu par le mod).</summary>
        public static bool ShouldHide(string message) => IsCoded(message) && Ready(message);

        /// <summary>Retire du chat les messages codes du mode qui vient d'etre initialise.</summary>
        public static void Tick()
        {
            var pm = PlayManager.Instance;
            if (pm == null || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.5f;
            bool alphas = AlphasGame.Ready, payload = PayloadGame.Ready;
            if (!alphas && !payload) { cleanedFor = 0; return; }
            var log = pm.ui?.ChatControl?.chatLog;
            if (log == null) return;
            var content = ContentRef(log);
            if (content == null) return;
            int removed = 0;
            for (int i = content.childCount - 1; i >= 0; i--)
            {
                var child = content.GetChild(i);
                var tmp = child.GetComponent<TextMeshProUGUI>();
                if (tmp == null) continue;
                string plain = tags.Replace(tmp.text ?? "", "").Trim();
                var m = coded.Match(plain);
                if (!m.Success) continue;
                if ((m.Groups[1].Value == "ALPHAS" && !alphas) || (m.Groups[1].Value == "PAYLOAD" && !payload)) continue;
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
                removed++;
            }
            if (removed > 0 && cleanedFor != pm.GetInstanceID())
            {
                cleanedFor = pm.GetInstanceID();
                Plugin.Log.LogInfo($"More Gamemodes: mode ready, {removed} coded chat message(s) removed.");
            }
        }
    }
}
