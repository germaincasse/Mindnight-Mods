using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

// Version de fichier lue par le launcher pour afficher la version installee.
[assembly: System.Reflection.AssemblyVersion(MoreGamemodes.ModInfo.Version)]
[assembly: System.Reflection.AssemblyFileVersion(MoreGamemodes.ModInfo.Version)]

namespace MoreGamemodes
{
    internal static class ModInfo
    {
        public const string Guid = "plimpton.mindnight.moregamemodes";
        public const string Name = "More Game Modes";
        public const string Author = "Plimpton";
        public const string Version = "3.0";
    }

    /// <summary>
    /// Mod "More Game Modes" : modes de jeu inventes par la communaute, que le serveur ne connait pas. Le serveur joue
    /// un mode de base, et les mods des joueurs se transmettent le reste par des messages codes dans le chat.
    ///   - Payload : MAINFRAME avec un role de plus, le Payload (un agent qui voit l'Admin et le Scriptie).
    ///   - Alphas : DEFAULT ou chaque joueur est Alpha ou Beta (les hackers Alpha hackent, les Beta securisent).
    /// </summary>
    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            new Harmony(ModInfo.Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"{ModInfo.Name} {ModInfo.Version} by {ModInfo.Author} loaded.");
        }

        private void Update()
        {
            Safe("old payload", OldPayloadGuard.Tick);
            Safe("sandbox bridge", SandboxBridge.Tick);
            Safe("badge", Badge.Tick);
            Safe("alphas", AlphasGame.Tick);
            Safe("seat move", SeatMove.Tick);
            Safe("chat colors", ChatColors.Tick);
            Safe("coded chat", CodedChat.Tick);
            Safe("custom maps", CustomMaps.Tick);
        }

        internal static void Safe(string what, System.Action a)
        {
            try { a(); }
            catch (System.Exception e) { Log?.LogError($"[{what}] {e}"); }
        }
    }

    /// <summary>
    /// Ligne "Payload vX loaded" dans la pile de badges des mods (creee par QualityOfLife en bas de l'ecran),
    /// copiee sur la ligne de QualityOfLife pour garder le meme style. Sans QualityOfLife, pas de badge.
    /// </summary>
    internal static class Badge
    {
        private static GameObject line;

        public static void Tick()
        {
            bool show = PlayManager.Instance == null;
            if (line == null)
            {
                if (!show) return;
                var stack = GameObject.Find("MindnightModBadges");
                if (stack == null || stack.transform.childCount == 0) return;
                var model = stack.transform.GetChild(0).gameObject;
                line = Object.Instantiate(model, stack.transform, false);
                line.name = ModInfo.Name;
                var txt = line.GetComponentInChildren<Text>(true);
                if (txt != null) txt.text = $"{ModInfo.Name} v{ModInfo.Version}  <color=#6A6A6A>loaded</color>";
            }
            if (line.activeSelf != show) line.SetActive(show);
        }
    }
}
