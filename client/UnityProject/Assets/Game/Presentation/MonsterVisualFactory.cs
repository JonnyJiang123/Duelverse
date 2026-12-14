using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Duelverse.Presentation
{
    /// <summary>Creates presentation objects only; card identity and visibility are supplied by the caller.</summary>
    public sealed class MonsterVisualFactory : MonoBehaviour
    {
        private static readonly Dictionary<(string Source, uint CardId), Material> gpuCompatibleMaterials =
            new Dictionary<(string Source, uint CardId), Material>();
        private static Material toonTemplate;
        private static MonsterGalleryCatalog galleryCatalog;
        private readonly Dictionary<GameObject,AsyncOperationHandle<GameObject>> addressableInstances =
            new Dictionary<GameObject,AsyncOperationHandle<GameObject>>();
        public static int ActiveAddressableMonsterHandles { get; private set; }
        public static int PeakActiveAddressableHandles { get; private set; }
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
                    PrepareMonsterInstance(result, cardId);
                    return result;
                }
            var catalogPrefab = FindCatalogPrefab(cardId);
            if (catalogPrefab != null)
            {
                var result = Instantiate(catalogPrefab, parent);
                result.name = "Monster_" + cardId;
                PrepareMonsterInstance(result, cardId);
                return result;
            }
            return null;
        }
        public void CreateMonsterAsync(uint cardId, Transform parent, Action<GameObject> onReady)
        {
            if(cardId==0){onReady?.Invoke(null);return;}
            PruneDestroyedInstances();
            string key="monster/"+cardId;
            // Resolve the key first: a missing Addressables catalogue key otherwise raises an
            // InvalidKeyException that Unity records as a console error before we can fall back.
            AsyncOperationHandle<IList<UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation>> locations;
            try { locations=Addressables.LoadResourceLocationsAsync(key); }
            catch(Exception)
            {
                Fallback(cardId,parent,onReady);return;
            }
            locations.Completed += locationOperation =>
            {
                bool present=locationOperation.Status==AsyncOperationStatus.Succeeded &&
                    locationOperation.Result!=null && locationOperation.Result.Count>0;
                if(locations.IsValid())Addressables.Release(locations);
                if(!present)
                {
                    Fallback(cardId,parent,onReady);return;
                }
                AsyncOperationHandle<GameObject> handle;
                try { handle=Addressables.InstantiateAsync(key,parent); }
                catch(Exception)
                {
                    Fallback(cardId,parent,onReady);return;
                }
                handle.Completed += operation =>
                {
                    if(operation.Status==AsyncOperationStatus.Succeeded && operation.Result!=null)
                    {
                        if(parent==null)
                        {
                            if(handle.IsValid())Addressables.ReleaseInstance(handle);
                            onReady?.Invoke(null);return;
                        }
                        operation.Result.name="Monster_"+cardId;
                        PrepareMonsterInstance(operation.Result, cardId);
                        addressableInstances[operation.Result]=handle;
                        ActiveAddressableMonsterHandles=addressableInstances.Count;
                        PeakActiveAddressableHandles=Math.Max(PeakActiveAddressableHandles,ActiveAddressableMonsterHandles);
                        onReady?.Invoke(operation.Result);
                        return;
                    }
                    if(handle.IsValid())Addressables.ReleaseInstance(handle);
                    Fallback(cardId,parent,onReady);
                };
            };
        }

        /// <summary>True when this card has a 3D source, including while its
        /// Addressables instance is still streaming in.</summary>
        public bool HasMonster(uint cardId)
        {
            if (cardId == 0) return false;
            foreach (var entry in monsterPrefabs)
                if (entry != null && entry.cardCode == cardId && entry.prefab != null) return true;
            return FindCatalogPrefab(cardId) != null;
        }

        private void Fallback(uint cardId,Transform parent,Action<GameObject> onReady)
        {
            if(parent==null){onReady?.Invoke(null);return;}
            onReady?.Invoke(CreateMonster(cardId,parent));
        }
        private static GameObject FindCatalogPrefab(uint cardId)
        {
            if (galleryCatalog == null) galleryCatalog = Resources.Load<MonsterGalleryCatalog>("MonsterGalleryCatalog");
            if (galleryCatalog == null) return null;
            foreach (var entry in galleryCatalog.Entries)
                if (entry != null && entry.cardCode == cardId && entry.prefab != null)
                    return entry.prefab;
            return null;
        }
        private void PruneDestroyedInstances()
        {
            List<GameObject> destroyed = null;
            foreach (var pair in addressableInstances)
                if (pair.Key == null) (destroyed ??= new List<GameObject>()).Add(pair.Key);
            if (destroyed == null) return;
            foreach (var instance in destroyed) addressableInstances.Remove(instance);
            ActiveAddressableMonsterHandles = addressableInstances.Count;
        }
        /// <summary>Releases every Addressables monster instance owned by this factory.</summary>
        public void ReleaseAll()
        {
            var handles = new List<AsyncOperationHandle<GameObject>>(addressableInstances.Values);
            addressableInstances.Clear();
            foreach (var handle in handles)
                if (handle.IsValid()) Addressables.ReleaseInstance(handle);
            ActiveAddressableMonsterHandles = 0;
        }
        public void ReleaseMonster(GameObject monster)
        {
            if(monster==null)return;
            if(addressableInstances.TryGetValue(monster,out var handle))
            {
                addressableInstances.Remove(monster);
                if(handle.IsValid())Addressables.ReleaseInstance(handle);
                ActiveAddressableMonsterHandles=addressableInstances.Count;
            }
            else Destroy(monster);
        }
        /// <summary>
        /// Applies the Player-safe toon/Lit material set and disables GPU-driven
        /// rendering for legacy shader graphs. Shared by arena and lobby previews
        /// so raw catalog prefabs do not render black in shipped builds.
        /// </summary>
        public static void PreparePreviewModel(GameObject root)
        {
            if (root == null) return;
            PrepareMonsterInstance(root, 0);
            var gpuDriven = typeof(Renderer).GetProperty(
                "allowGPUDrivenRendering",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                gpuDriven?.SetValue(renderer, false);
        }

        private static void PrepareMonsterInstance(GameObject root, uint cardId)
        {
            ReplaceGltfShaderGraphMaterials(root, cardId);
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                // Off-screen monsters keep their animation state but stop rebuilding
                // skeleton transforms, keeping the ten-duel gate CPU-bound only on
                // visible cast members.
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            }
        }

        private static void ReplaceGltfShaderGraphMaterials(GameObject root, uint cardId)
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
                    materials[index] = GetGpuCompatibleMaterial(source, cardId);
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }
        private static Material GetGpuCompatibleMaterial(Material source, uint cardId)
        {
            // Cache by stable source-material name instead of instance ID:
            // every Instantiate of a catalog prefab creates a fresh material
            // instance ID, so instance-ID keys would grow the process-wide
            // cache on every lobby preview rebuild.
            var key = (source.name, cardId);
            if (gpuCompatibleMaterials.TryGetValue(key, out Material cached) && cached != null)
                return cached;
            if (toonTemplate == null) toonTemplate = Resources.Load<Material>("DuelverseToon");
            Material material;
            if (toonTemplate != null && toonTemplate.shader != null)
            {
                material = new Material(toonTemplate)
                {
                    name = source.name + " (toon)",
                    enableInstancing = true
                };
                material.SetFloat("_Dissolve", 0f);
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader is required for monster rendering.");
                material = new Material(shader)
                {
                    name = source.name + " (GPU instanced)",
                    enableInstancing = true
                };
            }
            CopyTexture(source, material, "baseColorTexture", "_BaseMap");
            CopyTexture(source, material, "normalTexture", "_BumpMap");
            CopyTexture(source, material, "emissiveTexture", "_EmissionMap");
            CopyTexture(source, material, "occlusionTexture", "_OcclusionMap");
            CopyTexture(source, material, "metallicRoughnessTexture", "_MetallicGlossMap");
            CopyColor(source, material, "baseColorFactor", "_BaseColor");
            CopyColor(source, material, "emissiveFactor", "_EmissionColor");
            CopyFloat(source, material, "metallicFactor", "_Metallic");
            CopyFloat(source, material, "normalTexture_scale", "_BumpScale");
            if (material.HasProperty("_EdgeColor") && cardId != 0)
            {
                uint hash = cardId * 2654435761u;
                material.SetColor("_EdgeColor", Color.HSVToRGB((hash % 360u) / 360f, .72f, 1f));
                if (material.HasProperty("_RimStrength")) material.SetFloat("_RimStrength", .9f);
            }
            if (source.HasProperty("roughnessFactor"))
                material.SetFloat("_Smoothness", 1f - Mathf.Clamp01(source.GetFloat("roughnessFactor")));
            if (source.HasProperty("occlusionTexture_strength"))
                material.SetFloat("_OcclusionStrength", source.GetFloat("occlusionTexture_strength"));
            gpuCompatibleMaterials[key] = material;
            return material;
        }

        private void OnDestroy()
        {
            ReleaseAll();
            // The toon material cache is process-wide: lobby previews and the
            // gallery reuse it across scenes. Destroying it from one arena
            // instance left returning lobby models with pink missing materials.
            // Unity releases these objects when the application exits; a fresh
            // Play Mode session resets the cache below.
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCaches()
        {
            gpuCompatibleMaterials.Clear();
            toonTemplate = null;
            galleryCatalog = null;
            ActiveAddressableMonsterHandles = 0;
            PeakActiveAddressableHandles = 0;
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
