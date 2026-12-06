using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEngine;

public static class VisualBoardPlayModeCheck
{
    public static void Run()
    {
        var board = UnityEngine.Object.FindFirstObjectByType<VisualBoardState>();
        var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        Require(board != null && layout != null, "Board not configured in scene");
        // A deterministic sequence covers defense, set, privacy and grave counts even if a bot does not choose them.
        var synthetic = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 18, 19 }, new[] {
            new DuelCardState(90000003, 0, 0, 4, 2, 4, true),
            new DuelCardState(90000021, 1, 1, 8, 1, 8, false),
            new DuelCardState(90000005, 1, 1, 0x10, 0, 1, true),
            new DuelCardState(90000007, 1, 1, 2, 0, 1, false)
        }, 1, 0, 0);
        board.Reconcile(synthetic);
        Require(board.ViewCount == 3 && board.GraveCount(1) == 1, "Synthetic card/grave counts");
        Require(board.ShieldVisible(0, 4, 2), "Defense shield missing");
        Require(board.Snapshot.Cards.Single(c => c.Controller == 1 && c.Location == 8).CardCode == 0, "Opponent set card leaked");
        Require(board.Snapshot.Cards.Single(c => c.Controller == 1 && c.Location == 2).CardCode == 0, "Opponent hand leaked");
        Require(!board.FaceVisible(1, 8, 1) && !board.FaceVisible(1, 2, 0), "Hidden card face visible");
        // AUD-P0-04: fielded 3D monsters stand upright and face the opponent; the
        // defense posture is expressed by the shield instead of a 90 degree plank.
        Require(Mathf.Abs(Mathf.DeltaAngle(board.YawOf(0, 4, 2), 0)) < .001f, "3D defense monster facing mismatch");
        Require(Vector3.Distance(board.TargetOf(0, 4, 2), layout.GetSlot(BoardZone.Monster, 0, 2).position + Vector3.up * .08f) < .001f, "Monster target mismatch");
        Require(Mathf.Abs(board.DeckHeight(0) - .45f) < .001f, "Deck height mismatch");
        var deck = GameObject.Find("Deck 0").GetComponent<Renderer>();
        Require(deck.sharedMaterial != null && deck.sharedMaterial.shader != null && deck.sharedMaterial.shader.isSupported && deck.sharedMaterial.shader.name == "Universal Render Pipeline/Lit", "Deck material is missing or unsupported");
        var hand = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 17, 19 }, new[] {
            new DuelCardState(90000001, 0, 0, 2, 0, 1, false)
        }, 1, 0, 0);
        board.Reconcile(hand, new DuelEvent[] { new DrawEvent(0, new[] { new DrawnCard(90000001, 1) }) });
        Require(Vector3.Distance(board.PositionOf(0, 2, 0), layout.GetSlot(BoardZone.Deck, 0).position) < .001f, "Draw did not start at deck");
        var handView = board.GetComponentsInChildren<CardHoverTarget>().Single(x => x.Player == 0 && x.Location == 2);
        handView.transform.position = board.TargetOf(0, 2, 0);
        typeof(VisualBoardState).GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(board, null);
        Require(!handView.gameObject.activeSelf, "3D hand card remains visible over the 2D hand after flight");
        var field = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 17, 19 }, new[] {
            new DuelCardState(90000001, 0, 0, 4, 0, 1, true)
        }, 1, 0, 0);
        var previous = new LocInfoDto(0, 2, 0, 1); var current = new LocInfoDto(0, 4, 0, 1);
        board.Reconcile(field, new DuelEvent[] { new MoveEvent(90000001, previous, current, 0) });
        Require(Vector3.Distance(board.PositionOf(0, 4, 0), board.TargetOf(0, 4, 0)) > 1, "Move did not start at hand");
        RunNativeDuel(board, layout);
    }
    static void RunNativeDuel(VisualBoardState board, BoardLayoutConfig layout)
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        var bots = new[] { new HeuristicDuelBot(repo), new HeuristicDuelBot(repo) };
        DuelPrompt prompt = null; bool won = false; int steps = 0, draws = 0, moves = 0;
        var teams = new bool[2]; var nativeErrors = new System.Collections.Generic.List<string>();
        using (var adapter = new LocalOcgCoreAdapter(repo, s => { }, (kind, msg) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) nativeErrors.Add(msg); }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            adapter.OnEventsProduced += batch => { foreach (var e in batch) { if (e is WinEvent) won = true; if (e is DrawEvent) draws++; if (e is MoveEvent) moves++; } };
            var a = pack.Decks[0]; var b = pack.Decks[1];
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 1, 18, 115, 1000 }, a.Main.ToArray(), b.Main.ToArray(), a.Extra.ToArray(), b.Extra.ToArray()));
            board.Bind(adapter, 0); board.SynchronizeAfterStep();
            for (; steps < 1000 && !won; steps++)
            {
                prompt = null; adapter.StepUntilAwaitingOrEnd(); board.SynchronizeAfterStep();
                var state = adapter.QueryAuthoritativeSnapshot(0);
                for (int p = 0; p < 2; p++)
                {
                    Require(board.Snapshot.DeckCounts[p] == state.DeckCounts[p], "Deck snapshot mismatch");
                    Require(Mathf.Abs(board.DeckHeight(p) - Mathf.Max(.001f, state.DeckCounts[p] * .025f)) < .001f, "Deck visual mismatch");
                    Require(board.GraveCount(p) == state.Cards.Count(c => c.Controller == p && c.Location == 0x10), "Grave mismatch");
                    foreach (var card in state.Cards.Where(c => c.Controller == p && c.Location == 4))
                    {
                        var zone = card.Sequence < 5 ? BoardZone.Monster : BoardZone.ExtraMonster;
                        var expected = layout.GetSlot(zone, p, (int)card.Sequence).position + Vector3.up * .08f;
                        Require(Vector3.Distance(board.TargetOf((byte)p, 4, card.Sequence), expected) < .001f, "Field target mismatch");
                        Require(board.ShieldVisible((byte)p, 4, card.Sequence) == ((card.Position & 0xC) != 0), "Defense mismatch");
                        teams[p] = true;
                    }
                }
                if (won) break;
                Require(prompt != null && !(prompt is RetryPrompt), "Invalid native prompt");
                byte player = Player(prompt);
                adapter.SubmitResponse(bots[player].Decide(prompt, adapter.QueryAuthoritativeSnapshot(player)));
            }
            board.Unbind();
        }
        Require(won && teams[0] && teams[1] && draws > 0 && moves > 0 && nativeErrors.Count == 0,
            $"Native duel incomplete: won={won}, teams={teams[0]}/{teams[1]}, draws={draws}, moves={moves}, errors={string.Join(", ", nativeErrors)}");
        Debug.Log($"Validated full native bot duel in PlayMode: {steps} steps, {draws} draws, {moves} moves, both teams visible.");
    }
    static byte Player(DuelPrompt p)
    {
        if (p is IdleCommandPrompt a) return a.Player; if (p is BattleCommandPrompt b) return b.Player;
        if (p is ChainPrompt c) return c.Player; if (p is EffectYesNoPrompt d) return d.Player;
        if (p is YesNoPrompt e) return e.Player; if (p is OptionPrompt f) return f.Player;
        if (p is PositionPrompt g) return g.Player; if (p is PlacePrompt h) return h.Player;
        if (p is CardSelectionPrompt i) return i.Player; if (p is TributePrompt j) return j.Player;
        if (p is SelectUnselectPrompt k) return k.Player;
        throw new InvalidOperationException("Unsupported prompt: " + p.GetType().Name);
    }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
