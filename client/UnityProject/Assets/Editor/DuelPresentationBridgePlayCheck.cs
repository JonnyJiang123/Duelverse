using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.VFX;

[InitializeOnLoad]
public static class DuelPresentationBridgePlayCheck
{
    public static int issues;
    static DuelPresentationBridgePlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-presentationBridgeCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) => { if (type == LogType.Warning || type == LogType.Error || type == LogType.Exception) issues++; };
            new GameObject("Bridge test").AddComponent<DuelPresentationBridgeCheckRunner>();
        };
        if (!SessionState.GetBool("PresentationBridgeStarted", false))
        {
            SessionState.SetBool("PresentationBridgeStarted", true);
            EditorApplication.delayCall += () => { EditorSceneManager.OpenScene("Assets/Game/Arena/DuelArena.unity"); EditorApplication.isPlaying = true; };
        }
    }
    public static void Fail(string message) { Debug.LogError("PRESENTATION_BRIDGE_CHECK_FAILED " + message); EditorApplication.Exit(1); }
}
public sealed class DuelPresentationBridgeCheckRunner : MonoBehaviour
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
        var source = new LocInfoDto(0, 4, 0, 1); var target = new LocInfoDto(1, 4, 0, 1);
        var adapter = new Adapter { Snapshot = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 }, new[] {
            new DuelCardState(90000001, 0, 0, 4, 0, 1, true), new DuelCardState(90000002, 1, 1, 4, 0, 1, true)
        }, 1, 0, 4) };
        var board = FindFirstObjectByType<VisualBoardState>(); board.Bind(adapter, 0); board.SynchronizeAfterStep();
        if (board.MonsterAt(0, 4, 0) == null || board.MonsterAt(1, 4, 0) == null) { DuelPresentationBridgePlayCheck.Fail("3D monsters missing from arena"); yield break; }
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../..")); string pack = Path.Combine(repo, "content/packs/astral_genesis");
        var resolver = PresentationResolver.LoadDirectory(Path.Combine(pack, "presentations")); var bridge = gameObject.AddComponent<DuelPresentationBridge>();
        using (var db = new SqliteRepository(Path.Combine(pack, "cards.cdb"))) bridge.Bind(adapter, board, resolver, db.ReadAllCards(), 0);
        var camera = Camera.main; var originalPosition = camera.transform.position;
        adapter.Fire(new CardLocationEvent(60, 90000001, source), new EmptyEvent(61));
        yield return new WaitForSecondsRealtime(.4f);
        var director = GetComponent<PresentationDirector>();
        if (director == null || !director.IsPlaying || Vector3.Distance(camera.transform.position, originalPosition) < .1f)
        { DuelPresentationBridgePlayCheck.Fail("summon did not trigger cinematic camera"); yield break; }
        yield return new WaitForSecondsRealtime(2f);
        adapter.Fire(new AttackEvent(source, target)); adapter.Fire(new EmptyEvent(113));
        // The attack camera track lasts exactly 1.2s; sampling at its end races
        // the lease disposal and can observe the restored home camera. Sample in
        // the middle of the cut instead.
        yield return new WaitForSecondsRealtime(.8f);
        var monster = board.MonsterAt(0, 4, 0); var mouth = monster.GetComponentsInChildren<Transform>(true).First(x => x.name == "Socket_Mouth");
        if (!director.IsPlaying || mouth.GetComponentInChildren<VisualEffect>() == null || Vector3.Distance(camera.transform.position, originalPosition) < .1f)
        { DuelPresentationBridgePlayCheck.Fail("attack did not cut to mouth and fire beam"); yield break; }
        yield return new WaitForSecondsRealtime(2.2f); bridge.Unbind(); board.Unbind();
        if (DuelPresentationBridgePlayCheck.issues != 0 || Time.timeScale != 1) { DuelPresentationBridgePlayCheck.Fail("Console issue or hitstop not restored"); yield break; }
        Debug.Log("PRESENTATION_BRIDGE_CHECK_PASSED arena, summon and attack through engine event callbacks"); EditorApplication.Exit(0);
    }
}
