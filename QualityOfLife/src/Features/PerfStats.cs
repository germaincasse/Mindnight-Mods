using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace QualityOfLife
{
    /// <summary>
    /// Option (coupee par defaut) : statistiques de performance en bas a droite, mises a jour deux fois par seconde.
    /// FPS (moyenne, et le plus lent du dernier intervalle), temps d'une image, temps CPU du thread principal (du debut
    /// de l'image a la fin de son rendu), temps GPU (si la carte et le jeu le donnent), memoire.
    /// </summary>
    internal static class PerfStats
    {
        private static Text label;
        private static int frames;
        private static float acc, worst, cpuAcc, nextShow;
        private static float frameStart;
        private static bool hooked;
        private static readonly FrameTiming[] timings = new FrameTiming[1];

        public static void Tick()
        {
            bool on = Settings.PerfStats != null && Settings.PerfStats.Value;
            if (!on)
            {
                if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
                return;
            }
            if (!hooked && Plugin.Instance != null)
            {
                hooked = true;
                Plugin.Instance.StartCoroutine(EndOfFrame());
            }
            if (label == null)
            {
                label = UIKit.Text(Overlay.Root, "QolPerfStats", "", 18, Theme.White, TextAnchor.LowerRight);
                label.rectTransform.Place(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-8f, 30f), new Vector2(300f, 120f));
                label.raycastTarget = false;
                var shadow = label.gameObject.AddComponent<Outline>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
                shadow.effectDistance = new Vector2(1f, -1f);
            }
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            label.transform.SetAsLastSibling();

            float dt = Time.unscaledDeltaTime;
            frames++;
            acc += dt;
            worst = Mathf.Max(worst, dt);
            if (Time.unscaledTime < nextShow) return;
            nextShow = Time.unscaledTime + 0.5f;

            float fps = frames / Mathf.Max(acc, 0.0001f);
            float frameMs = acc / frames * 1000f, cpuMs = cpuAcc / frames * 1000f;
            string gpu = "n/a"; // le jeu n'active pas la mesure GPU du moteur
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
            {
                if (timings[0].gpuFrameTime > 0) gpu = timings[0].gpuFrameTime.ToString("0.0") + " ms";
                if (timings[0].cpuFrameTime > 0) cpuMs = (float)timings[0].cpuFrameTime; // mesure du moteur, plus juste
            }
            long mem = System.GC.GetTotalMemory(false) / (1024 * 1024);
            long unity = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            label.text = $"<color=#6FE015>{fps:0} FPS</color>  <color=#8A8A8A>(min {1f / Mathf.Max(worst, 0.0001f):0})</color>\n"
                + $"Frame {frameMs:0.0} ms\nCPU {cpuMs:0.0} ms\nGPU {gpu}\nMemory {unity} MB <color=#8A8A8A>(mono {mem} MB)</color>";
            frames = 0;
            acc = worst = cpuAcc = 0f;
        }

        /// <summary>Debut de l'image : appele tot (premier Update du mod).</summary>
        public static void FrameStart() => frameStart = Time.realtimeSinceStartup;

        /// <summary>Fin de l'image (apres son rendu) : temps CPU du thread principal pour cette image.</summary>
        private static IEnumerator EndOfFrame()
        {
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                if (frameStart > 0f) cpuAcc += Time.realtimeSinceStartup - frameStart;
            }
        }
    }
}
