using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class DuelHudPointerCheck
{
    static DuelHud hud;
    static VisualBoardState board;
    static BoardLayoutConfig layout;
    static Mouse mouse;
    static int stage, frame;
    static double ready, deadline;
    public static void Start()
    {
        hud = UnityEngine.Object.FindFirstObjectByType<DuelHud>(); board = UnityEngine.Object.FindFirstObjectByType<VisualBoardState>();
        layout = AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        using (var db = new SqliteRepository(Path.Combine(pack.DirectoryPath, pack.Manifest.Database))) hud.SetCardCatalog(db.ReadAllCards());
        var cards = new[] { new DuelCardState(90000007, 1, 1, 4, 0, 1, true, 2100, 1000), new DuelCardState(90000021, 1, 1, 8, 0, 8, false) };
        var state = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 }, cards, 1, 0, 4);
        var adapter = new FakeAdapter(state); board.Reconcile(state); hud.Bind(adapter, 0); hud.Synchronize();
        mouse = InputSystem.AddDevice<Mouse>(); stage = 0; frame = Time.frameCount; ready = EditorApplication.timeSinceStartup + 1; deadline = ready + 5;
        EditorApplication.update += Tick;
    }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("HUD pointer verification timed out");
            if (EditorApplication.timeSinceStartup < ready || Time.frameCount <= frame) return;
            frame = Time.frameCount;
            if (stage == 0) { Move(BoardZone.Monster); stage++; }
            else if (stage == 1) { Require(hud.DetailText.Contains("2100"), "Mouse did not reveal boosted monster"); Move(BoardZone.SpellTrap); stage++; }
            else { Require(hud.DetailText == "未知里侧卡", "Mouse exposed opponent facedown card"); Debug.Log("Validated real pointer hover over boosted monster and opponent facedown card."); Cleanup(); }
        }
        catch (Exception e) { Debug.LogException(e); Cleanup(); }
    }
    static void Move(BoardZone zone)
    {
        var world = layout.GetSlot(zone, 1, 0).position + Vector3.up * 1.53f;
        var screen = (Vector2)Camera.main.WorldToScreenPoint(world);
        InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
    }
    static void Cleanup() { EditorApplication.update -= Tick; hud.Unbind(); InputSystem.RemoveDevice(mouse); }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        readonly AuthoritativeDuelState state; public FakeAdapter(AuthoritativeDuelState value) { state = value; }
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested { add { } remove { } }
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => state.ForViewer(viewerTeam);
        public void Dispose() { }
    }
}
