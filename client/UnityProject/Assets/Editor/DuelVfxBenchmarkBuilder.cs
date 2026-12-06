using System;
using System.IO;
using Duelverse.Presentation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DuelVfxBenchmarkBuilder
{
    public static void Build()
    {
        const string scenePath = "Assets/Game/VFX/Benchmark/VfxBenchmark.unity";
        string output = Path.GetFullPath("Builds/DuelVfxBenchmark.app");
        try
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("VFX Benchmark").AddComponent<DuelVfxBenchmark>();
            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new Exception("Could not save benchmark scene");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { scenePath }, locationPathName = output, target = BuildTarget.StandaloneOSX, options = BuildOptions.Development });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Build failed: " + report.summary.result);
            Debug.Log("DUEL_VFX_BENCHMARK_BUILD_OK " + output); EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogError("DUEL_VFX_BENCHMARK_BUILD_FAILED " + ex); EditorApplication.Exit(1); }
    }
}
