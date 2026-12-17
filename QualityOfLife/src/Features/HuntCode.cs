using Mindnight;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Code secret : taper h, u, n, t hors de tout champ de texte ouvre HACKER HUNT (des joueurs sur Mac n'arrivent pas a
    /// utiliser les raccourcis). Le clavier est lu de trois facons independantes, une seule suffit : Input (comme le H et
    /// le S du jeu), et les evenements IMGUI du systeme, par touche et par caractere.
    /// </summary>
    internal sealed class HuntCode : MonoBehaviour
    {
        private const string Word = "hunt";
        private const float MaxGap = 2f; // secondes entre deux lettres

        private sealed class Sequence
        {
            private int next;
            private float last;

            /// <summary>Vrai quand le mot est complet.</summary>
            public bool Feed(char c)
            {
                if (Time.unscaledTime - last > MaxGap) next = 0;
                last = Time.unscaledTime;
                if (c == Word[next])
                {
                    if (++next < Word.Length) return false;
                    next = 0;
                    return true;
                }
                if (next > 0 && c == Word[next - 1]) return false; // touche maintenue : repetition du systeme
                next = c == Word[0] ? 1 : 0;
                return false;
            }

            public void Reset() => next = 0;
        }

        private static HuntCode instance;
        private readonly Sequence input = new Sequence(), keys = new Sequence(), chars = new Sequence();

        /// <summary>Installe l'ecoute (une fois).</summary>
        public static void Attach()
        {
            if (instance != null || Plugin.Instance == null) return;
            instance = Plugin.Instance.gameObject.AddComponent<HuntCode>();
            instance.useGUILayout = false;
        }

        private bool Ready
        {
            get
            {
                if (!MiniGame.IsOpen && !UpdateGuard.Blocked && !InputGuard.TypingAnywhere) return true;
                input.Reset();
                keys.Reset();
                chars.Reset();
                return false;
            }
        }

        private void Update()
        {
            if (!Input.anyKeyDown || !Ready) return;
            bool letter = false;
            foreach (char c in Word)
            {
                if (!Input.GetKeyDown((KeyCode)c)) continue;
                letter = true;
                if (input.Feed(c)) { Open("input"); return; }
            }
            if (!letter) input.Reset(); // une autre touche ou un clic
        }

        private void OnGUI()
        {
            var e = Event.current;
            if (e == null || e.type != EventType.KeyDown || !Ready) return;
            if (e.keyCode != KeyCode.None && keys.Feed((char)e.keyCode)) Open("key events");
            else if (e.character != '\0' && chars.Feed(char.ToLowerInvariant(e.character))) Open("characters");
        }

        private static void Open(string source)
        {
            Plugin.Log.LogInfo("HACKER HUNT: code typed (" + source + ").");
            Features.Safe("hunt code", MiniGame.ToggleWindow);
        }

        /// <summary>
        /// En mission, H et S se maintiennent pour hacker ou securiser. La fenetre coupe le clavier du jeu, qui ne verrait
        /// plus la touche se relever : on arrete le remplissage en cours, sinon il irait au bout tout seul.
        /// </summary>
        public static void StopMissionHold()
        {
            var panel = FindObjectOfType<MissionPhasePanel>();
            if (panel == null) return;
            foreach (var b in new[] { panel.btnHack, panel.btnSecure })
                if (b != null && b.imageFill != null && b.imageFill.fillAmount < 1f) b.StopFill();
        }
    }
}
