using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Mindnight;
using UnityEngine;
using UnityEngine.UI;

// Version de fichier lue par le launcher pour afficher la version installee.
[assembly: System.Reflection.AssemblyVersion(Payload.ModInfo.Version)]
[assembly: System.Reflection.AssemblyFileVersion(Payload.ModInfo.Version)]

namespace Payload
{
    internal static class ModInfo
    {
        public const string Guid = "plimpton.mindnight.payload";
        public const string Name = "Payload";
        public const string Author = "Plimpton";
        public const string Version = "0.1.1";
    }

    /// <summary>
    /// Mod "Payload" : variante du mode MAINFRAME avec un role de plus, le Payload (un agent qui connait l'Admin
    /// et le Scriptie). Le serveur ne connait pas ce role : les mods se le transmettent par le chat.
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
            Safe("sandbox bridge", SandboxBridge.Tick);
            Safe("badge", Badge.Tick);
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
