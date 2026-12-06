using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.VFX;

namespace Duelverse.App
{
    /// <summary>
    /// Owns the visible stress-effect load for the performance gate. Effects are placed
    /// above the table so the measured load includes real fragment shading.
    /// </summary>
    public sealed class PerformanceStressDriver
    {
        private readonly List<GameObject> effects = new List<GameObject>();
        public int Count => effects.Count;

        public void Start(int count)
        {
            Stop();
            for (int index = 0; index < count; index++)
            {
                var kind = (DuelVfxKind)(index % 5);
                var element = (DuelVfxElement)((index / 5) % 2);
                var effect = DuelVfx.Create(kind, element);
                effect.transform.position = new Vector3(
                    (index % 5 - 2f) * 2.6f,
                    .75f + (index / 5) * .35f,
                    index < 5 ? -2.1f : 2.1f);
                effects.Add(effect);
            }
        }

        public void Restart(ref double nextBurst)
        {
            if (Time.realtimeSinceStartupAsDouble < nextBurst) return;
            foreach (var effect in effects)
            {
                if (effect == null) continue;
                var graph = effect.GetComponent<VisualEffect>();
                if (graph != null) graph.Reinit();
                foreach (var particles in effect.GetComponentsInChildren<ParticleSystem>())
                {
                    particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particles.Play();
                }
            }
            nextBurst = Time.realtimeSinceStartupAsDouble + .45;
        }

        public void Stop()
        {
            foreach (var effect in effects) if (effect != null) UnityEngine.Object.Destroy(effect);
            effects.Clear();
        }
    }
}
