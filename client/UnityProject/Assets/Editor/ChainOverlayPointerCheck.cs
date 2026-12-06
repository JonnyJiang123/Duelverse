using System;
using System.Collections.Generic;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

public static class ChainOverlayPointerCheck
{
    static ChainResponseOverlay ui;
    static FakeAdapter adapter;
    static Mouse mouse;
    static int stage, frame;
    static double next, deadline;
    public static void Start()
    {
        ui = UnityEngine.Object.FindFirstObjectByType<ChainResponseOverlay>(); adapter = new FakeAdapter(); ui.Bind(adapter, 0);
        var options = new[] { new ChainOption(90000023, new LocInfoDto(0, 8, 0, 8), 9, 0) };
        adapter.Raise(new ChainPrompt(0, 0, false, 0, 0, options)); ui.Synchronize();
        mouse = InputSystem.AddDevice<Mouse>(); stage = 0; frame = Time.frameCount;
        next = EditorApplication.timeSinceStartup + 1; deadline = next + 5; EditorApplication.update += Tick;
    }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Chain pointer verification timed out");
            if (EditorApplication.timeSinceStartup < next || Time.frameCount <= frame) return;
            frame = Time.frameCount;
            if (stage == 0) { Click("隐藏窗口查看盘面"); Require(ui.IsHidden, "Hide did not respond to click"); stage++; }
            else if (stage == 1) { Click("恢复"); Require(!ui.IsHidden, "Restore did not respond to click"); stage++; }
            else if (stage == 2) { InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right)); stage++; }
            else
            {
                var bytes = (byte[])typeof(DuelResponseDto).GetProperty("Bytes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter.Response);
                Require(BitConverter.ToInt32(bytes, 0) == -1 && !ui.HasPrompt, "Right click did not cancel response");
                Debug.Log("Validated rendered chain hide/restore clicks and right-click cancellation via input system."); Cleanup();
            }
        }
        catch (Exception e) { Debug.LogException(e); Cleanup(); }
    }
    static void Click(string name)
    {
        var button = Array.Find(ui.GetComponentsInChildren<Button>(), b => b.gameObject.activeInHierarchy && b.name == name);
        Require(button != null, "Button missing: " + name);
        Canvas.ForceUpdateCanvases();
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left, position = RectTransformUtility.WorldToScreenPoint(null, button.transform.position) };
        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
        Require(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(button.transform), "Button raycast missed: " + name);
        ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }
    static void Cleanup() { EditorApplication.update -= Tick; ui.Unbind(); InputSystem.RemoveDevice(mouse); }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested;
        public DuelResponseDto Response;
        public void Raise(DuelPrompt prompt) { OnPromptRequested?.Invoke(prompt); }
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { Response = response; }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
