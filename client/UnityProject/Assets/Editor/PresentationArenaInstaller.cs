using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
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
            RegisterAddressables(entries);
            // The serialized list remains only as an emergency fallback. Runtime
            // monster creation always tries Addressables first.
            factory.ConfigureMonsters(entries); EditorUtility.SetDirty(factory);
            var camera = Camera.main;
            if (camera == null) throw new Exception("Arena main camera missing");
            if (camera.GetComponent<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Failed to save arena scene");
            Debug.Log("PRESENTATION_ARENA_INSTALL_OK"); EditorApplication.Exit(0);
        }
        catch (Exception ex) { Debug.LogError("PRESENTATION_ARENA_INSTALL_FAILED " + ex); EditorApplication.Exit(1); }
    }

    private static void RegisterAddressables(MonsterVisualFactory.MonsterEntry[] entries)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new Exception("Addressables settings are missing.");
        var group = settings.FindGroup("Duelverse Monsters") ??
            settings.CreateGroup("Duelverse Monsters", false, false, false, null, typeof(UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema));
        foreach (var entry in entries)
        {
            string path = AssetDatabase.GetAssetPath(entry.prefab);
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid)) throw new Exception("Prefab has no GUID: " + path);
            var addressable = settings.CreateOrMoveEntry(guid, group, false, false);
            if (addressable == null) throw new Exception("Could not register " + path);
            addressable.address = "monster/" + entry.cardCode;
        }
        settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryAdded, group, true, true);
        AssetDatabase.SaveAssets();
    }
}
