using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using Mindnight;
using Mindnight.Packets.Serverbound;
using Mindnight.PlayStates;
using UnityEngine;

namespace QualityOfLife
{
    /// <summary>
    /// Bug du jeu : le son de tension du nuke (en boucle, curseur Effects) continuait jusque dans le menu.
    /// NukePhase.OnNukePhaseEnd commence par lire pm.CurrentNodeHistory, qui plante (index hors limites) quand le nuke
    /// suit le dernier noeud : la suite du gestionnaire, dont l'arret du son, ne s'execute jamais.
    ///   - Si ce gestionnaire plante, on fait nous-memes la suite (texte, puis la coroutine du jeu qui coupe le son).
    ///   - Filet de securite : au menu principal, plus aucun son de partie en boucle, et la musique est celle du menu.
    /// </summary>
    internal static class SoundFix
    {
        /// <summary>La fin du nuke sans la ligne qui plante.</summary>
        public static void FinishNukeEnd(NukePhase phase, NukePhaseEndPacket packet)
        {
            var t = Traverse.Create(phase);
            var pm = t.Field("pm").GetValue<PlayManager>();
            var ui = t.Field("ui").GetValue<PlayReference>();
            if (pm == null || ui == null) return;
            try
            {
                ui.pnNukeSelect.txtNukeTitle.text = "Nuke in progress, at target " + PlayerColors.GuyName(pm.SlotToGuy(packet.SelectedAgent));
                ui.pnNukeSelect.btnNuke.gameObject.SetActive(false);
                ui.pnNukeSelect.pnlSelection.SetActive(false);
                ui.pnNukeSelect.txtCount.gameObject.SetActive(false);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Nuke end text: " + e.Message); }
            var co = t.Method("OnNukePhaseEndCo", new[] { typeof(NukePhaseEndPacket) }).GetValue<IEnumerator>(packet);
            if (co != null) pm.StartCoroutine(co);
            Plugin.Log.LogInfo("Nuke phase end: the game's handler failed, finished by the mod (tension sound stopped).");
        }

        private static float nextCheck;
        private static MusicManager.MusicSource strayCandidate;

        /// <summary>Au menu principal (hors partie), toutes les secondes.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            if (PlayManager.Instance != null || MainMenuManager.Instance == null) { strayCandidate = null; return; }

            // sons de partie restes en boucle (tension de mission ou de nuke, barre d'XP...)
            var sm = SoundManager.Instance;
            if (sm != null && sm.AdvSoundsPlaying != null)
                foreach (var a in sm.AdvSoundsPlaying.ToList())
                {
                    if (a == null || !a.loop) continue;
                    a.Stop();
                    sm.AdvSoundsPlaying.Remove(a);
                    UnityEngine.Object.Destroy(a.gameObject);
                    Plugin.Log.LogInfo("Main menu: stopped a looping game sound (" + a.gameObject.name + ").");
                }

            // musique : celle du menu (ou de la video HOW TO PLAY). Une autre qui joue encore 2 s de suite (plus long
            // que le fondu du jeu) est coupee, et la musique du menu reprend.
            var mm = MusicManager.Instance;
            if (mm?.musicSources == null) return;
            var stray = mm.musicSources.FirstOrDefault(s => s?.audioSource != null && s.audioSource.isPlaying
                && s.musicType != MusicType.MainMenu && s.musicType != MusicType.HowToPlayVideo);
            if (stray == null || stray != strayCandidate) { strayCandidate = stray; return; }
            strayCandidate = null;
            stray.audioSource.Stop();
            mm.SwitchToMusic(MusicType.MainMenu);
            Plugin.Log.LogInfo("Main menu: stopped the " + stray.musicType + " music, back to the menu music.");
        }
    }

    [HarmonyPatch(typeof(NukePhase), "OnNukePhaseEnd")]
    internal static class Patch_NukePhaseEndFix
    {
        private static Exception Finalizer(Exception __exception, NukePhase __instance, NukePhaseEndPacket packet)
        {
            if (__exception == null) return null;
            Features.Safe("nuke end fix", () => SoundFix.FinishNukeEnd(__instance, packet));
            return null;
        }
    }
}
