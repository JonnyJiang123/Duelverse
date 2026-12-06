using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.VFX;

namespace Duelverse.Presentation
{
    /// <summary>Creates a presentation effect without modifying authoritative duel state.</summary>
    public static class DuelVfx
    {
        public static GameObject Create(DuelVfxKind kind, DuelVfxElement element, Transform parent = null, bool forceFallback = false)
        {
            if (!Enum.IsDefined(typeof(DuelVfxKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(DuelVfxElement), element)) throw new ArgumentOutOfRangeException(nameof(element));
            var asset = Resources.Load<VisualEffectAsset>($"DuelVfx/{kind}_{element}");
            // The standalone budget uses the batched Shuriken implementation. Editor
            // validation and the explicit -duelverseVfxGraph switch still exercise Graph.
            bool useGraph = Application.isEditor ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverseVfxGraph") >= 0;
            bool supported = !forceFallback && useGraph &&
                SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if (supported && asset != null)
            {
                var result = new GameObject($"VFX_{kind}_{element}");
                if (parent != null) result.transform.SetParent(parent, false);
                var graph = result.AddComponent<VisualEffect>(); graph.visualEffectAsset = asset; graph.Play();
                return result;
            }
            return DuelVfxFallback.Create(kind, element, parent).gameObject;
        }

        public static void Stop(GameObject effect, bool clear = false)
        {
            if (effect == null) return;
            var graph = effect.GetComponent<VisualEffect>();
            if (graph != null) { if (clear) graph.Reinit(); graph.Stop(); }
            var fallback = effect.GetComponent<DuelVfxFallback>();
            if (fallback != null) fallback.StopEffect(clear);
        }
    }
}
