using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;
using Duelverse.Presentation;

/// <summary>Builds original VFX Graph assets through the installed Unity editor graph API.</summary>
public static class DuelVfxGraphBuilder
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly EditorAssembly => AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Unity.VisualEffectGraph.Editor");
    private static Type TypeOf(string name) => EditorAssembly.GetType(name, true);
    private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethods(Flags).First(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(target, args);
    private static object New(string name) => ScriptableObject.CreateInstance(TypeOf(name));
    private static void Add(object parent, object child) => Invoke(parent, "AddChild", child, -1, true);
    private static void Link(object from, object to) => Invoke(from, "LinkTo", to, 0, 0);
    private static void Slot(object block, string name, object value)
    {
        var slots = (IEnumerable)block.GetType().GetProperty("inputSlots", Flags).GetValue(block);
        foreach (object slot in slots)
        {
            if ((string)slot.GetType().GetProperty("name", Flags).GetValue(slot) != name) continue;
            slot.GetType().GetProperty("value", Flags).SetValue(slot, value);
            return;
        }
        throw new InvalidOperationException("Missing slot " + name + " on " + block.GetType().Name);
    }
    public static void BuildProbe()
    {
        try {
            EnsureFallbackMaterial();
            foreach (DuelVfxKind kind in Enum.GetValues(typeof(DuelVfxKind)))
            foreach (DuelVfxElement element in Enum.GetValues(typeof(DuelVfxElement)))
                Build($"Assets/Game/VFX/Resources/DuelVfx/{kind}_{element}.vfx", kind, element);
            AssetDatabase.DeleteAsset("Assets/Game/VFX/GraphProbe.vfx");
            Debug.Log("DUEL_VFX_GRAPH_BUILD_OK"); EditorApplication.Exit(0); }
        catch (Exception ex) { Debug.LogError("DUEL_VFX_GRAPH_BUILD_FAILED " + ex); EditorApplication.Exit(1); }
    }
    private static void EnsureFallbackMaterial()
    {
        const string path = "Assets/Game/VFX/Resources/DuelVfx/FallbackMaterial.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) throw new InvalidOperationException("URP particle shader is unavailable");
        var material = new Material(shader);
        material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 1); material.SetFloat("_ZWrite", 0);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetOverrideTag("RenderType", "Transparent"); material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        AssetDatabase.CreateAsset(material, path); AssetDatabase.SaveAssets();
    }
    private static void Attribute(object init, string name, object value)
    {
        var block = New("UnityEditor.VFX.Block.SetAttribute");
        Invoke(block, "SetSettingValue", "attribute", name); Add(init, block);
        Slot(block, "_" + char.ToUpperInvariant(name[0]) + name.Substring(1), value);
    }
    private static void Build(string path, DuelVfxKind kind, DuelVfxElement element)
    {
        var utility = TypeOf("UnityEditor.VisualEffectAssetEditorUtility");
        var asset = (VisualEffectAsset)utility.GetMethod("CreateNewAsset", Flags).Invoke(null, new object[] { path });
        var resource = TypeOf("UnityEditor.VFX.VisualEffectObjectExtensions").GetMethod("GetOrCreateResource", Flags).Invoke(null, new object[] { asset });
        var extensions = TypeOf("UnityEditor.VFX.VisualEffectResourceExtensions");
        var graph = extensions.GetMethod("GetOrCreateGraph", Flags).Invoke(null, new[] { resource });
        var spawn = New("UnityEditor.VFX.VFXBasicSpawner");
        var init = New("UnityEditor.VFX.VFXBasicInitialize");
        var update = New("UnityEditor.VFX.VFXBasicUpdate");
        var output = New("UnityEditor.VFX.VFXPlanarPrimitiveOutput");
        Add(graph, spawn); Add(graph, init); Add(graph, update); Add(graph, output);
        Link(spawn, init); Link(init, update); Link(update, output);
        Add(output, New("UnityEditor.VFX.Block.Orient"));
        bool burst = kind == DuelVfxKind.ImpactBurst || kind == DuelVfxKind.NegationSparks;
        var rate = New(burst ? "UnityEditor.VFX.VFXSpawnerBurst" : "UnityEditor.VFX.VFXSpawnerConstantRate");
        Add(spawn, rate); Slot(rate, burst ? "Count" : "Rate", burst ? 200f : 180f);
        Invoke(init, "SetSettingValue", "capacity", (uint)512);
        var position = New("UnityEditor.VFX.Block.PositionShape");
        var shape = TypeOf("UnityEditor.VFX.Block.PositionShapeBase+Type");
        string shapeName = kind == DuelVfxKind.SummonCircle ? "Circle" : kind == DuelVfxKind.EnergyBeam ? "Line" : "Sphere";
        Invoke(position, "SetSettingValue", "shape", Enum.Parse(shape, shapeName)); Add(init, position);
        if (kind == DuelVfxKind.EnergyBeam)
        {
            var lineType = TypeOf("UnityEditor.VFX.Line"); var line = Activator.CreateInstance(lineType);
            lineType.GetField("start", Flags).SetValue(line, Vector3.zero);
            lineType.GetField("end", Flags).SetValue(line, Vector3.forward * 4f);
            Slot(position, "line", line);
        }
        var tint = element == DuelVfxElement.Light ? new Vector3(1f, .75f, .2f) : new Vector3(.55f, .12f, 1f);
        Attribute(init, "color", tint); Attribute(init, "lifetime", burst ? 1.1f : 1.5f);
        Attribute(init, "size", kind == DuelVfxKind.EnergyBeam ? .22f : kind == DuelVfxKind.ChargeOrb ? .12f : kind == DuelVfxKind.ImpactBurst ? .15f : .06f);
        if (kind != DuelVfxKind.EnergyBeam && kind != DuelVfxKind.SummonCircle)
        {
            var velocity = New("UnityEditor.VFX.Block.VelocitySpherical"); Add(init, velocity);
            Slot(velocity, "Speed", kind == DuelVfxKind.ChargeOrb ? -.5f : kind == DuelVfxKind.NegationSparks ? 1.1f : 3.5f);
        }
        Invoke(graph, "UpdateSubAssets");
        extensions.GetMethod("WriteAssetWithSubAssets", Flags).Invoke(null, new[] { resource });
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }
}
