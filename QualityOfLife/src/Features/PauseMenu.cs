using HarmonyLib;
using Mindnight;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Menu Echap en jeu remplace par le panneau du mod (option MOD PAUSE MENU). Le panneau reprend les 4 reglages
    /// de son du menu du jeu, et QUITTER LA PARTIE passe toujours par la confirmation du jeu (ExitPanel).
    /// </summary>
    internal static class PauseMenu
    {
        public static bool Replacing => Settings.ModPauseMenu.Value && PlayManager.Instance != null;

        public static void Open()
        {
            InputGuard.ConsumeEscape(); // la meme frame, Echap ne doit pas refermer le panneau aussitot
            var pm = PlayManager.Instance;
            if (pm != null)
            {
                var screen = pm.ui.settingsScreen;
                if (screen != null)
                {
                    if (screen.gameObject.activeSelf) screen.gameObject.SetActive(false);
                    if (screen.ExitScreen != null && screen.ExitScreen.gameObject.activeSelf) screen.ExitScreen.gameObject.SetActive(false);
                    if (screen.blockerPanel != null) screen.blockerPanel.gameObject.SetActive(false);
                }
            }
            SettingsPanel.Open();
        }

        /// <summary>Filet de securite : si le menu du jeu s'ouvre par un autre chemin, on le remplace.</summary>
        public static void Tick()
        {
            if (!Replacing) return;
            var screen = PlayManager.Instance.ui.settingsScreen;
            if (screen != null && screen.gameObject.activeSelf) Open();
        }
    }

    /// <summary>Echap en jeu (hors saisie du chat) : notre panneau au lieu du menu du jeu.</summary>
    [HarmonyPatch(typeof(PlayManager), "Update")]
    internal static class Patch_PauseMenuEscape
    {
        private static bool Prefix(PlayManager __instance)
        {
            if (!Settings.ModPauseMenu.Value || InputGuard.BlockGame(__instance) || !Input.GetButtonDown("Cancel")) return true;
            var chat = __instance.ui != null && __instance.ui.ChatControl != null ? __instance.ui.ChatControl.chatBox : null;
            if (chat == null || chat.IsInputActive) return true; // Echap ferme d'abord la saisie du chat, comme avant
            Features.Safe("pause menu", PauseMenu.Open);
            return false; // une seule frame sautee : celle de la touche Echap
        }
    }

    /// <summary>"Reprendre" dans la confirmation de sortie : retour a notre panneau plutot qu'au menu du jeu.</summary>
    [HarmonyPatch(typeof(ExitPanel), nameof(ExitPanel.ResumeGame))]
    internal static class Patch_ExitPanelResume
    {
        private static bool Prefix(ExitPanel __instance)
        {
            if (!PauseMenu.Replacing) return true;
            Features.Safe("exit resume", () =>
            {
                __instance.gameObject.SetActive(false);
                PauseMenu.Open();
            });
            return false;
        }
    }
}
