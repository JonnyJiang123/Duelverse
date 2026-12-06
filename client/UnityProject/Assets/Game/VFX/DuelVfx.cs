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
            // The batched instanced layer is always present for soft glow, beams and
            // rune circles. Supported players additionally layer the authored GPU graph.
            bool disabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverseVfxFallback") >= 0 ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "-fallback") >= 0;
            bool supported = !forceFallback && !disabled &&
                SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            var fallback = DuelVfxFallback.Create(kind, element, parent);
            if (supported && asset != null)
            {
                var graph = fallback.gameObject.AddComponent<VisualEffect>();
                graph.visualEffectAsset = asset;
                graph.Play();
            }
            return fallback.gameObject;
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
