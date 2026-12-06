using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PresentationArenaInstaller
{
    public static void Install()
    {
        try
        {
            var scene = EditorSceneManager.OpenScene("Assets/Game/Arena/DuelArena.unity", OpenSceneMode.Single);
            var factory = UnityEngine.Object.FindFirstObjectByType<MonsterVisualFactory>();
            if (factory == null) throw new Exception("Arena monster factory missing");
            var entries = new uint[] { 90000001, 90000002, 90000003, 90000004, 90000005, 90000009 }.Select(id =>
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Game/Monsters/AstralGenesis/{id}.prefab");
                if (prefab == null) throw new Exception("Missing monster prefab " + id);
                return new MonsterVisualFactory.MonsterEntry { cardCode = id, prefab = prefab };
            }).ToArray();
            factory.ConfigureMonsters(entries); EditorUtility.SetDirty(factory);
            var camera = Camera.main;
            if (camera == null) throw new Exception("Arena main camera missing");
            if (camera.GetComponent<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Failed to save arena scene");
            Debug.Log("PRESENTATION_ARENA_INSTALL_OK"); EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogError("PRESENTATION_ARENA_INSTALL_FAILED " + ex); EditorApplication.Exit(1); }
    }
}
