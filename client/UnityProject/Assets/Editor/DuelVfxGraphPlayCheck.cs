using System;
using System.IO;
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
        ValidateBeamTexture();
        testCamera = new GameObject("VFX camera").AddComponent<Camera>();
        testCamera.transform.position = new Vector3(0, 0, -10); testCamera.orthographic = true; testCamera.orthographicSize = 4;
        testCamera.clearFlags = CameraClearFlags.SolidColor; testCamera.backgroundColor = Color.black; testCamera.cullingMask = 1 << 30;
        target = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32); testCamera.targetTexture = target;
        image = new Texture2D(256, 256, TextureFormat.RGB24, false); StartEffect();
    }
    private void StartEffect()
    {
        var kind = (DuelVfxKind)(index / 2); var element = (DuelVfxElement)(index % 2);
        var asset = Resources.Load<VisualEffectAsset>($"DuelVfx/{kind}_{element}");
        if (asset == null) throw new Exception("VFX Graph asset missing: " + kind + " " + element);
        // Graph-only instance: the fallback layer must not be able to satisfy
        // the pixel assertion on the authored asset's behalf.
        effect = new GameObject("Graph_" + kind + "_" + element);
        effect.layer = 30;
        if (kind == DuelVfxKind.EnergyBeam)
        {
            effect.transform.rotation = Quaternion.Euler(0, 90, 0);
            effect.transform.position = new Vector3(-2f,0f,0f);
        }
        var graph = effect.AddComponent<VisualEffect>();
        graph.visualEffectAsset = asset;
        graph.Play();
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
            if (visible < 400) throw new Exception("Graph produced fewer than 400 visible pixels: " + effect.name + " = " + visible);
            if (effect.name.StartsWith("Graph_EnergyBeam", StringComparison.Ordinal))
            {
                var pixels=image.GetPixels32();
                int first=int.MaxValue,last=-1,hits=0;
                for(int x=0;x<256;x++)
                {
                    bool column=false;
                    for(int y=0;y<256;y++)
                    {
                        var c=pixels[y*256+x];
                        if(c.r>20 || c.g>20 || c.b>20){column=true;break;}
                    }
                    if(column){first=Math.Min(first,x);last=Math.Max(last,x);hits++;}
                }
                float coverage=last<0?0f:hits/(float)(last-first+1);
                Debug.Log($"DUEL_VFX_BEAM_CONTINUITY span={first}..{last} coverage={coverage:F3}");
                if(coverage<.85f) throw new Exception("Energy beam is a broken barcode: coverage="+coverage);
            }
            Destroy(effect); index++;
            if (index < 10) { StartEffect(); return; }
            if (DuelVfxGraphPlayCheck.issues != 0) throw new Exception("Console errors or warnings: " + DuelVfxGraphPlayCheck.issues);
            Debug.Log("DUEL_VFX_GRAPH_CHECK_PASSED"); EditorApplication.Exit(0);
        }
        catch (Exception ex) { DuelVfxGraphPlayCheck.Fail(ex); }
    }

    private static void ValidateBeamTexture()
    {
        string path=Path.Combine(Application.dataPath,"Game/VFX/Resources/DuelVfx/BeamStreak.png");
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        texture.LoadImage(File.ReadAllBytes(path));
        var pixels=texture.GetPixels32();
        foreach(var pixel in pixels)
            if(pixel.a>8 && (pixel.r<245 || pixel.g<245 || pixel.b<245))
                throw new Exception("BeamStreak contains a dark RGB halo under non-zero alpha.");
        int opaque=pixels.Count(pixel=>pixel.a>128);
        if(opaque<1000) throw new Exception("BeamStreak is too small or empty: "+opaque);
        UnityEngine.Object.Destroy(texture);
    }
}
