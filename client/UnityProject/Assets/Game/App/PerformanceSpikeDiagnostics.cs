using System;
using System.Linq;
using UnityEngine;
using UnityEngine.VFX;

namespace Duelverse.App
{
    /// <summary>
    /// Decomposes a batch spike into renderer, canvas, shader and VFX
    /// inventories so a regression can be pinned to its real source.
    /// </summary>
    internal static class PerformanceSpikeDiagnostics
    {
        public static int CountActiveRenderers()
        {
            int count = 0;
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (renderer != null && renderer.enabled) count++;
            return count;
        }

        public static void LogRenderInventory(Action<string> progress)
        {
            var shaders = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null && material.shader != null)
                .GroupBy(material => material.shader.name)
                .OrderByDescending(group => group.Count())
                .Select(group => group.Key + "=" + group.Count());
            int textMeshes = UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            var textStates = UnityEngine.Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Select(text => text.GetComponent<MeshRenderer>())
                .Where(renderer => renderer != null)
                .Select(renderer => typeof(Renderer).GetProperty(
                    "allowGPUDrivenRendering", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(renderer));
            progress("renderer-inventory textMeshes=" + textMeshes +
                " textGpuDrivenStates=[" + string.Join(",", textStates) + "] shaders=[" +
                string.Join(",", shaders) + "]");
        }

        public static void LogInventory(int duel, Action<string> progress)
        {
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int mesh = 0, skinned = 0, particles = 0, sprites = 0, other = 0, enabled = 0;
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled) continue;
                enabled++;
                if (renderer is SkinnedMeshRenderer) skinned++;
                else if (renderer is ParticleSystemRenderer) particles++;
                else if (renderer is SpriteRenderer) sprites++;
                else if (renderer is MeshRenderer) mesh++;
                else other++;
            }
            var shaders = renderers.Where(r => r != null && r.enabled && r.sharedMaterial != null &&
                    r.sharedMaterial.shader != null)
                .GroupBy(r => r.sharedMaterial.shader.name)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key + "=" + g.Count());
            int canvasRenderers = UnityEngine.Object.FindObjectsByType<CanvasRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Length;
            int texts = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Length;
            int images = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Length;
            int canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            int visualEffects = UnityEngine.Object.FindObjectsByType<VisualEffect>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            int materials = renderers.Where(r => r != null && r.sharedMaterial != null)
                .Select(r => r.sharedMaterial.GetInstanceID()).Distinct().Count();
            progress("spike-inventory duel=" + duel + " enabledRenderers=" + enabled +
                " mesh=" + mesh + " skinned=" + skinned + " particles=" + particles +
                " sprites=" + sprites + " other=" + other + " materials=" + materials +
                " canvases=" + canvases + " canvasRenderers=" + canvasRenderers +
                " texts=" + texts + " images=" + images + " visualEffects=" + visualEffects +
                " shaders=[" + string.Join(",", shaders) + "]");
        }
    }
}
