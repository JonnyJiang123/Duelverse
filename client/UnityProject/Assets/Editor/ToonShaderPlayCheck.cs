using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class ToonShaderPlayCheck
{
    static int errors;
    static ToonShaderPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-toonShaderCheck")) return;
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        Application.logMessageReceived += OnLog;
        try { Check(); if (errors != 0) throw new Exception("Console errors or warnings: " + errors); Debug.Log("TOON_PLAY_CHECK_PASSED"); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("TOON_PLAY_CHECK_FAILED " + e); EditorApplication.Exit(1); }
    }
    static void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Warning) errors++;
    }
    static void Check()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Presentation/Duelverse_ToonLit.shadergraph");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/AstralGenesis/90000001.prefab");
        if (shader == null || prefab == null || ShaderUtil.ShaderHasError(shader)) throw new Exception("Shader or monster unavailable");
        var model = UnityEngine.Object.Instantiate(prefab);
        var renderers = model.GetComponentsInChildren<Renderer>().Where(r => r is SkinnedMeshRenderer || r is MeshRenderer).ToArray();
        if (renderers.Length == 0) throw new Exception("Monster has no renderer");
        var material = new Material(shader); material.SetColor("_BaseColor", Color.white); material.SetColor("_EdgeColor", new Color(1f, .12f, .01f));
        foreach (var renderer in renderers) renderer.materials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
        var bounds = renderers[0].bounds; foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        var cameraObject = new GameObject("Toon test camera"); var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.orthographic = true;
        camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) * 1.6f;
        camera.transform.position = bounds.center + new Vector3(0, 0, -camera.orthographicSize * 4); camera.transform.LookAt(bounds.center);
        camera.nearClipPlane = .01f; camera.farClipPlane = camera.orthographicSize * 12;
        var lightObject = new GameObject("Toon test light"); var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; lightObject.transform.rotation = Quaternion.Euler(30, -30, 0);
        var rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32); camera.targetTexture = rt;
        var texture = new Texture2D(256, 256, TextureFormat.RGB24, false);
        int[] counts = new int[3]; int burns = 0; float[] amounts = { 0f, .5f, 1f };
        for (int i = 0; i < amounts.Length; i++)
        {
            material.SetFloat("_Dissolve", amounts[i]); camera.Render(); camera.Render(); RenderTexture.active = rt; texture.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); texture.Apply();
            foreach (var c in texture.GetPixels32()) { if (c.r > 8 || c.g > 8 || c.b > 8) counts[i]++; if (i == 1 && c.r > 100 && c.r > c.g * 1.5f && c.g > c.b * 1.5f) burns++; }
        }
        Debug.Log($"TOON_RENDER_COUNTS intact={counts[0]} mid={counts[1]} gone={counts[2]} burn={burns}");
        if (counts[0] < 200 || counts[1] < 10 || counts[1] >= counts[0] || counts[2] != 0 || burns < 5) throw new Exception("Dissolve render did not meet coverage and edge criteria");
        RenderTexture.active = null; camera.targetTexture = null; UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(material); UnityEngine.Object.DestroyImmediate(model); UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(lightObject);
    }
}
