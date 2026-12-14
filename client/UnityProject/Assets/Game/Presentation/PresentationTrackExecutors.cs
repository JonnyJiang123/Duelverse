using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace Duelverse.Presentation
{
    public sealed class CinemachineTrackExecutor : ITrackExecutor
    {
        public string Type => "camera";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            var camera = context.Camera; var actor = context.Actor; var focus = context.Socket(track.socket);
            if (camera == null || actor == null) return null;
            var oldPosition = camera.transform.position; var oldRotation = camera.transform.rotation; float oldFov = camera.fieldOfView;
            var brain = camera.GetComponent<CinemachineBrain>(); bool addedBrain = brain == null;
            if (addedBrain) brain = camera.gameObject.AddComponent<CinemachineBrain>();
            var obj = new GameObject("Presentation Cinemachine Camera"); var virtualCamera = obj.AddComponent<CinemachineCamera>();
            virtualCamera.Priority = 1000;
            ComputeShot(track.action, actor, context.Target, camera.transform.position,
                out Vector3 position, out Vector3 lookAt, out float fov);
            virtualCamera.Lens.FieldOfView = fov;
            obj.transform.position = position; obj.transform.LookAt(lookAt);
            return new TrackLease(() =>
            {
                if (virtualCamera != null) virtualCamera.enabled = false;
                if (obj != null) UnityEngine.Object.Destroy(obj);
                if (camera != null) { camera.transform.SetPositionAndRotation(oldPosition, oldRotation); camera.fieldOfView = oldFov; }
            });
        }

        private static void ComputeShot(string action, Transform actor, Transform target,
            Vector3 cameraHome, out Vector3 position, out Vector3 lookAt, out float fov)
        {
            Vector3 center = actor.position + Vector3.up * 1.35f;
            // Place the film camera on the viewer's side of the actor so models keep their full silhouette.
            Vector3 towardViewer = cameraHome - actor.position;
            towardViewer.y = 0;
            if (towardViewer.sqrMagnitude < .01f) towardViewer = -actor.forward;
            towardViewer.Normalize();
            switch (action)
            {
                case "summon_closeup":
                    position = actor.position + towardViewer * 4.6f + Vector3.up * 1.4f;
                    lookAt = center + actor.forward * .6f;
                    fov = 38f;
                    break;
                case "socket_closeup":
                    {
                        Vector3 forward = target == null ? actor.forward : (target.position - actor.position);
                        forward.y = 0;
                        if (forward.sqrMagnitude < .01f) forward = actor.forward;
                        forward.Normalize();
                        Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
                        if (side.sqrMagnitude < .01f) side = Vector3.right;
                        if (Vector3.Dot(side, towardViewer) < 0) side = -side;
                        position = actor.position + forward * 1.2f + side * 4.4f + Vector3.up * 1.25f;
                        lookAt = center + forward * 1.2f;
                        fov = 40f;
                    }
                    break;
                case "negation_closeup":
                    position = actor.position + towardViewer * 3.8f + Vector3.up * .9f;
                    lookAt = center - Vector3.up * .1f;
                    fov = 36f;
                    break;
                default:
                    position = actor.position + towardViewer * 4.2f + Vector3.up * 1.6f;
                    lookAt = center;
                    fov = 36f;
                    break;
            }
        }
    }
    public sealed class AnimatorTrackExecutor : ITrackExecutor
    {
        public string Type => "animation";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            var animator = context.Actor == null ? null : context.Actor.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null) return null;
            if (track.action == "Idle") animator.CrossFade("Idle", .08f);
            else
            {
                if (track.action == "Charge") animator.SetBool("IsHoldingCharge", true);
                if (track.action == "ReleaseAttack") animator.SetBool("IsHoldingCharge", false);
                if (track.action == "Destroy") MonsterDissolveEffect.Begin(context.Actor.gameObject, .8f);
                foreach (var p in animator.parameters)
                    if (p.type == AnimatorControllerParameterType.Trigger && p.name == track.action) { animator.SetTrigger(track.action); break; }
            }
            return null;
        }
    }
    /// <summary>Drives the authored Duelverse Toon _Dissolve channel when a monster is destroyed.</summary>
    public sealed class MonsterDissolveEffect : MonoBehaviour
    {
        private Material[] materials;
        private float elapsed, duration;
        public static void Begin(GameObject root, float seconds)
        {
            if (root == null) return;
            var existing = root.GetComponent<MonsterDissolveEffect>();
            if (existing != null) Destroy(existing);
            root.AddComponent<MonsterDissolveEffect>().Configure(seconds);
        }
        private void Configure(float seconds)
        {
            duration = Mathf.Max(.05f, seconds);
            var templates = new System.Collections.Generic.List<Material>();
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                // VFXRenderer rejects material assignment, so only dissolve mesh renderers.
                if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
                var list = new System.Collections.Generic.List<Material>();
                foreach (var material in renderer.materials)
                {
                    if (material != null && material.HasProperty("_Dissolve"))
                    {
                        list.Add(material);
                        material.SetFloat("_Dissolve", 0f);
                    }
                }
                if (list.Count > 0) templates.AddRange(list);
            }
            materials = templates.ToArray();
        }
        private void Update()
        {
            if (materials == null || materials.Length == 0) return;
            elapsed += Time.unscaledDeltaTime;
            float dissolve = Mathf.Clamp01(elapsed / duration);
            foreach (var material in materials) if (material != null) material.SetFloat("_Dissolve", dissolve);
            if (dissolve >= 1f) enabled = false;
        }
        private void OnDestroy()
        {
            if (materials == null) return;
            foreach (var material in materials) if (material != null) Destroy(material);
            materials = null;
        }
    }
    public sealed class VfxTrackExecutor : ITrackExecutor
    {
        public string Type => "vfx";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            var socket = context.Socket(track.socket);
            if (socket == null || !Enum.TryParse(track.action, out DuelVfxKind kind) || !Enum.TryParse(track.asset, out DuelVfxElement element)) return null;
            var fx = DuelVfx.Create(kind, element, socket);
            if (kind == DuelVfxKind.EnergyBeam && context.Target != null)
            {
                Vector3 delta = context.Target.position + Vector3.up * .9f - socket.position;
                fx.transform.rotation = delta.sqrMagnitude > .0001f ? Quaternion.LookRotation(delta) : Quaternion.identity;
                // The authored beam runs (0,0,0) -> (0,0,+4); scale that axis to
                // the exact socket-to-target distance so it never stops short or
                // spears backwards through the caster.
                float distance = Mathf.Max(.5f, delta.magnitude);
                fx.transform.localScale = new Vector3(1f, 1f, Mathf.Max(.5f, distance / DuelVfxFallback.AuthoredBeamLength));
                var graph = fx.GetComponent<UnityEngine.VFX.VisualEffect>();
                if (graph != null && graph.HasFloat("BeamLength")) graph.SetFloat("BeamLength", distance);
            }
            return new TrackLease(() => { if (fx != null) { DuelVfx.Stop(fx, true); DuelVfx.Release(fx); } });
        }
    }
    public sealed class AudioTrackExecutor : ITrackExecutor
    {
        public string Type => "audio";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            if (context.Actor == null) return null;
            var clip = GetCached(track.action);
            if (clip == null) return null;
            var obj = new GameObject("Presentation Audio"); obj.transform.SetParent(context.Actor, false);
            var source = obj.AddComponent<AudioSource>(); source.clip = clip; source.spatialBlend = 0; source.Play();
            return new TrackLease(() => { if (obj != null) UnityEngine.Object.Destroy(obj); });
        }

        private static readonly Dictionary<string,AudioClip> Cache = new Dictionary<string,AudioClip>();
        private static AudioClip GetCached(string action)
        {
            if (Cache.TryGetValue(action, out var cached) && cached != null) return cached;
            var clip = Synthesize(action);
            if (clip != null) Cache[action] = clip;
            return clip;
        }

        /// <summary>Actions authored by content/packs/astral_genesis/presentations.</summary>
        public static readonly string[] SupportedActions =
        {
            "summon", "summon_light", "summon_dark", "charge", "beam", "astral_burst", "impact", "negate", "negation"
        };

        public static bool IsSupported(string action) => Array.IndexOf(SupportedActions, action) >= 0;

        private static bool TryProfile(string action, out float seconds, out float attack, out float release)
        {
            switch (action)
            {
                case "summon":
                case "summon_light":
                    seconds = .85f; attack = .02f; release = .45f; return true;
                case "summon_dark":
                    seconds = .95f; attack = .03f; release = .5f; return true;
                case "charge":
                    seconds = .70f; attack = .05f; release = .20f; return true;
                case "beam":
                    seconds = .72f; attack = .004f; release = .24f; return true;
                case "astral_burst":
                    seconds = .90f; attack = .005f; release = .30f; return true;
                case "impact":
                    seconds = .40f; attack = .002f; release = .35f; return true;
                case "negate":
                case "negation":
                    seconds = .65f; attack = .004f; release = .40f; return true;
                default:
                    seconds = 0f; attack = 0f; release = 0f; return false;
            }
        }

        /// <summary>
        /// Procedural layered sound design (original synthesis, no licensed assets).
        /// Each action gets a distinct multi-harmonic envelope plus filtered noise bed.
        /// </summary>
        public static AudioClip Synthesize(string action)
        {
            // Allocate only after the action profile is known: the previous version
            // sized every clip at the 0.55 s default before the switch ran.
            if (!TryProfile(action, out float seconds, out float attack, out float release))
            {
                Debug.LogWarning("Duelverse presentation audio action is unmapped: " + action);
                return null;
            }
            const int rate = 22050;
            int length = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
            float[] left = new float[length];
            float[] right = new float[left.Length];
            switch (action)
            {
                case "summon":
                case "summon_light":
                    AddLayer(left, right, rate, 82.4f, 0.30f, attack, release, 0.5f);
                    AddLayer(left, right, rate, 123.5f, 0.18f, attack, release, 0.8f);
                    AddNoise(left, right, rate, 0.05f, attack, release, 900f);
                    break;
                case "summon_dark":
                    AddLayer(left, right, rate, 61.7f, 0.32f, attack, release, 0.35f);
                    AddLayer(left, right, rate, 92.5f, 0.20f, attack, release, 0.7f);
                    AddNoise(left, right, rate, 0.07f, attack, release, 650f);
                    break;
                case "charge":
                    Sweep(left, right, rate, 220f, 880f, 0.24f, attack, release);
                    AddLayer(left, right, rate, 110f, 0.10f, attack, release, 0.6f);
                    break;
                case "beam":
                    AddLayer(left, right, rate, 660f, 0.17f, attack, release, 0.55f);
                    AddLayer(left, right, rate, 1320f, 0.08f, attack, release, 0.35f);
                    AddLayer(left, right, rate, 88f, 0.16f, attack, release, 0.45f);
                    AddNoise(left, right, rate, 0.06f, attack, release, 3200f);
                    break;
                case "astral_burst":
                    AddLayer(left, right, rate, 880f, 0.16f, attack, release, 0.6f);
                    AddLayer(left, right, rate, 1760f, 0.10f, attack, release, 0.4f);
                    AddLayer(left, right, rate, 66f, 0.22f, attack, release, 0.5f);
                    AddNoise(left, right, rate, 0.08f, attack, release, 2500f);
                    break;
                case "impact":
                    AddLayer(left, right, rate, 55f, 0.42f, attack, release, 0.4f);
                    AddLayer(left, right, rate, 110f, 0.24f, attack, release, 0.7f);
                    AddNoise(left, right, rate, 0.16f, attack, release, 1800f);
                    break;
                case "negate":
                case "negation":
                    AddLayer(left, right, rate, 196f, 0.20f, attack, release, 0.5f);
                    AddLayer(left, right, rate, 311f, 0.12f, attack, release, 0.5f);
                    AddNoise(left, right, rate, 0.12f, attack, release, 3600f);
                    break;
            }
            // Stereo spread: mirror a touch of the fundamental into the opposite channel.
            for (int i = 0; i < left.Length; i++)
            {
                float pan = (float)i / left.Length;
                float l = left[i], r = right[i];
                left[i] = l + r * (0.12f * pan);
                right[i] = r + l * (0.12f * (1f - pan));
            }
            // Guarantee a clean attack and tail: silence the first/last 10 ms and
            // ramp over the following 5 ms so a hard cut cannot click.
            int silent = Mathf.Min(length / 4, Mathf.Max(1, Mathf.RoundToInt(rate * 0.010f)));
            int fade = Mathf.Max(1, Mathf.RoundToInt(rate * 0.005f));
            for (int i = 0; i < silent; i++)
            {
                left[i] = 0f; right[i] = 0f;
                int tail = length - 1 - i;
                left[tail] = 0f; right[tail] = 0f;
            }
            for (int i = 0; i < fade && silent + i < length / 2; i++)
            {
                float gain = i / (float)fade;
                left[silent + i] *= gain; right[silent + i] *= gain;
                int tail = length - 1 - silent - i;
                left[tail] *= gain; right[tail] *= gain;
            }
            float peak = 0f;
            for (int i = 0; i < length; i++) peak = Mathf.Max(peak, Mathf.Abs(left[i]), Mathf.Abs(right[i]));
            if (peak > 0.98f)
            {
                float scale = 0.98f / peak;
                for (int i = 0; i < length; i++) { left[i] *= scale; right[i] *= scale; }
            }
            var clip = AudioClip.Create("Duelverse " + action, left.Length, 1, rate, false);
            var data = new float[left.Length];
            for (int i = 0; i < left.Length; i++) data[i] = (left[i] + right[i]) * .5f;
            clip.SetData(data, 0);
            return clip;
        }

        private static void AddLayer(float[] left, float[] right, int rate, float frequency,
            float gain, float attack, float release, float detune)
        {
            float total = left.Length / (float)rate;
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / rate;
                float envelope = Envelope(t, total, attack, release);
                float phase = 2f * Mathf.PI * frequency * t;
                float value = Mathf.Sin(phase) * .6f + Mathf.Sin(phase * (1f + detune) + 1f) * .4f;
                left[i] += value * gain * envelope;
                right[i] += Mathf.Sin(phase * .998f) * gain * envelope * .8f;
            }
        }

        private static void Sweep(float[] left, float[] right, int rate, float start, float end,
            float gain, float attack, float release)
        {
            float total = left.Length / (float)rate;
            float phase = 0f;
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / left.Length;
                float frequency = Mathf.Lerp(start, end, t);
                phase += 2f * Mathf.PI * frequency / rate;
                float envelope = Envelope((float)i / rate, total, attack, release);
                left[i] += Mathf.Sin(phase) * gain * envelope;
                right[i] += Mathf.Sin(phase * 1.01f) * gain * envelope * .7f;
            }
        }

        private static void AddNoise(float[] left, float[] right, int rate, float gain,
            float attack, float release, float cutoff)
        {
            float total = left.Length / (float)rate;
            const float dt = 1f / 22050f;
            float alpha = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff * dt);
            float lastLeft = 0f, lastRight = 0f;
            var random = new System.Random(12345);
            for (int i = 0; i < left.Length; i++)
            {
                float t = (float)i / rate;
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                lastLeft += alpha * (white - lastLeft);
                lastRight += alpha * (white * .9f - lastRight);
                float envelope = Envelope(t, total, attack, release);
                left[i] += lastLeft * gain * envelope;
                right[i] += lastRight * gain * envelope;
            }
        }

        /// <summary>Attack/sustain/release envelope expressed in seconds, not normalized time.</summary>
        private static float Envelope(float t, float totalSeconds, float attack, float release)
        {
            if (t < attack) return t / attack;
            if (t > totalSeconds - release) return Mathf.Max(0f, (totalSeconds - t) / release);
            return 1f;
        }
    }
    public sealed class HitstopTrackExecutor : ITrackExecutor
    {
        private readonly MonoBehaviour host;
        public HitstopTrackExecutor(MonoBehaviour host) { this.host = host; }
        public string Type => "hitstop";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            float previous = Time.timeScale; Time.timeScale = 0;
            var shake = context.Camera == null ? null : context.Camera.gameObject.AddComponent<PresentationCameraShake>();
            return new TrackLease(() => { Time.timeScale = previous; if (shake != null) UnityEngine.Object.Destroy(shake); });
        }
    }
    public sealed class PresentationCameraShake : MonoBehaviour
    {
        private Vector3 offset;
        private void LateUpdate() { transform.position -= offset; offset = UnityEngine.Random.insideUnitSphere * .04f; transform.position += offset; }
        private void OnDestroy() { transform.position -= offset; }
    }
}
