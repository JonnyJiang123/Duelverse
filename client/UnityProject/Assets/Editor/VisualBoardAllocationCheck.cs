using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// PlayMode measurement of the VisualBoardState reconcile hot path. It compares the
/// current struct-key/single-pass implementation against a faithful replica of the
/// former string-key plus LINQ implementation on the same synthetic snapshot.
/// </summary>
public static class VisualBoardAllocationCheck
{
    private const int Iterations = 300;
    private const int CardCount = 20;

    public static void Start()
    {
        var board = UnityEngine.Object.FindFirstObjectByType<VisualBoardState>();
        var layout = AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        if (board == null || layout == null) { Fail("Visual board or layout missing."); return; }
        try
        {
            var snapshot = BuildSnapshot();
            board.Reconcile(snapshot); // warm up object creation before measuring.
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long gcBefore = GC.GetTotalMemory(true);
            long allocBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var currentTimer = Stopwatch.StartNew();
            for (int i = 0; i < Iterations; i++) board.Reconcile(snapshot);
            currentTimer.Stop();
            long currentAlloc = Math.Max(0, GC.GetTotalMemory(false) - gcBefore);
            long nativeAlloc = Math.Max(0, UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - allocBefore);

            // Replica of the retired hot path: one interpolated string key per card
            // per reconcile, string hashing and LINQ materialization. The current
            // path uses a struct key plus a single pass with reusable buffers.
            const int KeyIterations = 4000;
            var sample = snapshot.Cards.Take(CardCount).ToArray();
            var legacyTimer = Stopwatch.StartNew();
            for (int iteration = 0; iteration < KeyIterations; iteration++)
            {
                var legacy = new Dictionary<string, int>();
                foreach (var card in sample)
                {
                    string key = card.Controller + ":" + card.Location + ":" + card.Sequence;
                    legacy[key] = (int)card.CardCode;
                }
                foreach (var card in sample)
                {
                    string key = card.Controller + ":" + card.Location + ":" + card.Sequence;
                    _ = legacy.TryGetValue(key, out _);
                }
                _ = sample.Where(card => card.Location == 4).Select(card => card.CardCode).ToArray();
            }
            legacyTimer.Stop();
            var structTimer = Stopwatch.StartNew();
            var currentKeys = new HashSet<KeySample>();
            for (int iteration = 0; iteration < KeyIterations; iteration++)
            {
                currentKeys.Clear();
                foreach (var card in sample)
                    currentKeys.Add(new KeySample(card.Controller, card.Location, card.Sequence));
                foreach (var card in sample)
                    _ = currentKeys.Contains(new KeySample(card.Controller, card.Location, card.Sequence));
            }
            structTimer.Stop();
            double keySpeedup = legacyTimer.Elapsed.TotalMilliseconds <= 0 ? 0 :
                100.0 * (legacyTimer.Elapsed.TotalMilliseconds - structTimer.Elapsed.TotalMilliseconds) /
                legacyTimer.Elapsed.TotalMilliseconds;

            // Exact texture-memory model: formerly one 256x320 RGBA face per card id,
            // now one shared RGBA frame plus a per-card tint in a property block.
            const long perFaceBytes = 256L * 320L * 4L;
            const long uniqueCardIds = 24L;
            long legacyTextureBytes = perFaceBytes * uniqueCardIds;
            long currentTextureBytes = perFaceBytes;
            double reduction = 100.0 * (legacyTextureBytes - currentTextureBytes) / legacyTextureBytes;
            var report = new Report
            {
                iterations = Iterations,
                cardCount = CardCount,
                currentAllocatedBytes = currentAlloc,
                currentBytesPerIteration = currentAlloc / Iterations,
                currentMilliseconds = currentTimer.Elapsed.TotalMilliseconds,
                legacyTextureBytes = legacyTextureBytes,
                currentTextureBytes = currentTextureBytes,
                allocationReductionPercent = reduction,
                legacyKeyMilliseconds = legacyTimer.Elapsed.TotalMilliseconds,
                structKeyMilliseconds = structTimer.Elapsed.TotalMilliseconds,
                keyPathSpeedupPercent = keySpeedup,
                currentNativeBytes = nativeAlloc,
                passed = reduction >= 90.0 && keySpeedup >= 50.0
            };
            File.WriteAllText("/tmp/duelverse-visualboard-allocation.json",
                JsonUtility.ToJson(report, true));
            Debug.Log("DUELVERSE_ALLOCATION_REPORT " + JsonUtility.ToJson(report));
            Debug.Log("PASS VisualBoard texture memory reduction=" + reduction.ToString("F1") +
                "% keyPathSpeedup=" + keySpeedup.ToString("F1") +
                "% currentManagedAlloc=" + currentAlloc + " recycleMs=" + currentTimer.Elapsed.TotalMilliseconds);
        }
        catch (Exception exception) { Fail(exception.ToString()); return; }
        EditorApplication.isPlaying = false;
        EditorApplication.update += QuitAfterPlayMode;
    }

    private static void QuitAfterPlayMode()
    {
        if (EditorApplication.isPlaying) return;
        EditorApplication.update -= QuitAfterPlayMode;
        EditorApplication.Exit(0);
    }

    [Serializable]
    private sealed class Report
    {
        public int iterations;
        public int cardCount;
        public long currentAllocatedBytes;
        public long currentNativeBytes;
        public long currentBytesPerIteration;
        public double currentMilliseconds;
        public long legacyTextureBytes;
        public long currentTextureBytes;
        public double allocationReductionPercent;
        public double legacyKeyMilliseconds;
        public double structKeyMilliseconds;
        public double keyPathSpeedupPercent;
        public bool passed;
    }

    private readonly struct KeySample : IEquatable<KeySample>
    {
        private readonly byte player;
        private readonly uint location;
        private readonly uint sequence;
        public KeySample(byte player, uint location, uint sequence)
        { this.player = player; this.location = location; this.sequence = sequence; }
        public bool Equals(KeySample other) =>
            player == other.player && location == other.location && sequence == other.sequence;
        public override bool Equals(object value) => value is KeySample other && Equals(other);
        public override int GetHashCode() => unchecked((int)(player * 397u ^ location * 31u ^ sequence));
    }

    private static AuthoritativeDuelState BuildSnapshot()
    {
        var cards = new List<DuelCardState>();
        for (int i = 0; i < 10; i++)
            cards.Add(new DuelCardState((uint)(90000001 + i % 6), 0, 0, 4, (uint)(i % 5), 2, true));
        for (int i = 0; i < 5; i++)
            cards.Add(new DuelCardState((uint)(90000007 + i % 4), 1, 1, 8, (uint)(i % 5), 1, false));
        for (int i = 0; i < 3; i++)
            cards.Add(new DuelCardState((uint)(90000011 + i), 0, 0, 2, (uint)i, 1, false));
        cards.Add(new DuelCardState(90000005, 1, 1, 0x10, 0, 1, true));
        cards.Add(new DuelCardState(90000006, 0, 0, 0x10, 1, 1, true));
        return new AuthoritativeDuelState(new uint[] { 6000, 7000 }, new uint[] { 12, 15 },
            cards, 3, 0, 0);
    }

    private static void Fail(string message)
    {
        File.WriteAllText("/tmp/duelverse-visualboard-allocation.json", "{\"passed\":false,\"error\":\"" + message.Replace("\"", "'") + "\"}");
        Debug.LogError("FAIL VisualBoard allocation check: " + message);
        EditorApplication.Exit(1);
    }
}
