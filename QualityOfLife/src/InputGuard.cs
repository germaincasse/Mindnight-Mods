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

        private static int gameTypingFrame = -10;

        /// <summary>On ecrit dans un champ du jeu (le chat) : celui-ci a le focus.</summary>
        private static bool GameFieldFocused
        {
            get
            {
                var es = EventSystem.current;
                var sel = es != null ? es.currentSelectedGameObject : null;
                if (sel == null) return false;
                var f = sel.GetComponent<UnityEngine.UI.InputField>();
                if (f != null) return f.isFocused && !(f is QolInputField);
                var t = sel.GetComponent<TMPro.TMP_InputField>();
                return t != null && t.isFocused;
            }
        }

        /// <summary>
        /// On ecrit dans un champ du jeu, ou on le faisait a la frame d'avant : avec Echap, le champ perd le focus parfois
        /// avant que les autres scripts ne voient la touche.
        /// </summary>
        public static bool TypingInGame
        {
            get
            {
                if (GameFieldFocused) gameTypingFrame = Time.frameCount;
                return Time.frameCount - gameTypingFrame <= 1;
            }
        }

        /// <summary>On ecrit dans un champ, du mod ou du jeu.</summary>
        public static bool TypingAnywhere => Typing || GameFieldFocused;

        /// <summary>Vrai si l'Update de ce script du jeu doit etre saute cette frame.</summary>
        public static bool BlockGame(MonoBehaviour script)
        {
            if (Typing) return true;
            if (MiniGame.IsOpen)
            {
                // le clavier sert au mini-jeu, sauf pour le chat : Entree l'ouvre, et Echap y annule la saisie (PlayManager)
                if (script is Mindnight.UI.Chat.ChatControl) return false;
                return !(script is Mindnight.PlayManager && TypingInGame);
            }
            if (EscapePressed && (AnyWindowOpen || escConsumedFrame == Time.frameCount)) return true;
            return false;
        }

        public static void ConsumeEscape() => escConsumedFrame = Time.frameCount;

        /// <summary>Appele chaque frame par le plugin : Echap ferme d'abord nos fenetres.</summary>
        public static void HandleEscape()
        {
            bool chat = TypingInGame; // lu a chaque frame, pour retenir qu'on ecrivait dans le chat
            if (!EscapePressed || escConsumedFrame == Time.frameCount || Typing) return;
            if (UpdateGuard.Blocked) return; // mods en retard : rien d'autre ne s'ouvre
            if (MiniGame.IsOpen)
            {
                if (chat) return; // Echap annule d'abord la saisie du chat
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
