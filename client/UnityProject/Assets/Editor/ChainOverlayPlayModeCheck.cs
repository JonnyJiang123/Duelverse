using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.UI;

public static class ChainOverlayPlayModeCheck
{
    public static void Run()
    {
        var ui = UnityEngine.Object.FindFirstObjectByType<ChainResponseOverlay>(); Require(ui != null, "Chain overlay missing");
        var fake = new FakeAdapter(); ui.Bind(fake, 0);
        var options = new[] { new ChainOption(90000023, new LocInfoDto(0, 8, 0, 8), 9, 0) };
        var chain = new ChainingEvent(90000021, new LocInfoDto(1, 8, 0, 1), 1, 8, 0, 9, 1);
        fake.RaiseEvents(new DuelEvent[] { chain }); fake.RaisePrompt(new ChainPrompt(0, 0, false, 0, 0, options)); ui.Synchronize();
        Require(ui.HasPrompt && ui.StackCount == 1 && ui.CanCancel, "Chain response/stack missing");
        ui.SetHidden(true); Require(ui.IsHidden, "Cannot hide popup");
        ui.TickCountdown(1.5f); Require(ui.Remaining < 28 && ui.Remaining > 26, "Countdown did not advance");
        ui.SetHidden(false); Require(!ui.IsHidden, "Cannot restore popup");
        ui.Cancel(); Require(BitConverter.ToInt32(Bytes(fake.Response), 0) == -1, "Cancel response wrong");
        fake.Response = null; fake.RaisePrompt(new ChainPrompt(0, 0, true, 0, 0, options)); ui.Synchronize();
        ui.Cancel(); ui.TickCountdown(100); Require(ui.HasPrompt && fake.Response == null, "Forced effect was canceled automatically");
        ui.Choose(0); Require(BitConverter.ToInt32(Bytes(fake.Response), 0) == 0, "Forced effect choice wrong");
        fake.RaiseEvents(new DuelEvent[] { new EmptyEvent(74) }); ui.Synchronize(); Require(ui.StackCount == 0, "Chain stack did not clear");
        ui.Unbind(); RunNative(ui);
    }
    static void RunNative(ChainResponseOverlay ui)
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        var errors = new List<string>(); var chain = new List<uint>(); DuelPrompt prompt = null; bool ended = false, playerUsedOverlay = false;
        using (var adapter = new LocalOcgCoreAdapter(repo, _ => { }, (kind, message) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) errors.Add(message); }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            adapter.OnEventsProduced += batch => { foreach (var e in batch) { if (e is ChainingEvent c) chain.Add(c.Code); if (e is EmptyEvent empty && empty.MessageType == 74) ended = true; } };
            var main = Enumerable.Repeat(90000007u, 20).ToArray();
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 11, 22, 33, 44 }, main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
            Add(adapter, 90000007, 0, 4, 0, 1); Add(adapter, 90000021, 1, 8, 0, 8);
            Add(adapter, 90000023, 0, 8, 0, 8); Add(adapter, 90000023, 1, 8, 1, 8);
            ui.Bind(adapter, 0); adapter.StepUntilAwaitingOrEnd();
            for (int i = 0; i < 120 && !(ended && chain.Count >= 3); i++)
            {
                var current = prompt; prompt = null;
                Require(current != null && !(current is RetryPrompt), "Native chain prompt missing or rejected");
                if (current is IdleCommandPrompt idle)
                { Require(idle.ToBattle, "Battle unavailable"); adapter.SubmitResponse(DuelResponseDto.Command(6)); adapter.StepUntilAwaitingOrEnd(); }
                else if (current is BattleCommandPrompt battle)
                {
                    int index = battle.Attackers.ToList().FindIndex(a => a.Card.Code == 90000007); Require(index >= 0, "Attacker missing");
                    adapter.SubmitResponse(DuelResponseDto.Command(1, (ushort)index)); adapter.StepUntilAwaitingOrEnd();
                }
                else if (current is ChainPrompt cp && cp.Player == 0)
                {
                    int index = cp.Options.ToList().FindIndex(o => o.Code == 90000023);
                    ui.Synchronize();
                    if (!ui.HasPrompt) continue; // empty optional prompts are declined automatically
                    if (index >= 0) { Require(ui.StackCount >= 1, "Existing chain is not displayed"); playerUsedOverlay = true; ui.Choose(index); }
                    else if (!cp.Forced) ui.Cancel(); else ui.Choose(0);
                }
                else if (current is ChainPrompt opponent)
                {
                    int index = opponent.Options.ToList().FindIndex(o => o.Code == 90000021 || o.Code == 90000023);
                    adapter.SubmitResponse(DuelResponseDto.Integer(index >= 0 ? index : opponent.Forced ? 0 : -1)); adapter.StepUntilAwaitingOrEnd();
                }
                else throw new InvalidOperationException("Unexpected native chain prompt " + current.GetType().Name);
            }
            ui.Unbind();
        }
        Require(playerUsedOverlay && ended && chain.SequenceEqual(new uint[] { 90000021, 90000023, 90000023 }) && errors.Count == 0,
            "Three-link chain failed: " + string.Join(",", chain) + ", errors=" + string.Join(";", errors));
        Debug.Log("Validated native three-link chain with a player overlay response and opponent counter-response.");
    }
    static void Add(LocalOcgCoreAdapter adapter, uint code, byte player, uint location, uint sequence, uint position)
    {
        var handle = typeof(LocalOcgCoreAdapter).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter);
        var ptr = (IntPtr)typeof(OcgDuelHandle).GetField("duel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(handle);
        var info = new OcgNewCardInfo { team = player, duelist = 0, code = code, con = player, loc = location, seq = sequence, pos = position };
        OcgNative.OCG_DuelNewCard(ptr, ref info);
    }
    static byte[] Bytes(DuelResponseDto dto) => (byte[])typeof(DuelResponseDto).GetProperty("Bytes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(dto);
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced;
        public event Action<DuelPrompt> OnPromptRequested;
        public DuelResponseDto Response;
        public void RaiseEvents(IReadOnlyList<DuelEvent> events) { OnEventsProduced?.Invoke(events); }
        public void RaisePrompt(DuelPrompt prompt) { OnPromptRequested?.Invoke(prompt); }
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { Response = response; }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => throw new NotSupportedException();
        public void Dispose() { }
    }
}
