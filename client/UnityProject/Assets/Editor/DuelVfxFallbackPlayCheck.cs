using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class DuelVfxFallbackPlayCheck
{
    private static int issues;
    static DuelVfxFallbackPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-duelVfxFallbackCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Warning) issues++; };
            try { Run(); if (issues != 0) throw new Exception("Console errors or warnings: " + issues); Debug.Log("DUEL_VFX_FALLBACK_CHECK_PASSED"); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogError("DUEL_VFX_FALLBACK_CHECK_FAILED " + ex); EditorApplication.Exit(1); }
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    private static void Run()
    {
        foreach (DuelVfxKind kind in Enum.GetValues(typeof(DuelVfxKind)))
        foreach (DuelVfxElement element in Enum.GetValues(typeof(DuelVfxElement)))
        {
            var effect = DuelVfxFallback.Create(kind, element);
            var systems = effect.GetComponentsInChildren<ParticleSystem>();
            int capacity = systems.Sum(s => s.main.maxParticles);
            // EnergyBeam layers a continuous LineRenderer core with one streak
            // particle system; every other effect uses two or more systems.
            bool hasLayeredCore = kind == DuelVfxKind.EnergyBeam
                ? effect.GetComponentsInChildren<LineRenderer>().Length > 0
                : systems.Length >= 2;
            if (!hasLayeredCore || systems.Length == 0 || capacity > DuelVfxFallback.MaxParticlesPerEffect)
                throw new Exception("Invalid capacity for " + kind);
            foreach (var system in systems) system.Simulate(.3f, false, true, true);
            int live = systems.Sum(s => s.particleCount);
            if (live == 0 || live > capacity) throw new Exception("No visible particles for " + kind);
            if (systems.Any(s => s.GetComponent<ParticleSystemRenderer>().sharedMaterial == null)) throw new Exception("Missing particle material");
            effect.StopEffect(true);
            if (systems.Any(s => s.particleCount != 0)) throw new Exception("Clear failed for " + kind);
            Debug.Log($"DUEL_VFX_FALLBACK {kind} {element} live={live} capacity={capacity}");
            UnityEngine.Object.DestroyImmediate(effect.gameObject);
        }
    }
}
