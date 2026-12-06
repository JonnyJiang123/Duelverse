using System;
using Unity.Cinemachine;
using UnityEngine;

namespace Duelverse.Presentation
{
    public sealed class CinemachineTrackExecutor : ITrackExecutor
    {
        public string Type => "camera";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            var camera = context.Camera; var focus = context.Socket(track.socket);
            if (camera == null || focus == null) return null;
            var oldPosition = camera.transform.position; var oldRotation = camera.transform.rotation; float oldFov = camera.fieldOfView;
            var brain = camera.GetComponent<CinemachineBrain>(); bool addedBrain = brain == null;
            if (addedBrain) brain = camera.gameObject.AddComponent<CinemachineBrain>();
            var obj = new GameObject("Presentation Cinemachine Camera"); var virtualCamera = obj.AddComponent<CinemachineCamera>();
            virtualCamera.Priority = 1000; virtualCamera.Lens.FieldOfView = 35;
            obj.transform.position = focus.position + focus.TransformDirection(new Vector3(0, .35f, 2.3f)); obj.transform.LookAt(focus.position);
            return new TrackLease(() =>
            {
                if (virtualCamera != null) virtualCamera.enabled = false;
                if (obj != null) UnityEngine.Object.Destroy(obj);
                if (camera != null) { camera.transform.SetPositionAndRotation(oldPosition, oldRotation); camera.fieldOfView = oldFov; }
            });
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
                foreach (var p in animator.parameters)
                    if (p.type == AnimatorControllerParameterType.Trigger && p.name == track.action) { animator.SetTrigger(track.action); break; }
            }
            return null;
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
            if (kind == DuelVfxKind.EnergyBeam && context.Target != null) fx.transform.rotation = Quaternion.LookRotation(context.Target.position - socket.position);
            return new TrackLease(() => { if (fx != null) { DuelVfx.Stop(fx, true); UnityEngine.Object.Destroy(fx); } });
        }
    }
    public sealed class AudioTrackExecutor : ITrackExecutor
    {
        public string Type => "audio";
        public IDisposable Begin(PresentationTrack track, PresentationContext context)
        {
            if (context.Actor == null) return null;
            const int rate = 22050; var samples = new float[rate / 3];
            float frequency = track.action == "astral_burst" ? 330 : 480;
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(2 * Mathf.PI * frequency * i / rate) * (1f - (float)i / samples.Length) * .15f;
            var clip = AudioClip.Create("Duelverse " + track.action, samples.Length, 1, rate, false); clip.SetData(samples, 0);
            var obj = new GameObject("Presentation Audio"); obj.transform.SetParent(context.Actor, false);
            var source = obj.AddComponent<AudioSource>(); source.clip = clip; source.spatialBlend = 0; source.Play();
            return new TrackLease(() => { if (obj != null) UnityEngine.Object.Destroy(obj); if (clip != null) UnityEngine.Object.Destroy(clip); });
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
