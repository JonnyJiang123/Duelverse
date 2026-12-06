using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class PresentationSkipStressPlayCheck
{
    public static int Issues;

    static PresentationSkipStressPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-presentationSkipStressCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) =>
            {
                if (type == LogType.Warning || type == LogType.Error || type == LogType.Exception) Issues++;
            };
            new GameObject("Skip stress test").AddComponent<PresentationSkipStressRunner>();
        };
        if (!SessionState.GetBool("PresentationSkipStressStarted", false))
        {
            SessionState.SetBool("PresentationSkipStressStarted", true);
            EditorApplication.delayCall += () =>
            {
                EditorSceneManager.OpenScene("Assets/Game/Arena/DuelArena.unity");
                EditorApplication.isPlaying = true;
            };
        }
    }

    public static void Fail(string message)
    {
        Debug.LogError("PRESENTATION_SKIP_STRESS_FAILED " + message);
        EditorApplication.Exit(1);
    }
}

public sealed class PresentationSkipStressRunner : MonoBehaviour
{
    private sealed class Adapter : IDuelEngineAdapter
    {
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced;
        public event Action<DuelPrompt> OnPromptRequested { add { } remove { } }
        public AuthoritativeDuelState Snapshot;
        public void Fire(params DuelEvent[] events) => OnEventsProduced?.Invoke(events);
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => Snapshot.ForViewer(viewerTeam);
        public void Dispose() { }
    }

    private IEnumerator Start()
    {
        var source = new LocInfoDto(0, 4, 0, 1);
        var adapter = new Adapter();
        var board = FindFirstObjectByType<VisualBoardState>();
        if (board == null || Camera.main == null) { PresentationSkipStressPlayCheck.Fail("arena unavailable"); yield break; }
        adapter.Snapshot = Snapshot(0, 8000);
        board.Bind(adapter, 0);
        board.SynchronizeAfterStep();

        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        string pack = Path.Combine(repository, "content/packs/astral_genesis");
        var bridgeObject = new GameObject("Stress presentation bridge");
        var bridge = bridgeObject.AddComponent<DuelPresentationBridge>();
        using (var database = new SqliteRepository(Path.Combine(pack, "cards.cdb")))
            bridge.Bind(adapter, board, PresentationResolver.LoadDirectory(Path.Combine(pack, "presentations")), database.ReadAllCards(), 0);
        var controls = new GameObject("Stress controls").AddComponent<PresentationControlOverlay>();
        controls.Bind(bridge);

        for (int i = 0; i < 50; i++)
        {
            adapter.Snapshot = Snapshot(i + 1, (uint)(8000 - i));
            adapter.Fire(new CardLocationEvent(60, 90000002, source), new EmptyEvent(61));
            yield return new WaitForSecondsRealtime(.25f + (i % 4) * .1f);
            bridge.RequestSkipCurrent();
            if (!VisibleStateMatches(adapter.Snapshot.ForViewer(0), board.Snapshot))
            { PresentationSkipStressPlayCheck.Fail("authoritative board mismatch at skip " + (i + 1)); yield break; }
            if (FindFirstObjectByType<PresentationDirector>()?.IsPlaying == true || Mathf.Abs(Time.timeScale - 1f) > .001f)
            { PresentationSkipStressPlayCheck.Fail("active presentation or time scale remained at skip " + (i + 1)); yield break; }
        }

        bridge.SetSpeedMode(PresentationSpeedMode.Double);
        if (bridge.SpeedMode != PresentationSpeedMode.Double) { PresentationSkipStressPlayCheck.Fail("2x mode failed"); yield break; }
        bridge.SetSpeedMode(PresentationSpeedMode.Instant);
        if (bridge.SpeedMode != PresentationSpeedMode.Instant) { PresentationSkipStressPlayCheck.Fail("instant mode failed"); yield break; }
        bridge.SetSpeedMode(PresentationSpeedMode.Normal);

        bridge.Unbind();
        board.Unbind();
        Destroy(bridgeObject);
        Destroy(controls.gameObject);
        yield return Resources.UnloadUnusedAssets();
        int residual = FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t =>
            t.name == "Presentation Cinemachine Camera" || t.name.StartsWith("VFX_"));
        if (residual != 0 || PresentationSkipStressPlayCheck.Issues != 0)
        { PresentationSkipStressPlayCheck.Fail("resource leak or console issue: " + residual); yield break; }

        Debug.Log("PRESENTATION_SKIP_STRESS_PASSED 50 mid-presentation skips, speed modes and cleanup");
        EditorApplication.Exit(0);
    }

    private static AuthoritativeDuelState Snapshot(int turn, uint life)
        => new AuthoritativeDuelState(
            new[] { life, 8000u }, new uint[] { 20, 20 },
            new[] { new DuelCardState(90000002, 0, 0, 4, 0, 1, true) }, turn, 0, 4);

    private static bool VisibleStateMatches(AuthoritativeDuelState expected, AuthoritativeDuelState actual)
    {
        if (actual == null || expected.TurnNumber != actual.TurnNumber || !expected.LifePoints.SequenceEqual(actual.LifePoints)) return false;
        return expected.Cards.Count == actual.Cards.Count && expected.Cards.Zip(actual.Cards, (a, b) =>
            a.CardCode == b.CardCode && a.Controller == b.Controller && a.Location == b.Location &&
            a.Sequence == b.Sequence && a.Position == b.Position).All(value => value);
    }
}
