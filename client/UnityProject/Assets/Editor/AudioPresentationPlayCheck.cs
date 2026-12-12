using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Every audio.action authored in the presentation content must map to a
/// distinct synthesized clip whose first/last 10 ms are silent. A typo or a
/// renamed action now fails this gate instead of silently beeping at 440 Hz.
/// </summary>
[InitializeOnLoad]
public static class AudioPresentationPlayCheck
{
    private static int issues;

    static AudioPresentationPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-audioPresentationCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) =>
            {
                if (type == LogType.Warning || type == LogType.Error || type == LogType.Exception) issues++;
            };
            try { Run(); if (issues != 0) throw new Exception("Console errors or warnings: " + issues); }
            catch (Exception ex) { Debug.LogError("AUDIO_PRESENTATION_CHECK_FAILED " + ex); EditorApplication.Exit(1); return; }
            Debug.Log("AUDIO_PRESENTATION_CHECK_PASSED");
            EditorApplication.Exit(0);
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }

    private static void Run()
    {
        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        string directory = Path.Combine(repository, "content/packs/astral_genesis/presentations");
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
        var actions = new SortedSet<string>(StringComparer.Ordinal);
        var requiredGenericTemplates = new HashSet<string>(StringComparer.Ordinal)
        {
            "summon_light", "summon_dark", "charge_light", "charge_dark", "attack_light", "attack_dark"
        };
        var templatesWithAudio = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(directory, "*.json"))
        {
            PresentationTemplate template = null;
            try { template = JsonUtility.FromJson<PresentationTemplate>(File.ReadAllText(file)); } catch { }
            if (template?.tracks == null) continue;
            foreach (var track in template.tracks)
                if (track != null && track.type == "audio" && !string.IsNullOrWhiteSpace(track.action))
                {
                    actions.Add(track.action);
                    templatesWithAudio.Add(template.id);
                }
        }
        if (actions.Count == 0) throw new InvalidOperationException("No audio actions were authored.");
        foreach (string id in requiredGenericTemplates)
            if (!templatesWithAudio.Contains(id))
                throw new InvalidOperationException("Generic presentation template has no audio track: " + id);
        var signatures = new List<(string Action, float[] Samples)>();
        foreach (string action in actions)
        {
            if (!AudioTrackExecutor.IsSupported(action))
                throw new InvalidOperationException("Unmapped audio action: " + action);
            var clip = AudioTrackExecutor.Synthesize(action);
            if (clip == null) throw new InvalidOperationException("No clip for " + action);
            var samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);
            int window = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * .01f)) * clip.channels;
            if (EdgePeak(samples, window) > .01f)
                throw new InvalidOperationException(action + " is not silent at its first/last 10 ms.");
            float rms = Mathf.Sqrt((float)samples.Average(value => (double)value * value));
            if (rms < .001f) throw new InvalidOperationException(action + " rendered silence.");
            foreach (var other in signatures)
            {
                int count = Mathf.Min(samples.Length, other.Samples.Length);
                float difference = 0f, energy = 0f;
                for (int index = 0; index < count; index++)
                {
                    difference += Mathf.Abs(samples[index] - other.Samples[index]);
                    energy += Mathf.Abs(samples[index]) + Mathf.Abs(other.Samples[index]);
                }
                if (energy > 0f && difference / energy < .02f)
                    throw new InvalidOperationException(action + " is indistinguishable from " + other.Action);
            }
            signatures.Add((action, samples));
            UnityEngine.Object.DestroyImmediate(clip);
        }
        Debug.Log("AUDIO_PRESENTATION_CHECK templates=" + templatesWithAudio.Count + " actions=" + string.Join(",", actions));
    }

    private static float EdgePeak(float[] samples, int window)
    {
        float peak = 0f;
        for (int index = 0; index < window && index < samples.Length; index++)
        {
            peak = Mathf.Max(peak, Mathf.Abs(samples[index]));
            int tail = samples.Length - 1 - index;
            peak = Mathf.Max(peak, Mathf.Abs(samples[tail]));
        }
        return peak;
    }
}
