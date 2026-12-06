using System;
using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.Presentation
{
    /// <summary>Creates presentation objects only; card identity and visibility are supplied by the caller.</summary>
    public sealed class MonsterVisualFactory : MonoBehaviour
    {
        private static readonly Dictionary<int, Material> gpuCompatibleMaterials = new Dictionary<int, Material>();
        [Serializable] public sealed class MonsterEntry { public uint cardCode; public GameObject prefab; }
        [SerializeField] private GameObject hologramPrefab;
        [SerializeField] private MonsterEntry[] monsterPrefabs = Array.Empty<MonsterEntry>();

        public GameObject Create(uint cardId, Transform parent, GameObject templatePrefab = null, Texture cardFace = null)
        {
            var prefab = templatePrefab != null ? templatePrefab : hologramPrefab;
            if (prefab == null) throw new InvalidOperationException("A hologram fallback prefab is required.");
            var instance = Instantiate(prefab, parent);
            instance.name = "CardVisual_" + cardId;
            var hologram = instance.GetComponent<HologramCardVisual>();
            if (hologram != null) hologram.SetCard(cardId, cardFace);
            return instance;
        }

        public GameObject CreateMonster(uint cardId, Transform parent)
        {
            foreach (var entry in monsterPrefabs)
                if (entry != null && entry.cardCode == cardId && entry.prefab != null)
                {
                    var result = Instantiate(entry.prefab, parent);
                    result.name = "Monster_" + cardId;
                    ReplaceGltfShaderGraphMaterials(result);
                    return result;
                }
            return null;
        }
        private static void ReplaceGltfShaderGraphMaterials(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int index = 0; index < materials.Length; index++)
                {
                    var source = materials[index];
                    if (source == null || source.shader == null ||
                        !source.shader.name.StartsWith("Shader Graphs/glTF-", StringComparison.Ordinal))
                        continue;
                    materials[index] = GetGpuCompatibleMaterial(source);
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }
        private static Material GetGpuCompatibleMaterial(Material source)
        {
            int key = source.GetInstanceID();
            if (gpuCompatibleMaterials.TryGetValue(key, out Material cached) && cached != null)
                return cached;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader is required for monster rendering.");
            var material = new Material(shader)
            {
                name = source.name + " (GPU instanced)",
                enableInstancing = true
            };
            CopyTexture(source, material, "baseColorTexture", "_BaseMap");
            CopyTexture(source, material, "normalTexture", "_BumpMap");
            CopyTexture(source, material, "emissiveTexture", "_EmissionMap");
            CopyTexture(source, material, "occlusionTexture", "_OcclusionMap");
            CopyTexture(source, material, "metallicRoughnessTexture", "_MetallicGlossMap");
            CopyColor(source, material, "baseColorFactor", "_BaseColor");
            CopyColor(source, material, "emissiveFactor", "_EmissionColor");
            CopyFloat(source, material, "metallicFactor", "_Metallic");
            if (source.HasProperty("roughnessFactor"))
                material.SetFloat("_Smoothness", 1f - Mathf.Clamp01(source.GetFloat("roughnessFactor")));
            if (source.HasProperty("occlusionTexture_strength"))
                material.SetFloat("_OcclusionStrength", source.GetFloat("occlusionTexture_strength"));
            gpuCompatibleMaterials[key] = material;
            return material;
        }
        private static void CopyTexture(Material source, Material target, string sourceName, string targetName)
        {
            if (!source.HasProperty(sourceName) || !target.HasProperty(targetName)) return;
            var texture = source.GetTexture(sourceName);
            if (texture == null) return;
            target.SetTexture(targetName, texture);
            target.SetTextureScale(targetName, source.GetTextureScale(sourceName));
            target.SetTextureOffset(targetName, source.GetTextureOffset(sourceName));
        }
        private static void CopyColor(Material source, Material target, string sourceName, string targetName)
        {
            if (source.HasProperty(sourceName) && target.HasProperty(targetName))
                target.SetColor(targetName, source.GetColor(sourceName));
        }
        private static void CopyFloat(Material source, Material target, string sourceName, string targetName)
        {
            if (source.HasProperty(sourceName) && target.HasProperty(targetName))
                target.SetFloat(targetName, source.GetFloat(sourceName));
        }
        public void ConfigureMonsters(MonsterEntry[] entries) { monsterPrefabs = entries ?? Array.Empty<MonsterEntry>(); }
        public void Configure(GameObject fallback) { hologramPrefab = fallback; }
    }
}
