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

        private readonly List<float> frameSeconds = new List<float>(20000);
        private readonly List<float> cpuFrameMilliseconds = new List<float>(20000);
        private readonly List<float> gpuFrameMilliseconds = new List<float>(20000);
        private readonly FrameTiming[] timings = new FrameTiming[8];
        private readonly PerformanceMetricsCollector.Report report = new PerformanceMetricsCollector.Report();
        private readonly PerformanceStressDriver stressDriver = new PerformanceStressDriver();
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
            batches = PerformanceMetricsCollector.OpenRecorder("Batches Count", "Batches");
            drawCalls = PerformanceMetricsCollector.OpenRecorder("Draw Calls Count", "Draw Calls");
            setPassCalls = PerformanceMetricsCollector.OpenRecorder("SetPass Calls Count", "SetPass Calls");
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
            baselineLiveObjects = PerformanceMetricsCollector.CountLiveObjects();
            maxLiveObjects = baselineLiveObjects;

            long aggregatePeak = PerformanceMetricsCollector.MemoryNow(process);
            for (int index = 1; index <= DuelCount && !finished; index++)
            {
                Progress("duel-" + index + "-start");
                var record = new PerformanceMetricsCollector.DuelRecord { number = index, memoryBefore = PerformanceMetricsCollector.MemoryNow(process) };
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
                if (index == 1)
                {
                    // Warm VFX Graph / decal shader variants off the measured
                    // window; otherwise the first duel's compilation stalls pollute
                    // the 1% low metric instead of measuring steady-state play.
                    Progress("vfx-warmup");
                    stressDriver.Start(stressEffectCount);
                    for (int warmup = 0; warmup < 30; warmup++) yield return null;
                    stressDriver.Stop();
                    yield return null;
                }
                if (index == 1) LogRenderInventory();

                double duelStart = Time.realtimeSinceStartupAsDouble;
                double stressUntil = duelStart + 2.1;
                double nextBurst = duelStart;
                if (index == 1)
                {
                    report.baselineBatches = PerformanceMetricsCollector.RecorderValue(batches);
                    report.baselineDrawCalls = PerformanceMetricsCollector.RecorderValue(drawCalls);
                    report.baselineSetPassCalls = PerformanceMetricsCollector.RecorderValue(setPassCalls);
                }
                stressDriver.Start(stressEffectCount);
                for (int probe = 0; probe < 3; probe++) yield return null;
                Progress("stress-peak batches=" + PerformanceMetricsCollector.RecorderValue(batches) +
                    " draws=" + PerformanceMetricsCollector.RecorderValue(drawCalls) +
                    " setpass=" + PerformanceMetricsCollector.RecorderValue(setPassCalls) +
                    " renderers=" + CountActiveRenderers() + " particles=" + stressDriver.Count);
                while (!manager.HasResult)
                {
                    if (manager.Error != null) throw new InvalidOperationException(manager.Error);
                    if (Time.realtimeSinceStartupAsDouble - duelStart > 90)
                        throw new TimeoutException("Duel " + index + " exceeded 90 seconds.");
                    PerformanceMetricsCollector.SampleFrame(frameSeconds, cpuFrameMilliseconds, gpuFrameMilliseconds,
                        timings, batches, drawCalls, setPassCalls,
                        ref maximumBatches, ref maximumDrawCalls, ref maximumSetPassCalls);
                    int nowBatches = PerformanceMetricsCollector.RecorderValue(batches);
                    if (nowBatches >= 200)
                        Progress("batch-spike duel=" + index + " batches=" + nowBatches +
                            " stress=" + (Time.realtimeSinceStartupAsDouble <= stressUntil) +
                            " renderers=" + CountActiveRenderers());
                    record.frames++;
                    record.peakMemory = Math.Max(record.peakMemory, PerformanceMetricsCollector.MemoryNow(process));
                    aggregatePeak = Math.Max(aggregatePeak, record.peakMemory);
                    if (Time.realtimeSinceStartupAsDouble <= stressUntil) stressDriver.Restart(ref nextBurst);
                    else stressDriver.Stop();
                    if (DriveHumanSeat()) record.decisions++;
                    yield return null;
                }

                yield return WaitFrames(30);
                stressDriver.Stop();
                record.seconds = Time.realtimeSinceStartupAsDouble - duelStart;
                var duelFrames = frameSeconds.Skip(frameStart).ToArray();
                record.frames = duelFrames.Length;
                record.averageFps = PerformanceMetricsCollector.AverageFps(duelFrames);
                record.onePercentLowFps = PerformanceMetricsCollector.OnePercentLowFps(duelFrames);
                record.averageFrameMs = PerformanceMetricsCollector.Average(duelFrames) * 1000.0;
                record.averageCpuFrameMs = PerformanceMetricsCollector.Average(cpuFrameMilliseconds.Skip(cpuStart).ToArray());
                record.averageGpuFrameMs = PerformanceMetricsCollector.Average(gpuFrameMilliseconds.Skip(gpuStart).ToArray());
                manager.ReturnToLobby();
                yield return WaitUntil(() => SceneManager.GetActiveScene().name == "Lobby" &&
                    manager.Adapter == null, 20);
                yield return Resources.UnloadUnusedAssets();
                yield return WaitFrames(30);
                record.memoryAfterLobby = PerformanceMetricsCollector.MemoryNow(process);
                record.liveObjectDelta = PerformanceMetricsCollector.CountLiveObjects() - baselineLiveObjects;
                maxLiveObjects = Math.Max(maxLiveObjects, PerformanceMetricsCollector.CountLiveObjects());
                report.duels.Add(record);
                Progress("duel-" + index + "-complete decisions=" + record.decisions +
                    " memory=" + record.memoryAfterLobby);
                Debug.Log("DUELVERSE_PERF_DUEL " + index + " decisions=" + record.decisions +
                    " memory=" + record.memoryAfterLobby + " growth=" +
                    (record.memoryAfterLobby - report.duels[0].memoryBefore));
                if (index == 1) report.firstDuelLobbyMemoryBytes = record.memoryAfterLobby;
                if (index == DuelCount) report.tenthDuelLobbyMemoryBytes = record.memoryAfterLobby;
            }

            stressDriver.Stop();
            report.duelsCompleted = report.duels.Count;
            report.totalDecisions = report.duels.Sum(value => value.decisions);
            report.sampledFrames = frameSeconds.Count;
            report.screenWidth = Screen.width;
            report.screenHeight = Screen.height;
            report.averageFps = PerformanceMetricsCollector.AverageFps(frameSeconds);
            report.onePercentLowFps = PerformanceMetricsCollector.OnePercentLowFps(frameSeconds);
            report.averageFrameMs = PerformanceMetricsCollector.Average(frameSeconds) * 1000.0;
            report.averageCpuFrameMs = PerformanceMetricsCollector.Average(cpuFrameMilliseconds);
            report.averageGpuFrameMs = PerformanceMetricsCollector.Average(gpuFrameMilliseconds);
            report.maximumBatches = maximumBatches;
            report.maximumDrawCalls = maximumDrawCalls;
            report.maximumSetPassCalls = maximumSetPassCalls;
            report.stressEffectCount = stressEffectCount;
            report.peakRuntimeMemoryBytes = aggregatePeak;
            report.unityAllocatedMemoryBytes = PerformanceMetricsCollector.UnityAllocatedMemoryNow();
            report.residentMemoryBytes = PerformanceMetricsCollector.WorkingSetNow(process);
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

        private void StopStressEffects()
        {
            stressDriver.Stop();
        }

        private static int CountActiveRenderers()
        {
            int count = 0;
            foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (renderer != null && renderer.enabled) count++;
            return count;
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
