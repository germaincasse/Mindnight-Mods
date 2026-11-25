using System.IO;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace MoreGamemodes
{
    /// <summary>
    /// L'ancien mod "Payload" (devenu More Game Modes) encore installe, par exemple par un ancien launcher : charge en
    /// meme temps que nous, il patcherait les memes choses (lobby, chat, debut de partie). On le neutralise : ses patchs
    /// sont retires, son composant arrete, sa ligne "loaded" effacee, et son fichier renomme pour qu'il ne se recharge
    /// plus (un launcher a jour supprime aussi l'ancien dossier).
    /// </summary>
    internal static class OldPayloadGuard
    {
        private const string OldGuid = "plimpton.mindnight.payload";
        private static bool done;

        public static void Tick()
        {
            if (done) return;
            if (!Chainloader.PluginInfos.TryGetValue(OldGuid, out var info))
            {
                if (Time.frameCount > 600) done = true; // les mods sont tous charges depuis longtemps : rien a faire
                return;
            }
            done = true;
            Harmony.UnpatchID(OldGuid);
            if (info.Instance != null) Object.Destroy(info.Instance);
            var stack = GameObject.Find("MindnightModBadges");
            var line = stack != null ? stack.transform.Find("Payload") : null;
            if (line != null) Object.Destroy(line.gameObject);
            try
            {
                string path = info.Location;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string off = path + ".disabled";
                    if (File.Exists(off)) File.Delete(off);
                    File.Move(path, off);
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("More Game Modes: could not set the old Payload mod aside: " + e.Message); }
            Plugin.Log.LogWarning("More Game Modes: the old Payload mod (now part of More Game Modes) was also installed. It has been turned off; update the launcher to remove it.");
        }
    }
}
