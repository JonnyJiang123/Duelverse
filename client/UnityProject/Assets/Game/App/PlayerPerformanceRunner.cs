#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Duelverse.App
{
    /// <summary>Unattended ten-duel macOS performance and resource-lifecycle gate.</summary>
    public sealed class PlayerPerformanceRunner : MonoBehaviour
    {
        private const int DuelCount = 10;
        private const int DefaultStressEffectCount = 10;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (!Environment.GetCommandLineArgs().Contains("-duelversePerformance")) return;
            if (FindFirstObjectByType<PlayerPerformanceRunner>(FindObjectsInactive.Include) != null) return;
            new GameObject("Performance Gate").AddComponent<PlayerPerformanceRunner>();
        }

        [Serializable]
        private sealed class DuelRecord
        {
            public int number;
            public int decisions;
            public int frames;
            public double seconds;
            public double averageFps;
            public double onePercentLowFps;
            public double averageFrameMs;
            public double averageCpuFrameMs;
            public double averageGpuFrameMs;
            public long memoryBefore;
            public long memoryAfterLobby;
            public long peakMemory;
            public long liveObjectDelta;
        }

        [Serializable]
        private sealed class Report
        {
            public int schemaVersion = 1;
            public bool passed;
            public bool completed;
            public string measuredAtUtc;
            public string error;
            public int screenWidth;
            public int screenHeight;
            public int duelsCompleted;
            public int totalDecisions;
            public int sampledFrames;
            public int consoleWarnings;
            public int consoleErrors;
            public double averageFps;
            public double onePercentLowFps;
            public double averageFrameMs;
            public double averageCpuFrameMs;
            public double averageGpuFrameMs;
            public int maximumBatches;
            public int maximumDrawCalls;
            public int maximumSetPassCalls;
            public int baselineBatches;
            public int baselineDrawCalls;
            public int baselineSetPassCalls;
            public int stressEffectCount;
            public long peakRuntimeMemoryBytes;
            public long unityAllocatedMemoryBytes;
            public long residentMemoryBytes;
            public long firstDuelLobbyMemoryBytes;
            public long tenthDuelLobbyMemoryBytes;
            public long tenDuelGrowthBytes;
            public long liveObjectGrowth;
            public long maxLiveAssetProxyCount;
            public string workingDirectory;
            public List<DuelRecord> duels = new List<DuelRecord>();
        }

        private readonly List<float> frameSeconds = new List<float>(20000);
        private readonly List<float> cpuFrameMilliseconds = new List<float>(20000);
        private readonly List<float> gpuFrameMilliseconds = new List<float>(20000);
        private readonly List<GameObject> stressEffects = new List<GameObject>();
        private readonly FrameTiming[] timings = new FrameTiming[8];
        private readonly Report report = new Report();
        private DuelSessionManager manager;
        private HeuristicDuelBot pilot;
        private ProfilerRecorder batches;
        private ProfilerRecorder drawCalls;
        private ProfilerRecorder setPassCalls;
        private Process process;
        private long baselineLiveObjects;
        private long maxLiveObjects;
        private bool finished;
        private int maximumBatches;
        private int maximumDrawCalls;
        private int maximumSetPassCalls;
        private int stressEffectCount = DefaultStressEffectCount;
        private string progressPath;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            string reportPath = Environment.GetEnvironmentVariable("DUELVERSE_PERF_RESULT");
            progressPath = (string.IsNullOrWhiteSpace(reportPath)
                ? "/tmp/duelverse-t54-performance.json"
                : reportPath) + ".progress";
            Progress("runner-awake args=" + string.Join(" ", Environment.GetCommandLineArgs()));
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            string configuredStress = Environment.GetEnvironmentVariable("DUELVERSE_PERF_STRESS_EFFECTS");
            if (int.TryParse(configuredStress, out int parsedStress))
                stressEffectCount = Math.Max(0, Math.Min(40, parsedStress));
            process = Process.GetCurrentProcess();
            batches = OpenRecorder("Batches Count", "Batches");
            drawCalls = OpenRecorder("Draw Calls Count", "Draw Calls");
            setPassCalls = OpenRecorder("SetPass Calls Count", "SetPass Calls");
            Application.logMessageReceived += CountLog;
        }

        private IEnumerator Start()
        {
            yield return GuardedRun();
        }

        private IEnumerator GuardedRun()
        {
            var routines = new Stack<IEnumerator>();
            routines.Push(RunCore());
            while (routines.Count > 0)
            {
                object current;
                try
                {
                    IEnumerator routine = routines.Peek();
                    if (!routine.MoveNext())
                    {
                        routines.Pop();
                        continue;
                    }
                    current = routine.Current;
                    if (current is IEnumerator nested)
                    {
                        routines.Push(nested);
                        continue;
                    }
                }
                catch (Exception exception)
                {
                    report.error = exception.ToString();
                    report.consoleErrors++;
                    Progress("exception " + exception.GetType().Name + ": " + exception.Message);
                    Debug.LogException(exception);
                    break;
                }
                yield return current;
            }
            StopStressEffects();
            report.completed = report.duelsCompleted == DuelCount;
            Progress("runner-finished completed=" + report.completed);
            WriteAndQuit();
        }

        private IEnumerator RunCore()
        {
            Progress("waiting-for-manager");
            yield return WaitUntil(() => DuelSessionManager.Instance != null &&
                DuelSessionManager.Instance.GetComponent<SessionFlowUi>() != null, 20);
            manager = DuelSessionManager.Instance;
            if (manager.GetComponent<SessionFlowUi>().View != "Lobby")
            {
                Progress("returning-to-lobby-from=" + manager.GetComponent<SessionFlowUi>().View);
                manager.ReturnToLobby();
            }
            yield return WaitUntil(() => manager.GetComponent<SessionFlowUi>().View == "Lobby", 20);
            pilot = CreatePilot();
            report.measuredAtUtc = DateTime.UtcNow.ToString("O");
            Progress("baseline-warmup");
            yield return WaitFrames(90);
            yield return Resources.UnloadUnusedAssets();
            yield return WaitFrames(10);
            baselineLiveObjects = CountLiveObjects();
            maxLiveObjects = baselineLiveObjects;

            long aggregatePeak = MemoryNow();
            for (int index = 1; index <= DuelCount && !finished; index++)
            {
                Progress("duel-" + index + "-start");
                var record = new DuelRecord { number = index, memoryBefore = MemoryNow() };
                int frameStart = frameSeconds.Count;
                int cpuStart = cpuFrameMilliseconds.Count;
                int gpuStart = gpuFrameMilliseconds.Count;
                manager.QuickDuel();
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == "DuelArena" &&
                    manager.Adapter != null, 20);
                for (int warmup = 0; warmup < 45; warmup++)
                {
                    DriveHumanSeat();
                    yield return null;
                }
                if (index == 1) LogRenderInventory();

                double duelStart = Time.realtimeSinceStartupAsDouble;
                double stressUntil = duelStart + 2.1;
                double nextBurst = duelStart;
                if (index == 1)
                {
                    report.baselineBatches = RecorderValue(batches);
                    report.baselineDrawCalls = RecorderValue(drawCalls);
                    report.baselineSetPassCalls = RecorderValue(setPassCalls);
                }
                StartStressEffects();
                while (!manager.HasResult)
                {
                    if (manager.Error != null) throw new InvalidOperationException(manager.Error);
                    if (Time.realtimeSinceStartupAsDouble - duelStart > 90)
                        throw new TimeoutException("Duel " + index + " exceeded 90 seconds.");
                    SampleFrame();
                    record.frames++;
                    record.peakMemory = Math.Max(record.peakMemory, MemoryNow());
                    aggregatePeak = Math.Max(aggregatePeak, record.peakMemory);
                    if (Time.realtimeSinceStartupAsDouble <= stressUntil) RestartStressEffects(ref nextBurst);
                    else StopStressEffects();
                    if (DriveHumanSeat()) record.decisions++;
                    yield return null;
                }

                yield return WaitFrames(30);
                StopStressEffects();
                record.seconds = Time.realtimeSinceStartupAsDouble - duelStart;
                var duelFrames = frameSeconds.Skip(frameStart).ToArray();
                record.frames = duelFrames.Length;
                record.averageFps = AverageFps(duelFrames);
                record.onePercentLowFps = OnePercentLowFps(duelFrames);
                record.averageFrameMs = Average(duelFrames) * 1000.0;
                record.averageCpuFrameMs = Average(cpuFrameMilliseconds.Skip(cpuStart).ToArray());
                record.averageGpuFrameMs = Average(gpuFrameMilliseconds.Skip(gpuStart).ToArray());
                manager.ReturnToLobby();
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby" &&
                    manager.Adapter == null, 20);
                yield return Resources.UnloadUnusedAssets();
                yield return WaitFrames(30);
                record.memoryAfterLobby = MemoryNow();
                record.liveObjectDelta = CountLiveObjects() - baselineLiveObjects;
                maxLiveObjects = Math.Max(maxLiveObjects, CountLiveObjects());
                report.duels.Add(record);
                Progress("duel-" + index + "-complete decisions=" + record.decisions +
                    " memory=" + record.memoryAfterLobby);
                Debug.Log("DUELVERSE_PERF_DUEL " + index + " decisions=" + record.decisions +
                    " memory=" + record.memoryAfterLobby + " growth=" +
                    (record.memoryAfterLobby - report.duels[0].memoryBefore));
                if (index == 1) report.firstDuelLobbyMemoryBytes = record.memoryAfterLobby;
                if (index == DuelCount) report.tenthDuelLobbyMemoryBytes = record.memoryAfterLobby;
            }

            StopStressEffects();
            report.duelsCompleted = report.duels.Count;
            report.totalDecisions = report.duels.Sum(value => value.decisions);
            report.sampledFrames = frameSeconds.Count;
            report.screenWidth = Screen.width;
            report.screenHeight = Screen.height;
            report.averageFps = AverageFps();
            report.onePercentLowFps = OnePercentLowFps();
            report.averageFrameMs = Average(frameSeconds) * 1000.0;
            report.averageCpuFrameMs = Average(cpuFrameMilliseconds);
            report.averageGpuFrameMs = Average(gpuFrameMilliseconds);
            report.maximumBatches = maximumBatches;
            report.maximumDrawCalls = maximumDrawCalls;
            report.maximumSetPassCalls = maximumSetPassCalls;
            report.stressEffectCount = stressEffectCount;
            report.peakRuntimeMemoryBytes = aggregatePeak;
            report.unityAllocatedMemoryBytes = ReportMemoryNow();
            report.residentMemoryBytes = WorkingSetNow();
            report.tenDuelGrowthBytes = report.tenthDuelLobbyMemoryBytes - report.firstDuelLobbyMemoryBytes;
            report.liveObjectGrowth = maxLiveObjects - baselineLiveObjects;
            report.maxLiveAssetProxyCount = maxLiveObjects;
            report.workingDirectory = Environment.CurrentDirectory;
            report.completed = report.duelsCompleted == DuelCount;
            report.passed = report.completed && report.consoleErrors == 0 &&
                report.averageFps >= 60.0 && report.onePercentLowFps >= 45.0 &&
                report.averageFrameMs <= 16.6 && report.peakRuntimeMemoryBytes <= 3L * 1024 * 1024 * 1024 &&
                report.tenDuelGrowthBytes <= 150L * 1024 * 1024 &&
                (report.maximumBatches <= 0 || report.maximumBatches <= 200);
        }

        private HeuristicDuelBot CreatePilot()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "Duelverse");
            var pack = new CardPackLoader().Scan(Path.Combine(root, "packs")).Single();
            return new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "shared/ignis")));
        }

        private bool DriveHumanSeat()
        {
            var prompt = manager.CurrentPrompt;
            if (prompt == null || manager.HasResult || Player(prompt) != 0) return false;
            manager.Adapter.SubmitResponse(pilot.Decide(prompt, manager.Adapter.QueryAuthoritativeSnapshot(0)));
            manager.Adapter.StepUntilAwaitingOrEnd();
            return true;
        }

        private void StartStressEffects()
        {
            for (int index = 0; index < stressEffectCount; index++)
            {
                var kind = (DuelVfxKind)(index % 5);
                var element = (DuelVfxElement)((index / 5) % 2);
                var effect = DuelVfx.Create(kind, element);
                effect.transform.position = new Vector3((index % 8 - 3.5f) * 2.2f, (index / 8 - 1.5f) * 1.7f, 0);
                stressEffects.Add(effect);
            }
        }
        private void LogRenderInventory()
        {
            var shaders = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null && material.shader != null)
                .GroupBy(material => material.shader.name)
                .OrderByDescending(group => group.Count())
                .Select(group => group.Key + "=" + group.Count());
            int textMeshes = FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
            var textStates = FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Select(text => text.GetComponent<MeshRenderer>())
                .Where(renderer => renderer != null)
                .Select(renderer => typeof(Renderer).GetProperty(
                    "allowGPUDrivenRendering", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(renderer));
            Progress("renderer-inventory textMeshes=" + textMeshes +
                " textGpuDrivenStates=[" + string.Join(",", textStates) + "] shaders=[" +
                string.Join(",", shaders) + "]");
        }

        private void RestartStressEffects(ref double nextBurst)
        {
            if (Time.realtimeSinceStartupAsDouble < nextBurst) return;
            foreach (var effect in stressEffects)
            {
                if (effect == null) continue;
                var graph = effect.GetComponent<VisualEffect>();
                if (graph != null) graph.Reinit();
                foreach (var particles in effect.GetComponentsInChildren<ParticleSystem>())
                {
                    particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particles.Play();
                }
            }
            nextBurst = Time.realtimeSinceStartupAsDouble + .45;
        }

        private void StopStressEffects()
        {
            foreach (var effect in stressEffects) if (effect != null) Destroy(effect);
            stressEffects.Clear();
        }

        private void SampleFrame()
        {
            float delta = Time.unscaledDeltaTime;
            if (delta <= 0 || delta > 1) return;
            frameSeconds.Add(delta);
            FrameTimingManager.CaptureFrameTimings();
            uint count = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
            for (int index = 0; index < count; index++)
            {
                if (timings[index].cpuFrameTime > 0) cpuFrameMilliseconds.Add((float)timings[index].cpuFrameTime);
                if (timings[index].gpuFrameTime > 0) gpuFrameMilliseconds.Add((float)timings[index].gpuFrameTime);
            }
            maximumBatches = Math.Max(maximumBatches, RecorderValue(batches));
            maximumDrawCalls = Math.Max(maximumDrawCalls, RecorderValue(drawCalls));
            maximumSetPassCalls = Math.Max(maximumSetPassCalls, RecorderValue(setPassCalls));
        }

        private long MemoryNow()
        {
            return Math.Max(UnityAllocatedMemoryNow(), WorkingSetNow());
        }

        private static long UnityAllocatedMemoryNow() => Profiler.GetTotalAllocatedMemoryLong();
        private long WorkingSetNow()
        {
            process.Refresh();
            return process.WorkingSet64;
        }

        private static long ReportMemoryNow() => Profiler.GetTotalAllocatedMemoryLong();
        private static long CountLiveObjects() => Resources.FindObjectsOfTypeAll<Object>().LongLength;

        private double AverageFps()
        {
            return AverageFps(frameSeconds);
        }

        private double OnePercentLowFps()
        {
            return OnePercentLowFps(frameSeconds);
        }

        private static double AverageFps(IReadOnlyCollection<float> frames)
        {
            double seconds = frames.Sum(value => (double)value);
            return seconds <= 0 ? 0 : frames.Count / seconds;
        }

        private static double OnePercentLowFps(IReadOnlyCollection<float> frames)
        {
            if (frames.Count == 0) return 0;
            var sorted = frames.OrderByDescending(value => value).ToArray();
            int count = Math.Max(1, sorted.Length / 100);
            double slowestSeconds = sorted.Take(count).Average(value => (double)value);
            return 1.0 / slowestSeconds;
        }

        private static double Average(IReadOnlyCollection<float> values) =>
            values.Count == 0 ? 0 : values.Average(value => (double)value);

        private static int RecorderValue(ProfilerRecorder recorder) =>
            recorder.Valid ? checked((int)Math.Max(0, recorder.LastValue)) : 0;

        private static ProfilerRecorder OpenRecorder(params string[] names)
        {
            foreach (string name in names)
            {
                var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, name, 1);
                if (recorder.Valid) return recorder;
                recorder.Dispose();
            }
            return default;
        }

        private IEnumerator WaitFrames(int count)
        {
            for (int index = 0; index < count; index++) yield return null;
        }

        private IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("Timed out waiting for packaged state.");
                yield return null;
            }
        }

        private static byte Player(DuelPrompt prompt)
        {
            if (prompt is IdleCommandPrompt idle) return idle.Player;
            if (prompt is BattleCommandPrompt battle) return battle.Player;
            if (prompt is ChainPrompt chain) return chain.Player;
            if (prompt is EffectYesNoPrompt effect) return effect.Player;
            if (prompt is YesNoPrompt yesNo) return yesNo.Player;
            if (prompt is OptionPrompt option) return option.Player;
            if (prompt is PositionPrompt position) return position.Player;
            if (prompt is PlacePrompt place) return place.Player;
            if (prompt is CardSelectionPrompt cards) return cards.Player;
            if (prompt is TributePrompt tribute) return tribute.Player;
            if (prompt is SelectUnselectPrompt select) return select.Player;
            if (prompt is SumSelectionPrompt sum) return sum.Player;
            throw new InvalidOperationException("Unsupported prompt " + prompt.MessageType);
        }

        private void CountLog(string message, string stack, LogType type)
        {
            if (type == LogType.Warning) report.consoleWarnings++;
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                report.consoleErrors++;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= CountLog;
        }

        private void WriteAndQuit()
        {
            try
            {
                string path = Environment.GetEnvironmentVariable("DUELVERSE_PERF_RESULT");
                if (string.IsNullOrWhiteSpace(path)) path = "/tmp/duelverse-t54-performance.json";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonUtility.ToJson(report, true));
                Progress("report-written passed=" + report.passed);
                Debug.Log("DUELVERSE_PERF_RESULT " + (report.passed ? "PASS" : "FAIL") +
                    " duels=" + report.duelsCompleted + " fps=" + report.averageFps.ToString("F2") +
                    " low1=" + report.onePercentLowFps.ToString("F2") +
                    " frame_ms=" + report.averageFrameMs.ToString("F2") +
                    " batches=" + report.maximumBatches +
                    " peak_mb=" + (report.peakRuntimeMemoryBytes / 1048576L) +
                    " growth_mb=" + (report.tenDuelGrowthBytes / 1048576L));
            }
            catch (Exception exception)
            {
                Debug.LogError("DUELVERSE_PERF_REPORT_FAILED " + exception);
                report.passed = false;
            }
            batches.Dispose();
            drawCalls.Dispose();
            setPassCalls.Dispose();
            process?.Dispose();
            finished = true;
            Application.Quit(report.passed ? 0 : 1);
        }

        private void Progress(string message)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(progressPath)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(progressPath));
                File.AppendAllText(progressPath,
                    DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine);
            }
            catch
            {
                // Progress output is diagnostic and must not alter the measured run.
            }
        }
    }
}
#endif
