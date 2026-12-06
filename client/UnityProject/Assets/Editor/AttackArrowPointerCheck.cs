using System;
using System.Collections.Generic;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class AttackArrowPointerCheck
{
    static AttackArrowController arrow;
    static BoardLayoutConfig layout;
    static FakeAdapter fake;
    static Mouse mouse;
    static int stage, frame;
    static double deadline;
    static Vector2 end;
    public static void Start()
    {
        arrow = UnityEngine.Object.FindFirstObjectByType<AttackArrowController>();
        layout = AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        var state = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 }, new[] {
            new DuelCardState(90000007, 0, 0, 4, 0, 1, true, 1800, 1000),
            new DuelCardState(90000005, 1, 1, 4, 0, 1, true, 1700, 1000)
        }, 1, 0, 0);
        fake = new FakeAdapter(state); arrow.Bind(fake, 0);
        fake.Raise(new BattleCommandPrompt(0, Array.Empty<EffectOption>(), new[] { new AttackOption(new PromptCard(90000007, 0, 4, 0), false) }, false, false));
        mouse = InputSystem.AddDevice<Mouse>(); stage = 0; frame = Time.frameCount; deadline = EditorApplication.timeSinceStartup + 6;
        EditorApplication.update += Tick;
    }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Pointer input verification did not complete");
            if (Time.frameCount <= frame) return;
            frame = Time.frameCount;
            if (stage == 0)
            {
                var start = (Vector2)Camera.main.WorldToScreenPoint(layout.GetSlot(BoardZone.Monster, 0, 0).position);
                end = (Vector2)Camera.main.WorldToScreenPoint(layout.GetSlot(BoardZone.Monster, 1, 0).position);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = start }.WithButton(MouseButton.Left)); stage++;
            }
            else if (stage == 1)
            {
                Require(arrow.IsDragging, "Pointer press did not start dragging");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = end }.WithButton(MouseButton.Left)); stage++;
            }
            else if (stage == 2)
            {
                Require(arrow.Preview.Contains("+100"), "Pointer drag did not update battle estimate");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = end }); stage++;
            }
            else
            {
                Require(fake.Response != null && !arrow.IsDragging, "Pointer release did not submit attack");
                Debug.Log("Validated real input-system press, drag, preview and release across rendered frames."); Cleanup();
            }
        }
        catch (Exception e) { Debug.LogException(e); Cleanup(); }
    }
    static void Cleanup() { EditorApplication.update -= Tick; arrow.Unbind(); InputSystem.RemoveDevice(mouse); }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        private readonly AuthoritativeDuelState state;
        public FakeAdapter(AuthoritativeDuelState value) { state = value; }
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested;
        public DuelResponseDto Response;
        public void Raise(DuelPrompt value) { OnPromptRequested?.Invoke(value); }
        public void InitializeDuel(DuelStartConfig config) { }
        public void SubmitResponse(DuelResponseDto response) { Response = response; }
        public void StepUntilAwaitingOrEnd() { }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => state.ForViewer(viewerTeam);
        public void Dispose() { }
    }
}
