using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.VFX;

namespace Duelverse.Presentation
{
    /// <summary>Standalone 1080p stress scene: 40 simultaneous light/dark effects.</summary>
    public sealed class DuelVfxBenchmark : MonoBehaviour
    {
        private readonly List<VisualEffect> bursts = new List<VisualEffect>();
        private readonly List<ParticleSystem> fallbackBursts = new List<ParticleSystem>();
        private bool fallback;
        private readonly List<float> frames = new List<float>();
        private float elapsed, lastBurst;
        private int warnings, errors, visiblePixels, occupiedCells;
        private bool sampled;
        private int renderedFrames;
        private RenderTexture target;
        private Camera view;
        private void Awake()
        {
            Application.logMessageReceived += CountLog;
            fallback = Environment.GetCommandLineArgs().Contains("-fallback");
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            view = new GameObject("Stress camera").AddComponent<Camera>();
            view.orthographic = true; view.orthographicSize = 6; view.transform.position = new Vector3(0, 0, -20);
            view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = Color.black;
            target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); view.targetTexture = target;
            for (int i = 0; i < 40; i++)
            {
                var kind = (DuelVfxKind)(i % 5); var element = (DuelVfxElement)((i / 5) % 2);
                var effect = DuelVfx.Create(kind, element, forceFallback: fallback); effect.transform.position = new Vector3((i % 8 - 3.5f) * 2.5f, (i / 8 - 2f) * 2.2f, 0);
                effect.transform.localScale = Vector3.one * 1.4f;
                if (kind == DuelVfxKind.EnergyBeam) effect.transform.rotation = Quaternion.Euler(0, 90, 0);
                var graph = effect.GetComponent<VisualEffect>();
                if (!fallback && graph == null) throw new Exception("GPU graph unavailable: " + kind);
                if (fallback && effect.GetComponent<DuelVfxFallback>() == null) throw new Exception("Fallback unavailable: " + kind);
                if (kind == DuelVfxKind.ImpactBurst || kind == DuelVfxKind.NegationSparks)
                {
                    if (fallback) fallbackBursts.AddRange(effect.GetComponentsInChildren<ParticleSystem>());
                    else bursts.Add(graph);
                }
            }
        }
        private void Update()
        {
            float dt = Time.unscaledDeltaTime; elapsed += dt; renderedFrames++;
            if (elapsed - lastBurst >= .75f) { foreach (var fx in bursts) fx.Reinit(); foreach (var fx in fallbackBursts) { fx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); fx.Play(); } lastBurst = elapsed; }
            if (!sampled && elapsed > 2f && renderedFrames > 180)
            {
                sampled = true; var previous = RenderTexture.active; RenderTexture.active = target;
                var snapshot = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                snapshot.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); snapshot.Apply(); RenderTexture.active = previous;
                var pixels = snapshot.GetPixels32(); var occupied = new HashSet<int>();
                for (int i = 0; i < pixels.Length; i++)
                {
                    var pixel = pixels[i]; if (pixel.r <= 8 && pixel.g <= 8 && pixel.b <= 8) continue;
                    visiblePixels++; int x = i % 1920, y = i / 1920; occupied.Add(x * 8 / 1920 + y * 5 / 1080 * 8);
                }
                occupiedCells = occupied.Count; File.WriteAllBytes("/tmp/duelverse-t35-performance.png", snapshot.EncodeToPNG()); Destroy(snapshot);
            }
            if (sampled && elapsed > 3f) frames.Add(dt);
            if (!sampled || elapsed < 13f || frames.Count < 300) return;
            float seconds = frames.Sum(); float fps = frames.Count / seconds;
            var sorted = frames.OrderBy(x => x).ToArray(); float p99 = sorted[Mathf.Min(sorted.Length - 1, (int)(sorted.Length * .99f))] * 1000;
            string report = $"DUEL_VFX_PERF frames={frames.Count} fps={fps:F2} p99_ms={p99:F2} render={target.width}x{target.height} screen={Screen.width}x{Screen.height} backend={(fallback ? "fallback" : "graph")} effects=40 pixels={visiblePixels} cells={occupiedCells}/40 warnings={warnings} errors={errors}";
            Debug.Log(report); File.WriteAllText("/tmp/duelverse-t35-performance.txt", report + "\n");
            Application.Quit(fps >= 60 && visiblePixels >= 500 && occupiedCells >= 20 && warnings == 0 && errors == 0 ? 0 : 1);
        }
        private void OnGUI() { if (target != null) GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), target, ScaleMode.ScaleToFit); }
        private void CountLog(string condition, string stack, LogType type) { if (type == LogType.Warning) warnings++; if (type == LogType.Error || type == LogType.Exception) errors++; }
        private void OnDestroy() { Application.logMessageReceived -= CountLog; if (view != null) view.targetTexture = null; if (target != null) Destroy(target); }
    }
}
