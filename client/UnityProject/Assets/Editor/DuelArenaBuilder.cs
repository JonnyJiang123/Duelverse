using System;
using System.Collections.Generic;
using Duelverse.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class DuelArenaBuilder
{
    const string Root = "Assets/Game/Arena/";
    const string ScenePath = Root + "DuelArena.unity";
    const string LayoutPath = Root + "BoardLayoutConfig.asset";

    [MenuItem("Duelverse/Build Duel Arena")]
    public static void Build()
    {
        var layout = AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>(LayoutPath);
        if (layout == null) { layout = ScriptableObject.CreateInstance<BoardLayoutConfig>(); AssetDatabase.CreateAsset(layout, LayoutPath); }
        var slots = new List<BoardSlot>();
        for (int p = 0; p < 2; p++)
        {
            float sign = p == 0 ? 1 : -1;
            for (int i = 0; i < 5; i++)
            {
                Add(slots, BoardZone.Monster, p, i, sign * (-4.3f + 2.15f * i), 0, -2 * sign);
                Add(slots, BoardZone.SpellTrap, p, i, sign * (-4.3f + 2.15f * i), 0, -4.9f * sign);
            }
            Add(slots, BoardZone.Field, p, 0, -6.8f * sign, 0, -2 * sign);
            Add(slots, BoardZone.Deck, p, 0, 6.8f * sign, 0, -4.9f * sign);
            Add(slots, BoardZone.ExtraDeck, p, 0, -6.8f * sign, 0, -4.9f * sign);
            Add(slots, BoardZone.Graveyard, p, 0, 6.8f * sign, 0, -2 * sign);
            Add(slots, BoardZone.Banished, p, 0, 6.8f * sign, .05f, .2f * sign);
        }
        Add(slots, BoardZone.ExtraMonster, 0, 5, -2.15f, 0, 0);
        Add(slots, BoardZone.ExtraMonster, 0, 6, 2.15f, 0, 0);
        layout.SetSlots(slots); EditorUtility.SetDirty(layout);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var board = new GameObject("Duel Board");
        var baseMat = Material("ArenaBase", new Color(.045f, .075f, .12f));
        var slotMat = Material("ArenaSlot", new Color(.15f, .28f, .37f));
        var specialMat = Material("ArenaSpecial", new Color(.19f, .38f, .4f));
        Cube("Board Base", board.transform, new Vector3(0, -.32f, 0), new Vector3(15.8f, .6f, 12.4f), baseMat);
        for (int p = 0; p < 2; p++)
            Cube("Player " + p + " Platform", board.transform, new Vector3(0, -.15f, p == 0 ? -3.5f : 3.5f), new Vector3(15.2f, .26f, 5.3f), baseMat);
        foreach (var slot in slots)
        {
            var marker = Cube($"{slot.zone}_P{slot.player}_{slot.sequence}", board.transform,
                slot.position + Vector3.up * .025f, new Vector3(1.7f, .05f, 1.8f),
                slot.zone == BoardZone.ExtraMonster ? specialMat : slotMat);
            marker.transform.rotation = Quaternion.Euler(0, slot.yaw, 0);
        }
        var light = new GameObject("Sun").AddComponent<Light>(); light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50, -30, 0); light.intensity = 1.1f;
        var camera = new GameObject("Main Camera").AddComponent<Camera>(); camera.tag = "MainCamera";
        camera.transform.position = new Vector3(0, 15, -13); camera.transform.rotation = Quaternion.Euler(49, 0, 0);
        camera.clearFlags = CameraClearFlags.Skybox;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.48f, .51f, .58f);
        RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
        EditorSceneManager.SaveScene(scene, ScenePath); AssetDatabase.SaveAssets();
        Debug.Log("Duel arena generated with " + slots.Count + " physical slots.");
    }

    static void Add(List<BoardSlot> slots, BoardZone zone, int player, int sequence, float x, float y, float z)
        => slots.Add(new BoardSlot { zone = zone, player = player, sequence = sequence, position = new Vector3(x, y, z), yaw = player * 180 });
    static Material Material(string name, Color color)
    {
        var path = Root + name + ".mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.color = color; EditorUtility.SetDirty(mat); return mat;
    }
    static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = name; obj.transform.SetParent(parent);
        obj.transform.position = position; obj.transform.localScale = scale; obj.GetComponent<Renderer>().sharedMaterial = material;
        return obj;
    }
}
