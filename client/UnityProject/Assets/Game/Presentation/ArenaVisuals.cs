using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Duelverse.Presentation
{
    /// <summary>Runtime art pass: HDR bloom, emissive board trim and an astral backdrop.</summary>
    public sealed class ArenaVisuals : MonoBehaviour
    {
        private GameObject postObject;
        private bool applied;
        private readonly List<Mesh> ownedMeshes = new List<Mesh>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private VolumeProfile ownedProfile;
        private Material skyboxMaterial;
        private Vector3 cameraHomePosition;
        private Quaternion cameraHomeRotation;
        private bool cameraHomeCaptured;

        private void Awake() => Apply();

        public void Apply()
        {
            if (applied) return;
            applied = true;
            ConfigureCamera();
            ConfigurePostProcessing();
            var slotMaterial = ConfigureBoardMaterials();
            MergeStaticSlots(slotMaterial);
            CreateBackdrop();
        }

        private static void ConfigureCamera()
        {
            var camera = Camera.main;
            if (camera == null) return;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.fieldOfView = 42f;
            if (camera.GetComponent<UniversalAdditionalCameraData>() is { } data)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
        }

        /// <summary>Mirrors the main camera for seat 1 so each player always
        /// sees their own half at the bottom of the screen.</summary>
        public void SetViewerSeat(int seat)
        {
            var camera = Camera.main;
            if (camera == null) return;
            if (!cameraHomeCaptured)
            {
                cameraHomePosition = camera.transform.position;
                cameraHomeRotation = camera.transform.rotation;
                cameraHomeCaptured = true;
            }
            if (seat == 1)
            {
                camera.transform.position = new Vector3(cameraHomePosition.x, cameraHomePosition.y, -cameraHomePosition.z);
                Vector3 euler = cameraHomeRotation.eulerAngles;
                camera.transform.rotation = Quaternion.Euler(euler.x, euler.y + 180f, euler.z);
            }
            else
            {
                camera.transform.SetPositionAndRotation(cameraHomePosition, cameraHomeRotation);
            }
        }

        private void ConfigurePostProcessing()
        {
            if (postObject != null) return;
            postObject = new GameObject("Arena Post Processing");
            postObject.transform.SetParent(transform,false);
            var volume = postObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Duelverse Arena Profile";
            ownedProfile = profile;
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1f);
            bloom.intensity.Override(.85f);
            bloom.scatter.Override(.68f);
            bloom.tint.Override(new Color(1f,.86f,.6f));
            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(.18f);
            vignette.smoothness.Override(.35f);
            volume.sharedProfile = profile;
        }

        private Material ConfigureBoardMaterials()
        {
            // One shared slot material and one shared platform material keep the
            // SRP Batcher state low. Per-renderer instances multiplied batches
            // and duplicated GPU resources without adding visual variety.
            Material slotMaterial = null;
            Material platformMaterial = null;
            foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                string name = renderer.gameObject.name;
                if (name != "Board Base" && name != "Player 0 Platform" && name != "Player 1 Platform" &&
                    !name.StartsWith("Monster_P") && !name.StartsWith("SpellTrap_P") &&
                    !name.StartsWith("ExtraMonster_P") && !name.StartsWith("Field_P")) continue;
                bool slot = name != "Board Base" && !name.StartsWith("Player");
                if (slot)
                {
                    if (slotMaterial == null) slotMaterial = CreateArenaMaterial("Arena Slot", true);
                    if (slotMaterial != null) renderer.sharedMaterial = slotMaterial;
                    continue;
                }
                if (platformMaterial == null) platformMaterial = CreateArenaMaterial("Arena Platform", false);
                if (platformMaterial != null) renderer.sharedMaterial = platformMaterial;
            }
            return slotMaterial;
        }

        private void MergeStaticSlots(Material slotMaterial)
        {
            if (slotMaterial == null) return;
            // Thirty-two identical slot cubes cost thirty-two submissions. They are
            // immutable arena geometry, so merge them into one draw while the
            // original colliders stay in place for raycasts and layout checks.
            var filters = FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(filter => filter.sharedMesh != null && IsSlotName(filter.gameObject.name) &&
                    filter.GetComponent<Renderer>() != null)
                .ToArray();
            if (filters.Length < 8) return;
            var combines = new CombineInstance[filters.Length];
            for (int index = 0; index < filters.Length; index++)
            {
                combines[index] = new CombineInstance
                {
                    mesh = filters[index].sharedMesh,
                    transform = filters[index].transform.localToWorldMatrix
                };
            }
            var merged = new Mesh { name = "Arena Slots (merged)" };
            merged.indexFormat = IndexFormat.UInt32;
            merged.CombineMeshes(combines, true, true);
            ownedMeshes.Add(merged);
            var mergedObject = new GameObject("Arena Slots (merged)");
            mergedObject.transform.SetParent(transform);
            mergedObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            mergedObject.transform.localScale = Vector3.one;
            mergedObject.AddComponent<MeshFilter>().sharedMesh = merged;
            var mergedRenderer = mergedObject.AddComponent<MeshRenderer>();
            mergedRenderer.sharedMaterial = slotMaterial;
            mergedRenderer.shadowCastingMode = ShadowCastingMode.Off;
            mergedRenderer.receiveShadows = false;
            foreach (var filter in filters)
                filter.GetComponent<Renderer>().enabled = false;
        }

        private static bool IsSlotName(string name) =>
            name.StartsWith("Monster_P") || name.StartsWith("SpellTrap_P") ||
            name.StartsWith("ExtraMonster_P") || name.StartsWith("Field_P");

        private Material CreateArenaMaterial(string materialName, bool slot)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;
            var material = new Material(shader)
            {
                name = materialName + " (Arena HDR)",
                enableInstancing = true
            };
            ownedMaterials.Add(material);
            material.SetColor("_BaseColor",slot ? new Color(.045f,.16f,.22f) : new Color(.014f,.03f,.07f));
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor",slot ? new Color(.04f,.38f,.55f) : new Color(.01f,.05f,.14f));
            return material;
        }

        private void CreateBackdrop()
        {
            if (transform.Find("Astral Backdrop") != null) return;
            var root = new GameObject("Astral Backdrop");
            root.transform.SetParent(transform,false);
            // A procedural nebula/star dome replaces the near-black procedural
            // ground hemisphere that dominated the top-down camera view.
            var skyShader = Shader.Find("Duelverse/AstralSky") ?? Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                skyboxMaterial = new Material(skyShader) { name = "Astral Skybox" };
                ownedMaterials.Add(skyboxMaterial);
                if (skyboxMaterial.HasProperty("_ZenithColor"))
                {
                    skyboxMaterial.SetColor("_ZenithColor", new Color(.025f,.045f,.14f));
                    skyboxMaterial.SetColor("_HorizonColor", new Color(.08f,.11f,.28f));
                    skyboxMaterial.SetColor("_GroundColor", new Color(.015f,.025f,.07f));
                    skyboxMaterial.SetFloat("_StarIntensity", 1.35f);
                }
                else
                {
                    skyboxMaterial.SetColor("_SkyTint", new Color(.04f,.06f,.16f));
                    skyboxMaterial.SetColor("_GroundColor", new Color(.025f,.04f,.11f));
                    skyboxMaterial.SetFloat("_AtmosphereThickness", .8f);
                    skyboxMaterial.SetFloat("_Exposure", 1.2f);
                }
                RenderSettings.skybox = skyboxMaterial;
            }
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            var trimMaterial = new Material(shader) { name = "Astral Board Trim" };
            ownedMaterials.Add(trimMaterial);
            trimMaterial.SetColor("_BaseColor",new Color(.02f,.35f,.5f));
            trimMaterial.EnableKeyword("_EMISSION");
            trimMaterial.SetColor("_EmissionColor",new Color(.2f,2.2f,3.4f));
            CreateStrip(root.transform,"North Trim",new Vector3(0,-.015f,6.15f),new Vector3(15.9f,.035f,.09f),trimMaterial);
            CreateStrip(root.transform,"South Trim",new Vector3(0,-.015f,-6.15f),new Vector3(15.9f,.035f,.09f),trimMaterial);
            CreateStrip(root.transform,"East Trim",new Vector3(7.92f,-.015f,0),new Vector3(.09f,.035f,12.3f),trimMaterial);
            CreateStrip(root.transform,"West Trim",new Vector3(-7.92f,-.015f,0),new Vector3(.09f,.035f,12.3f),trimMaterial);
            MergeTrim(root.transform, trimMaterial);
        }

        private void MergeTrim(Transform root, Material trimMaterial)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.gameObject.name.EndsWith("Trim", System.StringComparison.Ordinal))
                .ToArray();
            if (filters.Length < 2) return;
            var combines = new CombineInstance[filters.Length];
            for (int index = 0; index < filters.Length; index++)
                combines[index] = new CombineInstance
                {
                    mesh = filters[index].sharedMesh,
                    transform = filters[index].transform.localToWorldMatrix
                };
            var merged = new Mesh { name = "Astral Board Trim (merged)" };
            merged.CombineMeshes(combines, true, true);
            ownedMeshes.Add(merged);
            var mergedObject = new GameObject("Astral Board Trim (merged)");
            mergedObject.transform.SetParent(root);
            mergedObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            mergedObject.transform.localScale = Vector3.one;
            mergedObject.AddComponent<MeshFilter>().sharedMesh = merged;
            var renderer = mergedObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = trimMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            foreach (var filter in filters) filter.GetComponent<Renderer>().enabled = false;
        }

        private static void CreateStrip(Transform parent,string name,Vector3 position,Vector3 scale,Material material)
        {
            var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = name; strip.transform.SetParent(parent,false);
            strip.transform.position = position; strip.transform.localScale = scale;
            Destroy(strip.GetComponent<Collider>());
            strip.GetComponent<MeshRenderer>().sharedMaterial = material;
            strip.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void OnDestroy()
        {
            if (skyboxMaterial != null && RenderSettings.skybox == skyboxMaterial) RenderSettings.skybox = null;
            skyboxMaterial = null;
            foreach (var mesh in ownedMeshes) if (mesh != null) Destroy(mesh);
            ownedMeshes.Clear();
            foreach (var material in ownedMaterials) if (material != null) Destroy(material);
            ownedMaterials.Clear();
            if (postObject != null) Destroy(postObject);
            postObject = null;
            if (ownedProfile != null) Destroy(ownedProfile);
            ownedProfile = null;
        }
    }
}
