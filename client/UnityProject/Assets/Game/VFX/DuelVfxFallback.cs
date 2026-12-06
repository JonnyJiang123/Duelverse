using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace Duelverse.Presentation
{
    public enum DuelVfxKind { SummonCircle, ChargeOrb, EnergyBeam, ImpactBurst, NegationSparks }
    public enum DuelVfxElement { Light, Dark }

    /// <summary>Shuriken fallback for platforms where VFX Graph is unavailable.</summary>
    public sealed class DuelVfxFallback : MonoBehaviour
    {
        public const int MaxParticlesPerEffect = 2500;
        private static readonly PropertyInfo GpuDrivenRenderingProperty = typeof(Renderer).GetProperty(
            "allowGPUDrivenRendering", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static Material sharedMaterial;
        private static Mesh sharedQuad;
        private static Mesh sharedBeam;
        private static readonly List<DuelVfxFallback> activeInstances = new List<DuelVfxFallback>();
        // 10 visible stress effects need at most ~1,800 quad matrices; 4,096
        // keeps headroom for the 40-effect diagnostic while cutting the static
        // matrix arena from 2 MiB to 1 MiB.
        private static readonly Matrix4x4[] quadLightMatrices = new Matrix4x4[4096];
        private static readonly Matrix4x4[] quadDarkMatrices = new Matrix4x4[4096];
        private static readonly Matrix4x4[] beamLightMatrices = new Matrix4x4[4096];
        private static readonly Matrix4x4[] beamDarkMatrices = new Matrix4x4[4096];
        private static readonly Matrix4x4[] drawScratch = new Matrix4x4[1023];
        private static MaterialPropertyBlock instanceProperties;
        private DuelVfxKind instancedKind;
        private DuelVfxElement instancedElement;
        private float instancedStartedAt;
        private int instancedParticleCount;
        private bool instancedMode;
        private bool active = true;

        public static DuelVfxFallback Create(DuelVfxKind kind, DuelVfxElement element, Transform parent = null)
        {
            if (!Enum.IsDefined(typeof(DuelVfxKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(DuelVfxElement), element)) throw new ArgumentOutOfRangeException(nameof(element));
            var obj = new GameObject("Fallback_" + kind + "_" + element);
            if (parent != null) obj.transform.SetParent(parent, false);
            var result = obj.AddComponent<DuelVfxFallback>();
            result.Build(kind, element);
            return result;
        }

        public void StopEffect(bool clear = false)
        {
            active = false;
            foreach (var system in GetComponentsInChildren<ParticleSystem>())
                system.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
        }

        private void Build(DuelVfxKind kind, DuelVfxElement element)
        {
            instancedKind = kind;
            instancedElement = element;
            instancedStartedAt = Time.time;
            if (kind == DuelVfxKind.SummonCircle || kind == DuelVfxKind.ImpactBurst)
                DuelVfxDecal.Create(kind,element,transform);
            if (!Application.isEditor)
            {
                instancedMode = true;
                instancedParticleCount = InstancedCount(kind);
                activeInstances.Add(this);
                if (instancedParticleCount > MaxParticlesPerEffect)
                    throw new InvalidOperationException("Instanced effect exceeds particle budget.");
                return;
            }
            var color = element == DuelVfxElement.Light ? new Color(1f, .82f, .25f, 1f) : new Color(.55f, .16f, 1f, 1f);
            switch (kind)
            {
                case DuelVfxKind.SummonCircle:
                    AddSystem("Circle", color, 480, true, 2f, 150f, .035f, .08f, ParticleSystemShapeType.Circle, 1.3f, false, true);
                    AddSystem("Rising glyphs", color, 220, true, 1.5f, 65f, .10f, .65f, ParticleSystemShapeType.Circle, 1.15f, false, true);
                    break;
                case DuelVfxKind.ChargeOrb:
                    AddSystem("Gathering energy", color, 420, true, 1.2f, 250f, .075f, -.9f, ParticleSystemShapeType.Sphere, .8f, false, false);
                    AddSystem("Orb core", color, 80, true, .35f, 70f, .45f, 0f, ParticleSystemShapeType.Sphere, .08f, false, false);
                    break;
                case DuelVfxKind.EnergyBeam:
                    AddSystem("Beam", color, 550, true, .55f, 650f, .15f, 11f, ParticleSystemShapeType.Cone, .06f, true, false);
                    AddSystem("Beam core", color, 180, true, .5f, 240f, .25f, 11f, ParticleSystemShapeType.Cone, .025f, true, false);
                    break;
                case DuelVfxKind.ImpactBurst:
                    AddSystem("Impact flash", color, 280, false, .75f, 220f, .16f, 3.7f, ParticleSystemShapeType.Sphere, .05f, false, false);
                    AddSystem("Impact fragments", color, 160, false, 1.15f, 120f, .08f, 6f, ParticleSystemShapeType.Sphere, .05f, true, false);
                    break;
                case DuelVfxKind.NegationSparks:
                    AddSystem("Dissipating sparks", color, 340, false, 1.15f, 250f, .09f, 2.1f, ParticleSystemShapeType.Sphere, .35f, true, false);
                    AddSystem("Fade motes", color, 120, false, 1.4f, 90f, .12f, .8f, ParticleSystemShapeType.Sphere, .4f, false, false);
                    break;
            }
            int capacity = 0;
            foreach (var system in GetComponentsInChildren<ParticleSystem>()) capacity += system.main.maxParticles;
            if (capacity > MaxParticlesPerEffect) throw new InvalidOperationException("Effect exceeds particle budget.");
        }

        private void Update()
        {
            if (!instancedMode || !active) return;
            activeInstances.RemoveAll(value => value == null || !value.active);
            if (activeInstances.Count == 0 || activeInstances[0] != this) return;
            RenderAllInstanced();
        }

        private void RenderAllInstanced()
        {
            int quadLightCount = 0, quadDarkCount = 0;
            int beamLightCount = 0, beamDarkCount = 0;
            Camera camera = Camera.main;
            Quaternion billboardRotation = camera == null ? Quaternion.identity : camera.transform.rotation;
            foreach (var effect in activeInstances)
            {
                effect.AppendInstances(billboardRotation, ref quadLightCount, ref quadDarkCount,
                    ref beamLightCount, ref beamDarkCount);
            }
            DrawInstances(GetQuadMesh(), new Color(1f, .82f, .25f, 1f),
                quadLightMatrices, quadLightCount);
            DrawInstances(GetQuadMesh(), new Color(.55f, .16f, 1f, 1f),
                quadDarkMatrices, quadDarkCount);
            DrawInstances(GetBeamMesh(), new Color(1f, .82f, .25f, 1f),
                beamLightMatrices, beamLightCount);
            DrawInstances(GetBeamMesh(), new Color(.55f, .16f, 1f, 1f),
                beamDarkMatrices, beamDarkCount);
        }

        private void AppendInstances(Quaternion billboardRotation, ref int quadLightCount, ref int quadDarkCount,
            ref int beamLightCount, ref int beamDarkCount)
        {
            float elapsed = Mathf.Max(0, Time.time - instancedStartedAt);
            float duration = Duration(instancedKind);
            float cycle = (elapsed % duration) / duration;
            float fade = Mathf.Sin(cycle * Mathf.PI);
            bool beam = instancedKind == DuelVfxKind.EnergyBeam;
            Matrix4x4[] target = beam
                ? (instancedElement == DuelVfxElement.Light ? beamLightMatrices : beamDarkMatrices)
                : (instancedElement == DuelVfxElement.Light ? quadLightMatrices : quadDarkMatrices);
            ref int count = ref beam
                ? ref (instancedElement == DuelVfxElement.Light ? ref beamLightCount : ref beamDarkCount)
                : ref (instancedElement == DuelVfxElement.Light ? ref quadLightCount : ref quadDarkCount);
            for (int index = 0; index < instancedParticleCount; index++)
            {
                Vector3 position;
                Vector3 scale;
                Quaternion rotation;
                ParticleTransform(instancedKind, index, cycle, elapsed, out position, out scale, out rotation);
                Vector3 worldPosition = transform.TransformPoint(position);
                // One camera-facing rotation per effect replaces 150-180 per-particle
                // LookRotation calls. A billboard quad's orientation is identical for
                // every particle at the arena's camera distance; only its local spin
                // differs, which remains applied below.
                Quaternion worldRotation = beam ? transform.rotation : billboardRotation;
                if (count < target.Length)
                    target[count++] = Matrix4x4.TRS(worldPosition, worldRotation * rotation,
                        Vector3.Scale(scale, transform.lossyScale) * Mathf.Max(.001f, fade));
            }
        }

        private static void DrawInstances(Mesh mesh, Color color, Matrix4x4[] matrices, int count)
        {
            for (int offset = 0; offset < count; offset += 1023)
            {
                int batch = Mathf.Min(1023, count - offset);
                Array.Copy(matrices, offset, drawScratch, 0, batch);
                if (instanceProperties == null) instanceProperties = new MaterialPropertyBlock();
                instanceProperties.SetColor("_BaseColor", color);
                instanceProperties.SetColor("_Color", color);
                Graphics.DrawMeshInstanced(mesh, 0, GetSharedMaterial(), drawScratch, batch,
                    instanceProperties, ShadowCastingMode.Off, false, 0,
                    null, LightProbeUsage.Off);
            }
        }

        private static int InstancedCount(DuelVfxKind kind) => kind switch
        {
            // The lightweight instanced layer now supplies only the authored
            // soft-glow / beam texture. The GPU graph carries the full particle
            // density, so duplicating 150-180 billboards per effect was pure
            // overdraw and CPU matrix work.
            DuelVfxKind.SummonCircle => 90,
            DuelVfxKind.ChargeOrb => 80,
            DuelVfxKind.EnergyBeam => 100,
            DuelVfxKind.ImpactBurst => 90,
            DuelVfxKind.NegationSparks => 80,
            _ => 80
        };

        private static float Duration(DuelVfxKind kind) => kind switch
        {
            DuelVfxKind.ChargeOrb => 1.2f,
            DuelVfxKind.EnergyBeam => .8f,
            DuelVfxKind.ImpactBurst => 1.1f,
            DuelVfxKind.NegationSparks => 1.4f,
            _ => 2f
        };

        private static void ParticleTransform(DuelVfxKind kind, int index, float cycle,
            float elapsed, out Vector3 position, out Vector3 scale, out Quaternion rotation)
        {
            float seed = index * 2.39996323f;
            float jitter = Mathf.Repeat(index * .61803399f, 1f);
            rotation = Quaternion.Euler(0, 0, seed * Mathf.Rad2Deg);
            switch (kind)
            {
                case DuelVfxKind.EnergyBeam:
                    float lane = Mathf.Repeat(jitter + elapsed * .7f, 1f);
                    float angle = seed + elapsed * 9f;
                    float radius = .02f + jitter * .13f;
                    position = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius,
                        Mathf.Lerp(-1.4f, 1.4f, lane));
                    scale = new Vector3(.18f + .12f * jitter, 1f, 1.1f + .8f * jitter);
                    return;
                case DuelVfxKind.SummonCircle:
                    float summonAngle = seed + elapsed * (1.2f + jitter);
                    float summonRadius = .65f + .75f * cycle + jitter * .3f;
                    position = new Vector3(Mathf.Cos(summonAngle) * summonRadius,
                        .08f + Mathf.Repeat(jitter + elapsed * .45f, 1f) * .9f,
                        Mathf.Sin(summonAngle) * summonRadius);
                    scale = Vector3.one * (.035f + .05f * (1f - cycle) + .025f * jitter);
                    return;
                case DuelVfxKind.ChargeOrb:
                    float chargeAngle = seed + elapsed * 5f;
                    float elevation = (jitter - .5f) * Mathf.PI;
                    float chargeRadius = Mathf.Lerp(1.15f, .08f, cycle) * (.7f + .3f * jitter);
                    position = new Vector3(Mathf.Cos(chargeAngle) * Mathf.Cos(elevation),
                        Mathf.Sin(elevation), Mathf.Sin(chargeAngle) * Mathf.Cos(elevation)) * chargeRadius;
                    scale = Vector3.one * (.025f + .065f * jitter);
                    return;
                case DuelVfxKind.ImpactBurst:
                    float burstAngle = seed;
                    float uplift = jitter * 2f - 1f;
                    float flat = Mathf.Sqrt(Mathf.Max(0, 1f - uplift * uplift));
                    Vector3 direction = new Vector3(Mathf.Cos(burstAngle) * flat, uplift,
                        Mathf.Sin(burstAngle) * flat);
                    position = direction * (cycle * (1.3f + jitter * 1.8f));
                    scale = Vector3.one * (.055f + .12f * (1f - cycle) * jitter);
                    return;
                default:
                    float sparkAngle = seed - elapsed * 3f;
                    float sparkRadius = Mathf.Lerp(1.45f, .1f, cycle) * (.4f + .6f * jitter);
                    position = new Vector3(Mathf.Cos(sparkAngle) * sparkRadius,
                        Mathf.Sin(seed + elapsed * 2f) * .7f * (1f - cycle),
                        Mathf.Sin(sparkAngle) * sparkRadius);
                    scale = Vector3.one * (.025f + .045f * (1f - cycle));
                    return;
            }
        }

        private void AddSystem(string name, Color color, int capacity, bool loop, float lifetime, float count,
            float size, float speed, ParticleSystemShapeType shapeType, float radius, bool stretched, bool horizontal)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            if (horizontal) child.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var particles = child.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false; main.loop = loop; main.duration = loop ? 2f : .1f;
            main.startLifetime = lifetime; main.startSpeed = speed; main.startSize = size;
            main.maxParticles = capacity; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startColor = color;
            var emission = particles.emission;
            if (loop) emission.rateOverTime = count;
            else { emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) }); }
            var shape = particles.shape; shape.shapeType = shapeType; shape.radius = radius;
            if (shapeType == ParticleSystemShapeType.Cone) shape.angle = 2f;
            var overLife = particles.colorOverLifetime; overLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(0f, 1f) });
            overLife.color = gradient;
            var renderer = child.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetSharedMaterial(); renderer.enableGPUInstancing = true;
            // This transparent custom shader has no DOTS-instancing variant. Keep it on
            // Unity's regular instancing path instead of registering it with the renderer group.
            GpuDrivenRenderingProperty?.SetValue(renderer, false);
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = stretched ? GetBeamMesh() : GetQuadMesh();
            renderer.alignment = stretched ? ParticleSystemRenderSpace.Velocity : ParticleSystemRenderSpace.View;
            particles.Play();
        }
        private static Material GetSharedMaterial()
        {
            if (sharedMaterial != null) return sharedMaterial;
            var template = Resources.Load<Material>("DuelVfx/FallbackMaterial");
            var shader = Resources.Load<Shader>("DuelVfx/InstancedParticle");
            if (shader == null) shader = Shader.Find("Duelverse/InstancedParticle");
            if (shader != null && !shader.isSupported)
            {
                Debug.LogWarning("Duelverse instanced particle shader is unsupported; using the URP particle shader.");
                shader = null;
            }
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null && template != null) shader = template.shader;
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("No supported particle shader is available for the VFX fallback.");
            sharedMaterial = new Material(shader);
            sharedMaterial.name = "Duelverse fallback particles";
            sharedMaterial.enableInstancing = true;
            sharedMaterial.hideFlags = HideFlags.DontSave;
            sharedMaterial.SetColor("_BaseColor", Color.white);
            sharedMaterial.SetFloat("_Surface", 1);
            sharedMaterial.SetFloat("_Blend", 0);
            sharedMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            sharedMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            sharedMaterial.SetFloat("_ZWrite", 0);
            sharedMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            sharedMaterial.renderQueue = (int)RenderQueue.Transparent;
            var loaded = Resources.Load<Texture2D>("DuelVfx/SoftGlow");
            var glowTexture = loaded != null ? loaded : DuelVfxTextures.SoftGlow;
            sharedMaterial.SetTexture("_MainTex",glowTexture);
            return sharedMaterial;
        }
        private static Mesh GetQuadMesh()
        {
            if (sharedQuad != null) return sharedQuad;
            sharedQuad = new Mesh { name = "Duelverse Particle Quad", hideFlags = HideFlags.DontSave };
            sharedQuad.vertices = new[]
            {
                new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0),
                new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0)
            };
            sharedQuad.uv = new[]
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1)
            };
            sharedQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            sharedQuad.RecalculateNormals();
            sharedQuad.RecalculateBounds();
            return sharedQuad;
        }
        private static Mesh GetBeamMesh()
        {
            if (sharedBeam != null) return sharedBeam;
            sharedBeam = new Mesh { name = "Duelverse Particle Beam", hideFlags = HideFlags.DontSave };
            sharedBeam.vertices = new[]
            {
                new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f),
                new Vector3(.5f, 0, .5f), new Vector3(-.5f, 0, .5f)
            };
            sharedBeam.uv = new[]
            {
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1)
            };
            sharedBeam.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            sharedBeam.RecalculateNormals();
            sharedBeam.RecalculateBounds();
            return sharedBeam;
        }
        private void OnDestroy()
        {
            activeInstances.Remove(this);
        }
    }
}
