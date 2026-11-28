using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Ecran de fin de partie (XP, credits) : le bouton CONTINUE, qui ramene au menu, est la tout de suite au lieu
    /// d'attendre la fin de l'animation. Le fondu que le jeu lance a la fin est alors ignore (il ferait clignoter le bouton).
    /// </summary>
    internal static class FastContinue
    {
        private static readonly HashSet<Button> shown = new HashSet<Button>();

        public static void OnDisplayResults(MatchRewardScreen screen)
        {
            if (screen != null && Plugin.Instance != null) Plugin.Instance.StartCoroutine(Show(screen));
        }

        private static IEnumerator Show(MatchRewardScreen screen)
        {
            yield return null; // apres le debut de l'animation, qui cache tout
            if (screen == null) yield break;
            var button = Traverse.Create(screen).Field("btnContinue").GetValue<Button>();
            if (button == null) yield break;
            shown.RemoveWhere(b => b == null);
            shown.Add(button);
            button.interactable = true;
            var cg = button.GetComponent<CanvasGroup>() ?? button.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f;
            cg.interactable = true;
            cg.blocksRaycasts = true;
        }

        /// <summary>Le fondu d'apparition du jeu sur un bouton deja affiche.</summary>
        public static bool SkipFade(Component comp, bool toActive) => toActive && comp is Button b && shown.Contains(b);
    }

    [HarmonyPatch(typeof(MatchRewardScreen), nameof(MatchRewardScreen.DisplayResults))]
    internal static class Patch_FastContinue
    {
        private static void Postfix(MatchRewardScreen __instance) => Features.Safe("fast continue", () => FastContinue.OnDisplayResults(__instance));
    }

    [HarmonyPatch(typeof(UIAnim), nameof(UIAnim.FadeTo), typeof(Component), typeof(bool), typeof(float), typeof(bool), typeof(Action), typeof(bool))]
    internal static class Patch_FastContinueFade
    {
        private static bool Prefix(Component comp, bool toActive)
        {
            bool skip = false;
            Features.Safe("fast continue fade", () => skip = FastContinue.SkipFade(comp, toActive));
            return !skip;
        }
    }
}
