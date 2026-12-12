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
            // slot.value is declared as object; its real payload type lives on the slot property.
            var slotProperty = slot.GetType().GetProperty("property", Flags)?.GetValue(slot);
            var expected = slotProperty?.GetType().GetProperty("type", Flags)?.GetValue(slotProperty) as Type;
            var property = slot.GetType().GetProperty("value", Flags);
            if (value != null && expected != null && !expected.IsInstanceOfType(value))
            {
                var conversion = expected.GetMethods(Flags).FirstOrDefault(method =>
                    method.Name == "op_Implicit" && method.ReturnType == expected &&
                    method.GetParameters().Length == 1 &&
                    method.GetParameters()[0].ParameterType.IsInstanceOfType(value));
                value = conversion != null ? conversion.Invoke(null, new[] { value }) : ConvertSlotValue(expected, value);
            }
            property.SetValue(slot, value);
            return;
        }
        throw new InvalidOperationException("Missing slot " + name + " on " + block.GetType().Name);
    }

    private static object ConvertSlotValue(Type expected, object value)
    {
        if (value is Vector3 vector && expected.Name == "Vector")
        {
            var boxed = Activator.CreateInstance(expected);
            expected.GetField("vector", Flags)?.SetValue(boxed, vector);
            return boxed;
        }
        if (value is Vector3 direction && expected.Name == "DirectionType")
        {
            var boxed = Activator.CreateInstance(expected);
            expected.GetField("direction", Flags)?.SetValue(boxed, direction);
            return boxed;
        }
        return value;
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
        SetAdditiveBlending(output);
        Add(output, New("UnityEditor.VFX.Block.Orient"));
        BindOutputTexture(output, kind);
        bool burst = kind == DuelVfxKind.ImpactBurst || kind == DuelVfxKind.NegationSparks;
        var rate = New(burst ? "UnityEditor.VFX.VFXSpawnerBurst" : "UnityEditor.VFX.VFXSpawnerConstantRate");
        Add(spawn, rate);
        Slot(rate, burst ? "Count" : "Rate", burst ? 220f : kind == DuelVfxKind.EnergyBeam ? 900f : 240f);
        Invoke(init, "SetSettingValue", "capacity", kind == DuelVfxKind.EnergyBeam ? (uint)2048 : (uint)1024);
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
        // HDR values above 1.0 are what the URP Bloom (threshold 1.0) sees.
        var tint = element == DuelVfxElement.Light ? new Vector3(4.5f, 3.4f, 1.2f) : new Vector3(2.2f, .7f, 4.8f);
        Attribute(init, "color", tint); Attribute(init, "lifetime", burst ? 1.1f : 1.5f);
        Attribute(init, "size", kind == DuelVfxKind.EnergyBeam ? .20f :
            kind == DuelVfxKind.ChargeOrb ? .12f :
            kind == DuelVfxKind.ImpactBurst ? .15f :
            kind == DuelVfxKind.SummonCircle ? 1.05f : .07f);
        if (kind == DuelVfxKind.EnergyBeam)
        {
            // Authored from the socket at z=0 to the target at z=+4; the track
            // executor scales local Z by distance / AuthoredBeamLength. The
            // particles stay inside that segment instead of flying past it.
            Attribute(init, "velocity", Vector3.zero);
        }
        else if (kind == DuelVfxKind.SummonCircle)
        {
            var velocity = New("UnityEditor.VFX.Block.VelocitySpherical"); Add(init, velocity);
            Slot(velocity, "Speed", .08f);
        }
        else
        {
            var velocity = New("UnityEditor.VFX.Block.VelocitySpherical"); Add(init, velocity);
            Slot(velocity, "Speed", kind == DuelVfxKind.ChargeOrb ? -.5f : kind == DuelVfxKind.NegationSparks ? 1.1f : kind == DuelVfxKind.SummonCircle ? .35f : 3.5f);
        }
        if (kind == DuelVfxKind.EnergyBeam)
        {
            var beamLength = ExposeFloat(graph, "BeamLength", 4f);
            var lifetime = New("UnityEditor.VFX.Block.SetAttribute");
            Invoke(lifetime, "SetSettingValue", "attribute", "lifetime");
            Add(init, lifetime);
            LinkSlot(beamLength, false, lifetime, true, "_Lifetime");
        }
        Invoke(graph, "UpdateSubAssets");
        extensions.GetMethod("WriteAssetWithSubAssets", Flags).Invoke(null, new[] { resource });
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }

    private static object ExposeFloat(object graph, string name, float value)
    {
        var parameter = New("UnityEditor.VFX.VFXParameter");
        parameter.GetType().GetMethod("Init", Flags).Invoke(parameter, new object[] { typeof(float) });
        parameter.GetType().GetField("m_ExposedName", Flags).SetValue(parameter, name);
        parameter.GetType().GetField("m_Exposed", Flags).SetValue(parameter, true);
        parameter.GetType().GetProperty("value", Flags).SetValue(parameter, value);
        Add(graph, parameter);
        return parameter;
    }

    private static void SetAdditiveBlending(object output)
    {
        var field = output.GetType().GetField("blendMode", Flags | BindingFlags.FlattenHierarchy);
        if (field == null) throw new InvalidOperationException("VFX output has no blendMode setting.");
        field.SetValue(output, System.Enum.ToObject(field.FieldType, 0));
    }

    private static void LinkSlot(object outputOwner, bool outputIsInput, object inputOwner, bool inputIsInput, string inputName)
    {
        var outputSlots = (IEnumerable)outputOwner.GetType().GetProperty(outputIsInput ? "inputSlots" : "outputSlots", Flags)
            .GetValue(outputOwner);
        object outputSlot = outputSlots.Cast<object>().First();
        var inputSlots = (IEnumerable)inputOwner.GetType().GetProperty(inputIsInput ? "inputSlots" : "outputSlots", Flags)
            .GetValue(inputOwner);
        object inputSlot = inputSlots.Cast<object>().First(slot =>
            (string)slot.GetType().GetProperty("name", Flags).GetValue(slot) == inputName);
        var link = outputSlot.GetType().GetMethod("Link", Flags);
        if (!(bool)link.Invoke(outputSlot, new[] { inputSlot, true }))
            throw new InvalidOperationException("Could not link BeamLength to " + inputName + ".");
    }

    private static void BindOutputTexture(object output, DuelVfxKind kind)
    {
        string name = kind == DuelVfxKind.EnergyBeam ? "BeamStreak" :
            kind == DuelVfxKind.SummonCircle ? "RuneCircle" : "SoftGlow";
        var texture = EnsureTexture(name);
        try { Slot(output, "mainTexture", texture); }
        catch (InvalidOperationException) { }
    }

    private static Texture2D EnsureTexture(string name)
    {
        string path = "Assets/Game/VFX/Resources/DuelVfx/" + name + ".png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        Texture2D source = name == "BeamStreak" ? DuelVfxTextures.BeamStreak :
            name == "RuneCircle" ? DuelVfxTextures.RuneCircle : DuelVfxTextures.SoftGlow;
        byte[] png = source.EncodeToPNG();
        System.IO.File.WriteAllBytes(path, png);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

}
