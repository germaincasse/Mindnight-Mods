using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Clientbound;
using Mindnight.Packets.Serverbound;
using Mindnight.UI.Screens;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Page REDEEM de la boutique : lien vers le guide Steam des codes connus, et un bouton qui essaie tous les codes que ce
    /// guide donne encore pour valides, un par un : on attend la reponse du serveur a chaque code, puis une pause, pour ne
    /// pas declencher de limite. Une pastille sur l'onglet REDEEM invite a y aller, jusqu'au premier essai.
    /// </summary>
    internal static class RedeemCodes
    {
        public const string GuideUrl = "https://steamcommunity.com/sharedfiles/filedetails/?id=2938646783";

        /// <summary>
        /// Codes du guide marques valides et non signales morts dans ses commentaires (verifie le 2026-11-27). A mettre a
        /// jour avec le guide : code, puis ce qu'il donne d'apres le guide.
        /// </summary>
        private static readonly string[][] Known =
        {
            new[] { "11453734c3", "100,000 credits + cactus emoji" },
            new[] { "57be5da0cf", "1,000 credits + fart gesture" },
            new[] { "897d0c7069", "Santa skin" },
            new[] { "c7d3c4389a", "Elf skin" },
            new[] { "fcf1dcbe07", "Xmas tree skin" },
            new[] { "cf1d22bc29", "December 2025 code" },
            new[] { "db26df83b2", "20,000 credits (limited uses)" },
            new[] { "3562cf0b7e", "1,000 credits" },
            new[] { "e6dd57c4ca", "10,000 credits" },
            new[] { "7ec8cdc1e3", "25,000 credits" },
            new[] { "102539300e", "420 credits" },
            new[] { "1000h4ack$", "500 credits" },
        };

        private const float Timeout = 15f, Pause = 2.5f;

        private static ConfigEntry<bool> tried;
        private static GameObject badge;
        private static RedeemScreen screen;
        private static Button tryButton;
        private static Text progress;
        private static bool running;
        private static int answer; // 0 : en attente, 1 : reussi, 2 : refuse
        private static string answerText;

        public static void Bind(ConfigFile cfg) =>
            tried = cfg.Bind("Redeem", "KnownCodesTried", false, "The \"try the known codes\" button of the REDEEM page was used once (hides its notification).");

        // ------------------------------------------------------------------ pastille sur l'onglet REDEEM

        /// <summary>Menu principal : pastille "!" sur le bouton REDEEM de la boutique, tant que le bouton d'essai n'a pas servi.</summary>
        public static void OnMainMenu()
        {
            if (tried == null || tried.Value) return;
            var market = Resources.FindObjectsOfTypeAll<MarketScreen>().FirstOrDefault(m => m != null && m.gameObject.scene.IsValid());
            var tab = market != null ? market.transform.Find("Buttons/RedeemButton") as RectTransform : null;
            if (tab == null || tab.Find("QolRedeemBadge") != null) return;
            var dot = UIKit.Image(tab, "QolRedeemBadge", PixelArt.Circle(), Theme.Hex("#FFA41C"));
            dot.rectTransform.Place(new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-12f, -6f), new Vector2(24f, 24f));
            var t = UIKit.Text(dot.transform, "Text", "!", 20, Theme.White, TextAnchor.MiddleCenter);
            t.rectTransform.Stretch();
            badge = dot.gameObject;
        }

        // ------------------------------------------------------------------ page REDEEM

        public static void OnRedeemShown(RedeemScreen s)
        {
            screen = s;
            var tabRoot = (RectTransform)s.transform;
            if (tabRoot.Find("QolKnownCodes") != null) return;
            var box = UIKit.Rect("QolKnownCodes", tabRoot).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -86f), new Vector2(594f, 250f));

            var title = UIKit.Text(box, "Title", "Known redeem codes", 30, Theme.White, TextAnchor.MiddleCenter);
            title.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(594f, 34f));
            var link = UIKit.FlatButton(box, "Guide", "<color=#00A6F6>Steam guide: every known code (by Plimpton)</color>", 20, new Color(0f, 0f, 0f, 0.35f), Theme.White, () => Application.OpenURL(GuideUrl));
            ((RectTransform)link.transform).Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(470f, 32f));
            UIKit.Tooltip(link.gameObject, "Opens " + GuideUrl);

            tryButton = UIKit.GameButton(box, "TryCodes", "Try the known codes", 24, () => s.StartCoroutine(TryAll()));
            ((RectTransform)tryButton.transform).Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(320f, 46f));
            UIKit.Tooltip(tryButton.gameObject, "Tries the " + Known.Length + " codes the guide lists as still working, one by one, waiting for the server's answer each time. Codes you already used are just skipped by the server.");

            progress = UIKit.Text(box, "Progress", "", 18, Theme.TextGray, TextAnchor.UpperCenter);
            progress.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(594f, 110f));
            progress.verticalOverflow = VerticalWrapMode.Overflow;
        }

        /// <summary>Essaie chaque code, en attendant la reponse du serveur et une pause avant le suivant.</summary>
        private static IEnumerator TryAll()
        {
            if (running || NetworkManager.Instance == null) yield break;
            running = true;
            tryButton.interactable = false;
            if (!tried.Value)
            {
                tried.Value = true;
                if (badge != null) Object.Destroy(badge);
            }
            int ok = 0, used = 0, bad = 0;
            var lines = new List<string>();
            for (int i = 0; i < Known.Length; i++)
            {
                if (screen == null || !screen.isActiveAndEnabled) break; // page quittee : on arrete
                string code = Known[i][0];
                progress.text = $"Trying {i + 1}/{Known.Length}: {code}...\n" + string.Join("\n", lines.Skip(Mathf.Max(0, lines.Count - 3)).ToArray());
                answer = 0;
                NetworkManager.Instance.Send(new ClaimRedeemPacket { RedeemCode = code });
                float t0 = Time.unscaledTime;
                while (answer == 0 && Time.unscaledTime - t0 < Timeout) yield return null;
                if (answer == 0)
                {
                    lines.Add($"{code}: no answer from the server, stopped.");
                    break;
                }
                if (answer == 1) ok++;
                else if (answerText == "already used") used++;
                else bad++;
                lines.Add($"{code}: " + (answer == 1 ? "<color=#1DA61D>" + answerText + "</color>" : answerText));
                if (i < Known.Length - 1) yield return new WaitForSecondsRealtime(Pause);
            }
            Plugin.Log.LogInfo($"Redeem codes: {ok} redeemed, {used} already used, {bad} refused.");
            if (progress != null)
                progress.text = $"<color=#FFFFFF>Done: {ok} new, {used} already used, {bad} not working.</color>\n"
                    + string.Join("\n", lines.Where(l => l.Contains("color=")).Take(4).ToArray());
            if (tryButton != null) tryButton.interactable = true;
            running = false;
        }

        /// <summary>Reponse du serveur a un code (celle du jeu s'affiche aussi dans sa ligne d'etat).</summary>
        public static void OnClaimed(RedeemClaimedPacket p)
        {
            if (!running) return;
            var parts = new List<string>();
            if (p.ItemId != -1)
            {
                var item = AccountControl.Instance?.GetAllItems()?.FirstOrDefault(i => i.DatabaseAttributes.ItemId == p.ItemId);
                parts.Add(item != null ? item.DisplayName : "an item");
            }
            if (p.Credits > 0) parts.Add(p.Credits + " credits");
            answerText = "redeemed " + (parts.Count > 0 ? string.Join(" + ", parts.ToArray()) : "");
            answer = 1;
        }

        public static void OnFailed(RedeemClaimFailedPacket p)
        {
            if (!running) return;
            answerText = p.Reason == RedeemClaimFailReason.AlreadyClaimed ? "already used"
                : p.Reason == RedeemClaimFailReason.InvalideCode ? "invalid code"
                : p.Reason == RedeemClaimFailReason.Canceled ? "code canceled" : "failed to claim";
            answer = 2;
        }
    }

    [HarmonyPatch(typeof(RedeemScreen), "OnEnable")]
    internal static class Patch_RedeemShown
    {
        private static void Postfix(RedeemScreen __instance) => Features.Safe("redeem page", () => RedeemCodes.OnRedeemShown(__instance), once: true);
    }

    [HarmonyPatch(typeof(RedeemScreen), "OnClaimed")]
    internal static class Patch_RedeemClaimed
    {
        private static void Postfix(RedeemClaimedPacket packet) => Features.Safe("redeem claimed", () => RedeemCodes.OnClaimed(packet));
    }

    [HarmonyPatch(typeof(RedeemScreen), "OnFailedToClaim")]
    internal static class Patch_RedeemFailed
    {
        private static void Postfix(RedeemClaimFailedPacket packet) => Features.Safe("redeem failed", () => RedeemCodes.OnFailed(packet));
    }
}
