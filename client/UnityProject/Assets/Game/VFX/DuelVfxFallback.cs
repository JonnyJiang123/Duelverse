using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Duelverse.Presentation
{
    public enum DuelVfxKind { SummonCircle, ChargeOrb, EnergyBeam, ImpactBurst, NegationSparks }
    public enum DuelVfxElement { Light, Dark }

    /// <summary>
    /// Unified lightweight glow/beam layer. The same Shuriken particles and
    /// additive textured materials are authored for Editor and Player builds;
    /// there is no Application.isEditor code split. Coordinates are local
    /// (0,0,0) -> (0,0,+4) so the presentation track can scale the beam to the
    /// exact socket-to-target distance.
    /// </summary>
    public sealed class DuelVfxFallback : MonoBehaviour
    {
        public const int MaxParticlesPerEffect = 600;
        public const float AuthoredBeamLength = 4f;
        private static Material glowMaterial;
        private static Material beamMaterial;
        public DuelVfxKind Kind { get; private set; }
        public DuelVfxElement Element { get; private set; }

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
            foreach (var system in GetComponentsInChildren<ParticleSystem>())
                system.Stop(true, clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting);
            foreach (var line in GetComponentsInChildren<LineRenderer>()) line.enabled = false;
        }

        public void PlayEffect()
        {
            foreach (var system in GetComponentsInChildren<ParticleSystem>(true)) system.Play();
            foreach (var line in GetComponentsInChildren<LineRenderer>(true)) line.enabled = true;
        }

        private void Build(DuelVfxKind kind, DuelVfxElement element)
        {
            Kind = kind;
            Element = element;
            if (kind == DuelVfxKind.SummonCircle || kind == DuelVfxKind.ImpactBurst)
                DuelVfxDecal.Create(kind, element, transform);
            Color core = element == DuelVfxElement.Light ? new Color(4.5f, 3.4f, 1.2f, 1f) : new Color(2.2f, .7f, 4.8f, 1f);
            Color rim = element == DuelVfxElement.Light ? new Color(1f, 1.75f, .45f, 1f) : new Color(.65f, .2f, 2.1f, 1f);
            switch (kind)
            {
                case DuelVfxKind.SummonCircle:
                    AddSystem("Rune circle", core, rim, 420, true, 2f, 320f, .035f, .08f, ParticleSystemShapeType.Circle, 1.3f, false, true);
                    AddSystem("Rising glyphs", core, rim, 160, true, 1.5f, 130f, .10f, 1.4f, ParticleSystemShapeType.Circle, 1.15f, false, true);
                    break;
                case DuelVfxKind.ChargeOrb:
                    AddSystem("Gathering energy", core, rim, 420, true, 1.2f, 350f, .075f, -.9f, ParticleSystemShapeType.Sphere, .8f, false, false);
                    AddSystem("Orb core", core, rim, 160, true, .35f, 70f, .40f, 0f, ParticleSystemShapeType.Sphere, .08f, false, false);
                    break;
                case DuelVfxKind.EnergyBeam:
                    CreateBeamCore(core, rim);
                    AddSystem("Beam streaks", core, rim, 560, true, .55f, 1600f, .14f, 7.3f, ParticleSystemShapeType.Cone, .07f, true, false);
                    break;
                case DuelVfxKind.ImpactBurst:
                    AddSystem("Impact flash", core, rim, 300, false, .75f, 240f, .16f, 3.7f, ParticleSystemShapeType.Sphere, .05f, false, false);
                    AddSystem("Impact fragments", core, rim, 180, false, 1.15f, 120f, .08f, 6f, ParticleSystemShapeType.Sphere, .05f, true, false);
                    break;
                case DuelVfxKind.NegationSparks:
                    AddSystem("Dissipating sparks", core, rim, 360, false, 1.15f, 250f, .09f, 2.1f, ParticleSystemShapeType.Sphere, .35f, true, false);
                    AddSystem("Fade motes", core, rim, 140, false, 1.4f, 90f, .12f, .8f, ParticleSystemShapeType.Sphere, .4f, false, false);
                    break;
            }
            int capacity = 0;
            foreach (var system in GetComponentsInChildren<ParticleSystem>()) capacity += system.main.maxParticles;
            if (capacity > MaxParticlesPerEffect) throw new InvalidOperationException("Effect exceeds particle budget.");
        }

        private void CreateBeamCore(Color core, Color rim)
        {
            var beam = new GameObject("Beam Core");
            beam.transform.SetParent(transform, false);
            var line = beam.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, new Vector3(0f, 0f, AuthoredBeamLength));
            line.startWidth = .34f; line.endWidth = .10f;
            line.startColor = core; line.endColor = rim;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 4; line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = GetSharedMaterial(true);
            beam.AddComponent<DuelVfxBeamPulse>();
            var glow = new GameObject("Beam Glow");
            glow.transform.SetParent(transform, false);
            var halo = glow.AddComponent<LineRenderer>();
            halo.useWorldSpace = false;
            halo.positionCount = 2;
            halo.SetPosition(0, Vector3.zero);
            halo.SetPosition(1, new Vector3(0f, 0f, AuthoredBeamLength));
            halo.startWidth = .72f; halo.endWidth = .28f;
            halo.startColor = rim; halo.endColor = new Color(rim.r, rim.g, rim.b, .15f);
            halo.textureMode = LineTextureMode.Stretch;
            halo.numCapVertices = 4;
            halo.shadowCastingMode = ShadowCastingMode.Off;
            halo.receiveShadows = false;
            halo.sharedMaterial = GetSharedMaterial(true);
            glow.AddComponent<DuelVfxBeamPulse>();
        }

        private void AddSystem(string name, Color core, Color rim, int capacity, bool loop, float lifetime,
            float rate, float size, float speed, ParticleSystemShapeType shapeType, float radius,
            bool stretched, bool horizontal)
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
            main.startColor = new ParticleSystem.MinMaxGradient(core, rim);
            var emission = particles.emission;
            if (loop) emission.rateOverTime = rate;
            else { emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)capacity) }); }
            var shape = particles.shape; shape.shapeType = shapeType; shape.radius = radius;
            if (shapeType == ParticleSystemShapeType.Cone) shape.angle = 2f;
            var colorOverLife = particles.colorOverLifetime; colorOverLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(core, 0f), new GradientColorKey(rim, .35f), new GradientColorKey(core, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = gradient;
            var sizeOverLife = particles.sizeOverLifetime; sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, SizeCurve(stretched));
            var noise = particles.noise;
            noise.enabled = true; noise.strength = stretched ? .22f : .08f;
            noise.frequency = .85f; noise.scrollSpeed = .4f; noise.damping = true;
            var renderer = child.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetSharedMaterial(stretched);
            renderer.enableGPUInstancing = true;
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            if (stretched)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = 2.2f; renderer.velocityScale = .08f;
            }
            else renderer.renderMode = ParticleSystemRenderMode.Billboard;
            particles.Play();
        }

        private static AnimationCurve SizeCurve(bool stretched) => new AnimationCurve(
            new Keyframe(0f, stretched ? .35f : .8f),
            new Keyframe(.35f, 1f),
            new Keyframe(1f, .15f));

        private static Material GetSharedMaterial(bool beam)
        {
            if (beam ? beamMaterial != null : glowMaterial != null) return beam ? beamMaterial : glowMaterial;
            var shader = Shader.Find("Duelverse/InstancedParticle");
            if (shader == null || !shader.isSupported) shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("No supported particle shader is available for the VFX fallback.");
            var material = new Material(shader) { name = beam ? "Duelverse beam material" : "Duelverse glow material", hideFlags = HideFlags.DontSave };
            material.enableInstancing = true;
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_RadialFade", beam ? .12f : 1f);
            material.SetTexture("_MainTex", beam ? DuelVfxTextures.BeamStreak : DuelVfxTextures.SoftGlow);
            material.SetTexture("_BaseMap", beam ? DuelVfxTextures.BeamStreak : DuelVfxTextures.SoftGlow);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 2);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            if (beam) beamMaterial = material; else glowMaterial = material;
            return material;
        }

    }

    /// <summary>Pulses the beam core so a held charge still reads as live energy.</summary>
    public sealed class DuelVfxBeamPulse : MonoBehaviour
    {
        private LineRenderer line;
        private float born;
        private void Awake() { line = GetComponent<LineRenderer>(); born = Time.time; }
        private void Update()
        {
            if (line == null) return;
            float pulse = .82f + .18f * Mathf.Sin((Time.time - born) * 18f);
            line.widthMultiplier = pulse;
        }
    }
}
