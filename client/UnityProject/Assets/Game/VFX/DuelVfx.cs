using System;
using System.Collections.Generic;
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
            bool mobile = Application.isMobilePlatform;
            var asset = mobile || forceFallback ? null : Resources.Load<VisualEffectAsset>($"DuelVfx/{kind}_{element}");
            // The batched instanced layer is always present for soft glow, beams and
            // rune circles. Supported players additionally layer the authored GPU graph.
            bool disabled = Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverseVfxFallback") >= 0 ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "-fallback") >= 0;
            bool supported = !forceFallback && !disabled &&
                !mobile &&
                SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            var pooled = DuelVfxPool.Rent(kind, element, parent);
            var fallback = pooled != null ? pooled.GetComponent<DuelVfxFallback>() : null;
            if (fallback == null) fallback = DuelVfxFallback.Create(kind, element, parent);
            fallback.transform.localPosition = Vector3.zero;
            fallback.transform.localRotation = Quaternion.identity;
            fallback.transform.localScale = Vector3.one;
            if (supported && asset != null)
            {
                // A pooled fallback can still carry the graph component until
                // the deferred Destroy from Release() completes this frame.
                var graph = fallback.GetComponent<VisualEffect>() ??
                    fallback.gameObject.AddComponent<VisualEffect>();
                if (graph != null)
                {
                    graph.visualEffectAsset = asset;
                    graph.Play();
                }
            }
            return fallback.gameObject;
        }

        public static void Release(GameObject effect)
        {
            if (effect == null) return;
            var graph = effect.GetComponent<VisualEffect>();
            if (graph != null) UnityEngine.Object.Destroy(graph);
            DuelVfxPool.Return(effect);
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

    /// <summary>Bounded pool for the Shuriken fallback layer; avoids Instantiate churn.</summary>
    public static class DuelVfxPool
    {
        private const int MaxPerKey = 6;
        private static readonly Dictionary<string, Stack<GameObject>> Pools = new Dictionary<string, Stack<GameObject>>();
        private static Transform root;

        private static string Key(DuelVfxKind kind, DuelVfxElement element) => ((int)kind) + "_" + ((int)element);

        public static GameObject Rent(DuelVfxKind kind, DuelVfxElement element, Transform parent)
        {
            if (!Pools.TryGetValue(Key(kind, element), out var pool) || pool.Count == 0) return null;
            var effect = pool.Pop();
            if (effect == null) return null;
            effect.transform.SetParent(parent, false);
            effect.SetActive(true);
            effect.GetComponent<DuelVfxFallback>()?.PlayEffect();
            return effect;
        }

        public static void Return(GameObject effect)
        {
            if (effect == null) return;
            var fallback = effect.GetComponent<DuelVfxFallback>();
            if (fallback == null) { UnityEngine.Object.Destroy(effect); return; }
            fallback.StopEffect(true);
            effect.SetActive(false);
            string key = Key(fallback.Kind, fallback.Element);
            if (!Pools.TryGetValue(key, out var pool))
            {
                pool = new Stack<GameObject>();
                Pools[key] = pool;
            }
            if (pool.Count >= MaxPerKey) { UnityEngine.Object.Destroy(effect); return; }
            if (root == null)
            {
                root = new GameObject("Duel VFX Pool").transform;
                root.gameObject.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(root.gameObject);
            }
            effect.transform.SetParent(root, false);
            pool.Push(effect);
        }
    }
}
