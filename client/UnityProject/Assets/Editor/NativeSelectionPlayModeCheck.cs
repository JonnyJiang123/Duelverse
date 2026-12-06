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

public static class NativeSelectionPlayModeCheck
{
    public static void Run()
    {
        RunScenario(false); RunScenario(true);
        Debug.Log("Native engine accepted selection UI responses for a tribute summon and Astral Revival from the graveyard.");
    }
    private static void RunScenario(bool revival)
    {
        var ui = UnityEngine.Object.FindFirstObjectByType<DuelSelectionController>();
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        var errors = new List<string>(); DuelPrompt prompt = null; bool finished = false, selection = false;
        using (var adapter = new LocalOcgCoreAdapter(repo, _ => { }, (type, message) => { if (type == OcgLogType.Error || type == OcgLogType.FromScript) errors.Add(message); }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            adapter.OnEventsProduced += batch => { foreach (var e in batch)
            {
                if (e is MoveEvent move && move.Code == (revival ? 90000007u : 90000009u) && move.Current.Location == 4 &&
                    (!revival || move.Previous.Location == 0x10)) finished = true;
                if (e is CardLocationEvent card && !revival && card.Code == 90000009 && card.Location.Location == 4) finished = true;
            } };
            var main = Enumerable.Repeat(90000007u, 20).ToArray();
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 11, 22, 33, 44 }, main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
            AddCard(adapter, revival ? 90000017u : 90000009u, 0, 2, 0, 8);
            AddCard(adapter, 90000007, 0, revival ? 0x10u : 4u, 0, 1);
            ui.Bind(adapter, 0); adapter.StepUntilAwaitingOrEnd();
            for (int step = 0; step < 150 && !finished; step++)
            {
                var p = prompt; prompt = null;
                Require(p != null && !(p is RetryPrompt), "Missing prompt or native retry in selection scenario");
                if (p is IdleCommandPrompt idle)
                {
                    int index = revival ? idle.Effects.ToList().FindIndex(x => x.Card.Code == 90000017) : idle.Summon.ToList().FindIndex(x => x.Code == 90000009);
                    Require(index >= 0, "Requested action unavailable in native scenario");
                    adapter.SubmitResponse(DuelResponseDto.Command((ushort)(revival ? 5 : 0), (ushort)index)); adapter.StepUntilAwaitingOrEnd();
                }
                else if (p is TributePrompt tribute)
                {
                    Require(!revival && tribute.Cards.Count > 0, "Unexpected tribute prompt");
                    ui.Present(p, adapter.QueryAuthoritativeSnapshot(0));
                    for (uint i = 0; i < tribute.Cards.Count && !ui.CanConfirm; i++) ui.ToggleCard(i);
                    Require(ui.CanConfirm, "Tribute UI rejected valid native choices"); selection = true; ui.ConfirmCards();
                }
                else if (p is CardSelectionPrompt cards)
                {
                    ui.Present(p, adapter.QueryAuthoritativeSnapshot(0));
                    var selected = Enumerable.Range(0, cards.Cards.Count).Where(i => !revival || cards.Cards[i].Code == 90000007).Take((int)cards.Min).ToArray();
                    Require(selected.Length == cards.Min, "Expected target absent from native selection");
                    foreach (int i in selected) ui.ToggleCard((uint)i);
                    Require(ui.CanConfirm, "Card UI rejected valid native choices"); if (revival) selection = true; ui.ConfirmCards();
                }
                else if (p is PlacePrompt place)
                {
                    ui.Present(p, adapter.QueryAuthoritativeSnapshot(0)); int count = 0;
                    for (int side = 0; side < 2 && count < place.Count; side++) for (int zone = 0; zone < 2 && count < place.Count; zone++) for (int seq = 0; seq < (zone == 0 ? 7 : 8) && count < place.Count; seq++)
                        if ((place.UnavailableMask & (1u << (side * 16 + zone * 8 + seq))) == 0)
                        { count++; ui.ChooseZone((byte)(place.Player ^ side), (byte)(zone == 0 ? 4 : 8), (byte)seq); }
                    Require(count == place.Count, "Not enough native zones");
                }
                else if (p is PositionPrompt position)
                {
                    ui.Present(p, adapter.QueryAuthoritativeSnapshot(0));
                    string[] labels = { "表侧攻击", "里侧攻击", "表侧守备", "里侧守备" };
                    int bit = Enumerable.Range(0, 4).First(i => (position.Positions & (1 << i)) != 0);
                    ui.GetComponentsInChildren<Button>().Single(b => b.gameObject.activeInHierarchy && b.name == labels[bit]).onClick.Invoke();
                }
                else
                {
                    int response = p is ChainPrompt ? -1 : p is EffectYesNoPrompt || p is YesNoPrompt ? 1 : p is OptionPrompt ? 0 : throw new InvalidOperationException("Unexpected prompt " + p.GetType().Name);
                    adapter.SubmitResponse(DuelResponseDto.Integer(response)); adapter.StepUntilAwaitingOrEnd();
                }
            }
            ui.Unbind();
        }
        Require(finished && selection && errors.Count == 0, $"Native scenario failed: revival={revival}, finished={finished}, selection={selection}, errors={string.Join(", ", errors)}");
    }
    private static void AddCard(LocalOcgCoreAdapter adapter, uint code, byte player, uint location, uint sequence, uint position)
    {
        var handle = typeof(LocalOcgCoreAdapter).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter);
        var ptr = (IntPtr)typeof(OcgDuelHandle).GetField("duel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(handle);
        var info = new OcgNewCardInfo { team = player, duelist = 0, code = code, con = player, loc = location, seq = sequence, pos = position };
        OcgNative.OCG_DuelNewCard(ptr, ref info);
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
