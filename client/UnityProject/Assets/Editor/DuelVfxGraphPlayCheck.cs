using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

[InitializeOnLoad]
public static class DuelVfxGraphPlayCheck
{
    public static int issues;
    static DuelVfxGraphPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-duelVfxGraphCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Warning) issues++; };
            new GameObject("VFX render check").AddComponent<DuelVfxGraphPlayCheckRunner>();
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    public static void Fail(Exception ex) { Debug.LogError("DUEL_VFX_GRAPH_CHECK_FAILED " + ex); EditorApplication.Exit(1); }
}
public sealed class DuelVfxGraphPlayCheckRunner : MonoBehaviour
{
    private Camera testCamera;
    private RenderTexture target;
    private Texture2D image;
    private GameObject effect;
    private int index;
    private float elapsed;
    private void Start()
    {
        testCamera = new GameObject("VFX camera").AddComponent<Camera>();
        testCamera.transform.position = new Vector3(0, 0, -10); testCamera.orthographic = true; testCamera.orthographicSize = 4;
        testCamera.clearFlags = CameraClearFlags.SolidColor; testCamera.backgroundColor = Color.black; testCamera.cullingMask = 1 << 30;
        target = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32); testCamera.targetTexture = target;
        image = new Texture2D(256, 256, TextureFormat.RGB24, false); StartEffect();
    }
    private void StartEffect()
    {
        var kind = (DuelVfxKind)(index / 2); var element = (DuelVfxElement)(index % 2);
        effect = DuelVfx.Create(kind, element); effect.layer = 30;
        if (kind == DuelVfxKind.EnergyBeam) effect.transform.rotation = Quaternion.Euler(0, 90, 0);
        var graph = effect.GetComponent<VisualEffect>();
        if (graph == null || graph.visualEffectAsset == null) throw new Exception("VFX Graph unavailable: " + kind + " " + element);
        elapsed = 0;
    }
    private void Update()
    {
        try
        {
            elapsed += Time.unscaledDeltaTime; if (elapsed < .4f) return;
            testCamera.Render(); RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); image.Apply(); RenderTexture.active = null;
            int visible = image.GetPixels32().Count(c => c.r > 8 || c.g > 8 || c.b > 8);
            Debug.Log($"DUEL_VFX_GRAPH_RENDER {effect.name} pixels={visible}");
            if (visible < 5) throw new Exception("Graph produced no visible effect: " + effect.name);
            Destroy(effect); index++;
            if (index < 10) { StartEffect(); return; }
            if (DuelVfxGraphPlayCheck.issues != 0) throw new Exception("Console errors or warnings: " + DuelVfxGraphPlayCheck.issues);
            Debug.Log("DUEL_VFX_GRAPH_CHECK_PASSED"); EditorApplication.Exit(0);
        }
        catch (Exception ex) { DuelVfxGraphPlayCheck.Fail(ex); }
    }
}
