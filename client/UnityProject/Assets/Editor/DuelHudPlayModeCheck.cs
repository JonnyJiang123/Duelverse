using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;

public static class DuelHudPlayModeCheck
{
    public static void Run()
    {
        var hud = UnityEngine.Object.FindFirstObjectByType<DuelHud>(); Require(hud != null, "HUD missing");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        using (var db = new SqliteRepository(Path.Combine(pack.DirectoryPath, pack.Manifest.Database))) hud.SetCardCatalog(db.ReadAllCards());
        var cards = new[] { new DuelCardState(90000007, 1, 1, 4, 0, 1, true, 2100, 1000), new DuelCardState(90000021, 1, 1, 8, 0, 8, false) };
        var first = Snapshot(8000, 1, cards); var fake = new FakeAdapter(first); hud.Bind(fake, 0); hud.Synchronize();
        Require(hud.DisplayedLife(0) == 8000 && hud.TurnText.Contains("回合 3"), "Initial life/turn incorrect");
        hud.Hover(1, 4, 0); Require(hud.DetailText.Contains("2100") && hud.DetailText.Contains("#75EF8A"), "Boosted attack not displayed in green");
        Canvas.ForceUpdateCanvases();
        UiGeometryCheck.RequireNoOverlap(UiGeometryCheck.Find(hud.transform,"Life 0"),
            UiGeometryCheck.Find(hud.transform,"Card Details"),"LP/detail panel");
        hud.Hover(1, 8, 0); Require(hud.DetailText == "未知里侧卡", "Opponent facedown card identity leaked");
        var grave=Enumerable.Range(0,15).Select(index=>new DuelCardState(90000007,0,0,0x10,(uint)index,1,true,1500,1200)).ToArray();
        hud.ShowSnapshot(Snapshot(8000,1,grave));
        hud.ShowArea(0,0x10);
        var rows=hud.GetComponentsInChildren<Transform>(true).Where(value=>value.name.StartsWith("Area Row ",StringComparison.Ordinal)).ToArray();
        Require(rows.Length==15,"graveyard browser truncated to "+rows.Length+"/15");
        UiGeometryCheck.RequireAllTextsVisible(rows[0],"graveyard row text",180f);
        rows[0].GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        var areaDetail=UiGeometryCheck.Find(hud.transform,"Area Detail");
        Require(areaDetail!=null && areaDetail.GetComponentInChildren<UnityEngine.UI.Text>().text.Contains("ATK"),
            "graveyard row did not show full card details");
        ushort[] phases = { 1, 2, 4, 0x80, 0x100, 0x200 };
        for (int i = 0; i < phases.Length; i++) { hud.ShowSnapshot(Snapshot(8000, phases[i], cards)); Require(hud.ActivePhase == i, "Incorrect phase indicator"); }
        hud.ShowSnapshot(Snapshot(4000, 0x200, cards)); hud.Tick(.5f);
        Require(hud.DisplayedLife(0) < 8000 && hud.DisplayedLife(0) > 4000, "LP did not animate smoothly");
        hud.Tick(5); Require(hud.DisplayedLife(0) == 4000, "LP did not reach target");
        hud.Unbind(); RunNative(hud, pack, root);
    }
    static void RunNative(DuelHud hud, CardPack pack, string root)
    {
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        DuelPrompt prompt = null; var errors = new List<string>(); bool boosted = false;
        using (var adapter = new LocalOcgCoreAdapter(repo, _ => { }, (type, msg) => { if (type == OcgLogType.Error || type == OcgLogType.FromScript) errors.Add(msg); }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            var main = Enumerable.Repeat(90000007u, 20).ToArray();
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 11, 22, 33, 44 }, main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
            Add(adapter, 90000014, 0, 2, 0, 8); Add(adapter, 90000007, 1, 4, 0, 1); Add(adapter, 90000021, 1, 8, 0, 8);
            hud.Bind(adapter, 0); adapter.StepUntilAwaitingOrEnd();
            for (int step = 0; step < 100 && !boosted; step++)
            {
                hud.Synchronize(); var state = adapter.QueryAuthoritativeSnapshot(0);
                var monster = state.Cards.FirstOrDefault(c => c.Controller == 1 && c.Location == 4 && c.Sequence == 0);
                if (monster != null && monster.Attack == 2100)
                {
                    hud.Hover(1, 4, 0); Require(hud.DetailText.Contains("2100") && hud.DetailText.Contains("#75EF8A"), "HUD lost real engine attack bonus");
                    hud.Hover(1, 8, 0); Require(hud.DetailText == "未知里侧卡", "HUD exposed native facedown card"); boosted = true; break;
                }
                var current = prompt; prompt = null; Require(current != null && !(current is RetryPrompt), "Missing native HUD prompt");
                if (current is IdleCommandPrompt idle)
                {
                    int index = idle.Effects.ToList().FindIndex(x => x.Card.Code == 90000014); Require(index >= 0, "Field aura unavailable");
                    adapter.SubmitResponse(DuelResponseDto.Command(5, (ushort)index));
                }
                else if (current is ChainPrompt) adapter.SubmitResponse(DuelResponseDto.Integer(-1));
                else if (current is PlacePrompt place)
                {
                    var bot = new HeuristicDuelBot(repo); adapter.SubmitResponse(bot.Decide(place, adapter.QueryAuthoritativeSnapshot(place.Player)));
                }
                else throw new InvalidOperationException("Unexpected HUD scenario prompt " + current.GetType().Name);
                adapter.StepUntilAwaitingOrEnd();
            }
            hud.Unbind();
        }
        Require(boosted && errors.Count == 0, "Native aura did not resolve: " + string.Join(",", errors));
        Debug.Log("Validated HUD using a native field-aura ATK bonus and a concealed opponent card.");
    }
    static AuthoritativeDuelState Snapshot(uint lp, ushort phase, IEnumerable<DuelCardState> cards)
        => new AuthoritativeDuelState(new[] { lp, 8000u }, new uint[] { 15, 15 }, cards, 3, 0, phase);
    static void Add(LocalOcgCoreAdapter adapter, uint code, byte player, uint location, uint sequence, uint position)
    {
        var handle = typeof(LocalOcgCoreAdapter).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter);
        var ptr = (IntPtr)typeof(OcgDuelHandle).GetField("duel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(handle);
        var info = new OcgNewCardInfo { team = player, duelist = 0, code = code, con = player, loc = location, seq = sequence, pos = position };
        OcgNative.OCG_DuelNewCard(ptr, ref info);
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        readonly AuthoritativeDuelState state; public FakeAdapter(AuthoritativeDuelState state) { this.state = state; }
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested { add { } remove { } }
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { }
        public void SubmitResponse(DuelResponseDto response) { }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => state.ForViewer(viewerTeam);
        public void Dispose() { }
    }
}
