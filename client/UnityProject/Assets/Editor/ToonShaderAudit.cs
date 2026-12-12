using System;
using UnityEditor;
using UnityEngine;

public static class ToonShaderAudit
{
    public static void Run()
    {
        var path = "Assets/Game/Presentation/Duelverse_ToonLit.shader";
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (shader == null) { Debug.LogError("TOON AUDIT: shader missing"); EditorApplication.Exit(1); return; }
        foreach (var msg in ShaderUtil.GetShaderMessages(shader)) Debug.LogError("TOON SHADER: " + msg.message);
        if (ShaderUtil.ShaderHasError(shader)) { EditorApplication.Exit(2); return; }
        var material = new Material(shader);
        foreach (var name in new[]
        {
            "_BaseMap", "_BaseColor", "_BumpMap", "_BumpScale", "_EmissionMap", "_EmissionColor",
            "_OcclusionMap", "_OcclusionStrength", "_Metallic", "_Smoothness",
            "_Dissolve", "_EdgeWidth", "_NoiseScale", "_RimStrength", "_EdgeColor"
        })
            if (!material.HasProperty(name)) { Debug.LogError("TOON AUDIT: missing " + name); EditorApplication.Exit(3); return; }
        var materialPath = "Assets/Game/Presentation/Duelverse_ToonLit.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
        {
            AssetDatabase.CreateAsset(material, materialPath);
            AssetDatabase.SaveAssets();
        }
        else UnityEngine.Object.DestroyImmediate(material);
        Debug.Log("TOON AUDIT: graph compiled and properties present");
        EditorApplication.Exit(0);
    }
}
