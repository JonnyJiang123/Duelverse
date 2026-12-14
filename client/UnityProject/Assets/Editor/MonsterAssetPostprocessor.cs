using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

public sealed class MonsterAssetPostprocessor : AssetPostprocessor
{
    public const string Root = "Assets/Game/Monsters/";
    public const string GroupName = "Duelverse Monsters";
    public static readonly string[] RequiredSockets = { "Socket_Root", "Socket_Chest", "Socket_Mouth", "Socket_Weapon", "Socket_Hit" };
    private static readonly HashSet<string> queued = new HashSet<string>(StringComparer.Ordinal);
    private static bool scheduled;

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Root, StringComparison.OrdinalIgnoreCase)) return;
        var importer = (TextureImporter)assetImporter;
        string lower = assetPath.ToLowerInvariant();
        string file = System.IO.Path.GetFileNameWithoutExtension(lower);
        bool template = file.StartsWith("template_", StringComparison.Ordinal);
        bool normal = file.Contains("normal") || file.EndsWith("_n", StringComparison.Ordinal);
        bool mask = file.Contains("mask") || file.Contains("metallic") || file.Contains("roughness") ||
                    file.Contains("occlusion") || file.EndsWith("_ao", StringComparison.Ordinal);
        int maxSize = normal || mask ? 256 : template ? 512 : 1024;
        importer.maxTextureSize = maxSize;
        importer.textureCompression = TextureImporterCompression.Compressed;
        importer.isReadable = false;
        foreach (string platform in new[] { "Standalone", "iPhone" })
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            if (settings.overridden && settings.maxTextureSize > maxSize)
            { settings.maxTextureSize = maxSize; importer.SetPlatformTextureSettings(settings); }
        }
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = maxSize;
        android.textureCompression = TextureImporterCompression.Compressed;
        android.compressionQuality = 50;
        android.format = template && !normal && !mask
            ? TextureImporterFormat.ASTC_8x8
            : TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
    }
    private static bool IsMonster(string path)
    {
        if (!path.StartsWith(Root, StringComparison.OrdinalIgnoreCase)) return false;
        string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return extension == ".fbx" || extension == ".glb" || extension == ".gltf" || extension == ".prefab";
    }
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        foreach (var path in deleted.Concat(movedFrom)) if (IsMonster(path)) MonsterImportAudit.instance.RemoveRecord(path);
        foreach (var path in imported.Concat(moved)) if (IsMonster(path)) queued.Add(path);
        if (queued.Count == 0 || scheduled) return;
        scheduled = true; EditorApplication.delayCall += ProcessQueue;
    }
    private static void ProcessQueue()
    {
        scheduled = false;
        var paths = queued.ToArray(); queued.Clear();
        var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        var group = EnsureGroup(settings);
        PurgePocEntries();
        foreach (string path in paths)
        {
            if (!System.IO.File.Exists(path)) continue;
            if (IsPoc(path))
            {
                string pocGuid = AssetDatabase.AssetPathToGUID(path);
                if (!string.IsNullOrEmpty(pocGuid) && settings.FindAssetEntry(pocGuid) != null)
                    settings.RemoveAssetEntry(pocGuid);
                continue;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var names = model == null ? new HashSet<string>() : new HashSet<string>(model.GetComponentsInChildren<Transform>(true).Select(t => t.name), StringComparer.Ordinal);
            var missing = RequiredSockets.Where(socket => !names.Contains(socket)).ToArray();
            MonsterImportAudit.instance.UpdateRecord(path, model != null, missing);
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid)) continue;
            var existing = settings.FindAssetEntry(guid);
            if (model == null || missing.Length != 0)
            {
                if (existing != null && existing.parentGroup == group) settings.RemoveAssetEntry(guid);
                continue;
            }
            // Respect an explicit user move to a different Addressables group.
            if (existing != null && existing.parentGroup != group) continue;
            var entry = settings.CreateOrMoveEntry(guid, group);
            string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
            string fileCode = System.IO.Path.GetFileNameWithoutExtension(path);
            if (extension == ".prefab" && uint.TryParse(fileCode,out _))
            {
                entry.address = "monster/" + fileCode;
                entry.SetLabel("duelverse-monster",true,true);
            }
            else entry.address = "monsters/" + path.Substring(Root.Length);
        }
        AssetDatabase.SaveAssets();
    }
    public static AddressableAssetGroup EnsureGroup(AddressableAssetSettings settings)
    {
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        return settings.FindGroup(GroupName) ?? settings.CreateGroup(GroupName, false, false, true, null,
            typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
    }
    private static bool IsPoc(string path)
        => path.IndexOf("/Monsters/PoC/", StringComparison.OrdinalIgnoreCase) >= 0;
    public static void PurgePocEntries()
    {
        var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
        if (settings == null) return;
        int removed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Game/Monsters/PoC" }))
            if (settings.FindAssetEntry(guid) != null) { settings.RemoveAssetEntry(guid); removed++; }
        if (removed > 0) { AssetDatabase.SaveAssets(); Debug.Log("MONSTER_POC_PURGED entries=" + removed); }
    }
    [MenuItem("Duelverse/Initialize Monster Addressables")]
    public static void Initialize()
    {
        var group = EnsureGroup(AddressableAssetSettingsDefaultObject.GetSettings(true));
        PurgePocEntries();
        AssetDatabase.SaveAssets(); Debug.Log("Monster Addressables group ready: " + group.Name);
    }
}
