using System;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Validates that the shipped monster prefabs are real Addressables entries.</summary>
public static class AddressablesAudit
{
    private static readonly uint[] RequiredIds = { 90000001, 90000002, 90000003, 90000004, 90000005, 90000009 };

    public static void Run()
    {
        try
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) throw new InvalidOperationException("Addressables settings are missing.");
            var group = settings.FindGroup("Duelverse Monsters");
            if (group == null) throw new InvalidOperationException("Duelverse Monsters group is missing.");
            var entries = group.entries.ToArray();
            if (entries.Length < RequiredIds.Length)
                throw new InvalidOperationException("Duelverse Monsters has only " + entries.Length + " entries.");
            foreach (uint id in RequiredIds)
            {
                string expected = "monster/" + id;
                var entry = entries.FirstOrDefault(value => value != null && value.address == expected);
                if (entry == null) throw new InvalidOperationException("Missing Addressables key " + expected);
                string path = AssetDatabase.GUIDToAssetPath(entry.guid);
                if (string.IsNullOrEmpty(path) || !path.EndsWith("/" + id + ".prefab", StringComparison.Ordinal))
                    throw new InvalidOperationException(expected + " points at " + path);
            }
            Debug.Log("ADDRESSABLES_AUDIT_PASSED entries=" + entries.Length);
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogError("ADDRESSABLES_AUDIT_FAILED " + ex);
            EditorApplication.Exit(1);
        }
    }
}
