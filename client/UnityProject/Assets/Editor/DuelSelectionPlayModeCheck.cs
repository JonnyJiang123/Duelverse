using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.UI;

public static class DuelSelectionPlayModeCheck
{
    public static void Run()
    {
        var ui = UnityEngine.Object.FindFirstObjectByType<DuelSelectionController>();
        var board = UnityEditor.AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        Require(ui != null && board != null, "Selection controller missing");
        var state = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 10, 10 }, new[] {
            new DuelCardState(100, 0, 0, 4, 0, 1, true), new DuelCardState(101, 0, 0, 4, 1, 1, true),
            new DuelCardState(999, 1, 1, 8, 0, 8, false), new DuelCardState(90000003, 0, 0, 0x10, 0, 1, true)
        }, 1, 0, 0);
        var adapter = new FakeAdapter(state); ui.Bind(adapter, 0);
        uint mask = uint.MaxValue & ~(1u << 2) & ~(1u << 27);
        ui.Present(new PlacePrompt(0, 2, mask), state); Require(ui.ZoneCount == 2, "Place mask decoded incorrectly");
        Physics.SyncTransforms();
        var point = board.GetSlot(BoardZone.Monster, 0, 2).position + Vector3.up * .12f;
        var ray = new Ray(Camera.main.transform.position, (point - Camera.main.transform.position).normalized);
        Require(Physics.RaycastAll(ray).Any(h => h.collider.GetComponent<DuelSelectionController.ZoneChoice>() != null), "3D place highlight cannot be hit");
        ui.ChooseZone(0, 4, 1); Require(adapter.Response == null, "Unavailable place accepted");
        ui.ChooseZone(0, 4, 2); Require(adapter.Response == null, "Multi-place sent too early");
        ui.ChooseZone(1, 8, 3); Require(Bytes(adapter.Response).SequenceEqual(new byte[] { 0, 4, 2, 1, 8, 3 }), "Place response wrong");
        adapter.Response = null;
        ui.Present(new PositionPrompt(0, 100, 5), state);
        Require(ui.GetComponentsInChildren<Button>().Count(b => b.gameObject.activeInHierarchy) == 2, "Position mask ignored");
        ui.GetComponentsInChildren<Button>().Single(b => b.gameObject.activeInHierarchy && b.name == "表侧守备").onClick.Invoke();
        Require(BitConverter.ToInt32(Bytes(adapter.Response), 0) == 4, "Position response wrong");
        adapter.Response = null;
        var picks = new[] { new CardSelectionOption(999, new LocInfoDto(1, 8, 0, 8)), new CardSelectionOption(90000003, new LocInfoDto(0, 0x10, 0, 1)) };
        ui.Present(new CardSelectionPrompt(0, true, 1, 1, picks), state);
        Require(ui.GetComponentsInChildren<Text>().Any(t => t.gameObject.activeInHierarchy && t.text == "未知卡"), "Opponent set card identity leaked");
        Require(!ui.CanConfirm, "Empty selection accepted"); ui.ToggleCard(1); Require(ui.CanConfirm, "Legal grave selection rejected");
        ui.ConfirmCards(); Require(Bytes(adapter.Response).SequenceEqual(ResponseEncoder.SelectCards(1)), "Card selection response wrong");
        adapter.Response = null;
        var tribute = new[] { new TributeOption(new PromptCard(100, 0, 4, 0), 2), new TributeOption(new PromptCard(101, 0, 4, 1), 1) };
        ui.Present(new TributePrompt(0, false, 2, 2, tribute), state); ui.ToggleCard(1); Require(!ui.CanConfirm, "Insufficient tribute accepted");
        ui.ToggleCard(0); Require(ui.CanConfirm, "Valid weighted tribute rejected"); ui.ConfirmCards();
        Require(Bytes(adapter.Response).SequenceEqual(ResponseEncoder.SelectCards(0, 1)), "Tribute response wrong");
        ui.Unbind();
        Debug.Log("Validated 3D place raycast, position mask, private card selection and weighted tribute responses in PlayMode.");
    }
    static byte[] Bytes(DuelResponseDto dto) => (byte[])typeof(DuelResponseDto).GetProperty("Bytes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(dto);
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        readonly AuthoritativeDuelState state;
        public FakeAdapter(AuthoritativeDuelState state) { this.state = state; }
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested { add { } remove { } }
        public DuelResponseDto Response;
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { Response = response; }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => state.ForViewer(viewerTeam);
        public void Dispose() { }
    }
}
