using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace Duelverse.App
{
    /// <summary>
    /// Frame timing, render-inventory and memory aggregation for the performance gate.
    /// Pure measurement code split out of PlayerPerformanceRunner to keep files under
    /// the 400-line guideline in AGENTS.md.
    /// </summary>
    public static class PerformanceMetricsCollector
    {
        [Serializable]
        public sealed class DuelRecord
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
        public sealed class Report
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
            public int peakAddressableHandles;
            public int activeAddressableHandles;
            public int baselineMeshCount;
            public int finalMeshCount;
            public int baselineMaterialCount;
            public int finalMaterialCount;
            public int baselineFontCount;
            public int finalFontCount;
            public string workingDirectory;
            public List<DuelRecord> duels = new List<DuelRecord>();
        }

        public static void SampleFrame(
            List<float> frameSeconds,
            List<float> cpuFrameMilliseconds,
            List<float> gpuFrameMilliseconds,
            FrameTiming[] timings,
            ProfilerRecorder batches,
            ProfilerRecorder drawCalls,
            ProfilerRecorder setPassCalls,
            ref int maximumBatches,
            ref int maximumDrawCalls,
            ref int maximumSetPassCalls)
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

        public static long MemoryNow(Process process)
        {
            return Math.Max(UnityAllocatedMemoryNow(), WorkingSetNow(process));
        }

        public static long UnityAllocatedMemoryNow() => Profiler.GetTotalAllocatedMemoryLong();

        public static long WorkingSetNow(Process process)
        {
            process.Refresh();
            return process.WorkingSet64;
        }

        public static long CountLiveObjects() => Resources.FindObjectsOfTypeAll<Object>().LongLength;

        public static double AverageFps(IReadOnlyCollection<float> frames)
        {
            double seconds = frames.Sum(value => (double)value);
            return seconds <= 0 ? 0 : frames.Count / seconds;
        }

        public static double OnePercentLowFps(IReadOnlyCollection<float> frames)
        {
            if (frames.Count == 0) return 0;
            var sorted = frames.OrderByDescending(value => value).ToArray();
            int count = Math.Max(1, sorted.Length / 100);
            double slowestSeconds = sorted.Take(count).Average(value => (double)value);
            return 1.0 / slowestSeconds;
        }

        public static double Average(IReadOnlyCollection<float> values) =>
            values.Count == 0 ? 0 : values.Average(value => (double)value);

        public static int RecorderValue(ProfilerRecorder recorder) =>
            recorder.Valid ? checked((int)Math.Max(0, recorder.LastValue)) : 0;

        public static ProfilerRecorder OpenRecorder(params string[] names)
        {
            foreach (string name in names)
            {
                var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, name, 1);
                if (recorder.Valid) return recorder;
                recorder.Dispose();
            }
            return default;
        }
    }
}
