using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.Presentation
{
    public enum PresentationSpeedMode { Normal, Double, Instant }

    public sealed class PresentationContext
    {
        public Transform Actor { get; }
        public Transform Target { get; }
        public Camera Camera { get; }
        public PresentationContext(Transform actor, Transform target, Camera camera) { Actor = actor; Target = target; Camera = camera; }
        public Transform Socket(string name)
        {
            if (name == "Target") return Target;
            if (Actor == null) return null;
            string wanted = "Socket_" + (string.IsNullOrEmpty(name) ? "Root" : name);
            foreach (var t in Actor.GetComponentsInChildren<Transform>(true)) if (t.name == wanted) return t;
            return Actor;
        }
    }
    public interface ITrackExecutor
    {
        string Type { get; }
        IDisposable Begin(PresentationTrack track, PresentationContext context);
    }
    internal sealed class TrackLease : IDisposable
    {
        private Action release;
        public TrackLease(Action release) { this.release = release; }
        public void Dispose() { var action = release; release = null; action?.Invoke(); }
    }
    /// <summary>Schedules visual tracks only; authoritative state is owned by the engine adapter.</summary>
    public sealed class PresentationDirector : MonoBehaviour
    {
        private static int playingInstances;
        public static bool AnyPlaying => playingInstances > 0;
        private readonly Dictionary<string, ITrackExecutor> executors = new Dictionary<string, ITrackExecutor>(StringComparer.Ordinal);
        private readonly List<IDisposable> active = new List<IDisposable>();
        private Coroutine playback;
        public bool IsPlaying => playback != null;
        public PresentationSpeedMode SpeedMode { get; private set; } = PresentationSpeedMode.Normal;
        public float PlaybackScale => SpeedMode switch
        {
            PresentationSpeedMode.Double => 2f,
            PresentationSpeedMode.Instant => 8f,
            _ => 1f
        };
        public event Action<PresentationTrack> TrackStarted;
        public event Action Completed;
        private void Awake()
        {
            Register(new CinemachineTrackExecutor()); Register(new AnimatorTrackExecutor()); Register(new VfxTrackExecutor());
            Register(new AudioTrackExecutor()); Register(new HitstopTrackExecutor(this));
        }
        public void Register(ITrackExecutor executor)
        {
            if (executor == null || string.IsNullOrWhiteSpace(executor.Type)) throw new ArgumentException("Invalid executor", nameof(executor));
            executors[executor.Type] = executor;
        }
        public void SetSpeedMode(PresentationSpeedMode mode)
        {
            if (!Enum.IsDefined(typeof(PresentationSpeedMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            SpeedMode = mode;
        }
        private void OnDestroy() => Stop();
        public void Play(PresentationTemplate template, PresentationContext context)
        {
            if (template == null || context == null) throw new ArgumentNullException(template == null ? nameof(template) : nameof(context));
            Stop(); playback = StartCoroutine(Run(template, context)); playingInstances++;
        }
        public void Stop()
        {
            if (playback != null) { StopCoroutine(playback); playback = null; playingInstances = Mathf.Max(0, playingInstances - 1); }
            foreach (var lease in active.ToArray()) lease.Dispose(); active.Clear();
        }
        private IEnumerator Run(PresentationTemplate template, PresentationContext context)
        {
            float elapsed = 0; var started = new bool[template.tracks.Length];
            while (elapsed < template.duration)
            {
                for (int i = 0; i < template.tracks.Length; i++)
                {
                    var track = template.tracks[i];
                    if (started[i] || track.start > elapsed) continue;
                    started[i] = true;
                    if (executors.TryGetValue(track.type, out var executor))
                    {
                        var lease = executor.Begin(track, context);
                        if (lease != null) { active.Add(lease); StartCoroutine(ReleaseAfter(lease, track.duration)); }
                        TrackStarted?.Invoke(track);
                    }
                    else Debug.LogWarning("Unknown presentation track type: " + track.type);
                }
                yield return null; elapsed += Time.unscaledDeltaTime * PlaybackScale;
            }
            foreach (var lease in active.ToArray()) lease.Dispose(); active.Clear(); playback = null;
            playingInstances = Mathf.Max(0, playingInstances - 1);
            Completed?.Invoke();
        }
        private IEnumerator ReleaseAfter(IDisposable lease, float seconds)
        {
            float elapsed = 0;
            while (elapsed < Mathf.Max(0, seconds))
            {
                yield return null;
                elapsed += Time.unscaledDeltaTime * PlaybackScale;
            }
            if (active.Remove(lease)) lease.Dispose();
        }
        private void OnDisable() => Stop();
    }
}
