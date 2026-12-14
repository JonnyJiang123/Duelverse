using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Duelverse.App
{
    /// <summary>Mobile frame-rate, idle rendering, physics and background policy.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class MobilePowerGovernance : MonoBehaviour
    {
        public const int PowerSaveFps = 30;
        public const int SmoothFps = 60;
        private const string SmoothPreference = "duelverse.smooth60";
        private const float PowerSaveRenderScale = 0.8f;
        private const float SmoothRenderScale = 0.5f;
        public static MobilePowerGovernance Instance { get; private set; }
        public static event Action<bool> PauseChanged;
        public static event Action LowMemory;

        public bool SmoothMode { get; private set; }
        public bool Paused { get; private set; }
        public int LowMemoryCount { get; private set; }
        public int TargetFps => Paused ? 1 : SmoothMode ? SmoothFps : PowerSaveFps;

        public static MobilePowerGovernance Ensure()
        {
            if (Instance != null) return Instance;
            var existing = FindFirstObjectByType<MobilePowerGovernance>();
            if (existing != null) return existing;
            return new GameObject("Mobile Power Governance").AddComponent<MobilePowerGovernance>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SmoothMode = PlayerPrefs.GetInt(SmoothPreference, 0) != 0;
            ApplyRenderScale();
            AndroidTrimBridge.Install(gameObject.name);
            Application.runInBackground = false;
            QualitySettings.vSyncCount = 0;
            Physics.simulationMode = SimulationMode.Script;
            ApplyFramePolicy();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            AndroidTrimBridge.Uninstall();
            if (Application.isPlaying) Application.targetFrameRate = 60;
            SmoothMode = false;
            ApplyRenderScale();
            Instance = null;
        }

        public bool SetSmoothMode(bool smooth)
        {
            SmoothMode = smooth;
            PlayerPrefs.SetInt(SmoothPreference, smooth ? 1 : 0);
            PlayerPrefs.Save();
            ApplyRenderScale();
            ApplyFramePolicy();
            return SmoothMode;
        }

        public bool ToggleSmoothMode() => SetSmoothMode(!SmoothMode);

        private void ApplyRenderScale()
        {
            // 60 FPS mode trades internal 3D resolution (not UI sharpness) for
            // a stable frame rate on fill-rate-limited mobile GPUs. 30 FPS
            // power-save keeps the authored 0.8 mobile render scale.
            if (GraphicsSettings.currentRenderPipeline is not
                UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline) return;
            pipeline.renderScale = SmoothMode ? SmoothRenderScale : PowerSaveRenderScale;
            Debug.Log("DUELVERSE_RENDER_SCALE smooth=" + SmoothMode +
                " scale=" + pipeline.renderScale);
        }

        private void ApplyFramePolicy()
        {
            Application.targetFrameRate = TargetFps;
            bool lobby = SceneManager.GetActiveScene().name == "Lobby";
#if UNITY_ANDROID && !UNITY_EDITOR
            OnDemandRendering.renderFrameInterval = lobby ? (Paused ? 30 : 2) : 1;
#else
            OnDemandRendering.renderFrameInterval = 1;
#endif
        }

        private void Update()
        {
            if (Time.unscaledTime < nextScenePoll) return;
            nextScenePoll = Time.unscaledTime + 1f;
            ApplyFramePolicy();
        }
        private float nextScenePoll;

        private void OnApplicationPause(bool paused)
        {
            Paused = paused;
            ApplyFramePolicy();
            PauseChanged?.Invoke(paused);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused || !Paused) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            Paused = false;
            ApplyFramePolicy();
            PauseChanged?.Invoke(false);
#endif
        }

        private void OnLowMemory()
        {
            HandleMemoryPressure("unity-low-memory");
        }

        /// <summary>Invoked by the Android TrimBridge via UnitySendMessage.</summary>
        public void OnAndroidTrimMemory(string level)
        {
            HandleMemoryPressure("android-trim-" + level);
        }

        private void HandleMemoryPressure(string source)
        {
            LowMemoryCount++;
            Debug.Log("DUELVERSE_LOW_MEMORY source=" + source + " count=" + LowMemoryCount);
            LowMemory?.Invoke();
            Resources.UnloadUnusedAssets();
            GC.Collect();
        }
    }
}
