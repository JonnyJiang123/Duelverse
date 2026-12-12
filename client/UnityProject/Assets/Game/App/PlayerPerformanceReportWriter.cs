#if DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Duelverse.App
{
    public sealed partial class PlayerPerformanceRunner
    {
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
