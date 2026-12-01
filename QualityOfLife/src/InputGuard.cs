using UnityEngine;
using UnityEngine.EventSystems;

namespace QualityOfLife
{
    /// <summary>
    /// Empeche les raccourcis du jeu de se declencher pendant qu'on tape dans un champ du mod
    /// (1-7 = gestes, Entree = chat, H/S = hack/secure pendant une mission...), et gere Echap
    /// pour fermer nos fenetres sans ouvrir le menu du jeu.
    /// </summary>
    internal static class InputGuard
    {
        private static int escConsumedFrame = -1;

        public static bool Typing
        {
            get
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var sel = es.currentSelectedGameObject;
                if (sel == null) return false;
                var f = sel.GetComponent<QolInputField>();
                return f != null && f.isFocused;
            }
        }

        private static bool EscapePressed => Input.GetKeyDown(KeyCode.Escape);

        private static bool AnyWindowOpen => SettingsPanel.IsOpen || NotesPopup.IsOpen || SandboxDialog.IsOpen || FavoritesPopup.IsOpen || TournamentPanel.IsOpen || MiniGame.IsOpen;

        /// <summary>Vrai si l'Update d'un script du jeu doit etre saute cette frame.</summary>
        public static bool BlockGame()
        {
            if (Typing) return true;
            if (MiniGame.IsOpen) return true; // le clavier sert au mini-jeu
            if (EscapePressed && (AnyWindowOpen || escConsumedFrame == Time.frameCount)) return true;
            return false;
        }

        public static void ConsumeEscape() => escConsumedFrame = Time.frameCount;

        /// <summary>Appele chaque frame par le plugin : Echap ferme d'abord nos fenetres.</summary>
        public static void HandleEscape()
        {
            if (!EscapePressed || escConsumedFrame == Time.frameCount || Typing) return;
            if (UpdateGuard.Blocked) return; // mods en retard : rien d'autre ne s'ouvre
            if (MiniGame.IsOpen)
            {
                ConsumeEscape();
                MiniGame.Close();
            }
            else if (TournamentPanel.IsOpen)
            {
                ConsumeEscape();
                TournamentPanel.Close();
            }
            else if (FavoritesPopup.IsOpen)
            {
                ConsumeEscape();
                FavoritesPopup.Close();
            }
            else if (ModsPanel.IsOpen)
            {
                ConsumeEscape();
                ModsPanel.Close();
            }
            else if (SandboxDialog.IsOpen)
            {
                ConsumeEscape();
                SandboxDialog.Close();
            }
            else if (SettingsPanel.IsOpen)
            {
                ConsumeEscape();
                SettingsPanel.Close();
            }
            else if (NotesPopup.IsOpen)
            {
                ConsumeEscape();
                NotesPopup.Close();
            }
        }
    }
}
