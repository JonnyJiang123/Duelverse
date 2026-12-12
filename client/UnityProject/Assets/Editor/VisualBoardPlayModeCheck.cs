using System;
using System.Collections;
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
        string contentRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var contentPack = new CardPackLoader().Scan(Path.Combine(contentRoot, "content/packs")).Single();
        using (var database = new SqliteRepository(Path.Combine(contentPack.DirectoryPath, contentPack.Manifest.Database)))
            board.SetCardCatalog(database.ReadAllCards());
        var arena = board.GetComponent<ArenaVisuals>() ?? board.gameObject.AddComponent<ArenaVisuals>();
        var mainCamera = Camera.main;
        Require(arena != null && mainCamera != null, "Arena visuals or main camera missing");
        var factory = UnityEngine.Object.FindFirstObjectByType<MonsterVisualFactory>();
        Require(factory != null, "Monster factory missing");
        var prefabField = typeof(MonsterVisualFactory).GetField("monsterPrefabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var serializedPrefabs = (Array)prefabField?.GetValue(factory);
        Require(serializedPrefabs == null || serializedPrefabs.Length == 0, "Arena scene still serializes monster prefabs");
        var controls = UnityEngine.Object.FindFirstObjectByType<Duelverse.UI.PresentationControlOverlay>();
        if (controls == null)
        {
            var presentationHost = new GameObject("Presentation controls test host");
            var bridge = presentationHost.AddComponent<DuelPresentationBridge>();
            controls = mainCamera.gameObject.AddComponent<Duelverse.UI.PresentationControlOverlay>();
            controls.Bind(bridge);
        }
        Canvas.ForceUpdateCanvases();
        var toolbar = UiGeometryCheck.Find(controls.transform, "Toolbar");
        var speedStatus = toolbar == null ? null : toolbar.GetComponentsInChildren<UnityEngine.UI.Text>(true)
            .FirstOrDefault(text => text.text.StartsWith("演出速度：", StringComparison.Ordinal));
        UiGeometryCheck.RequireTextVisible(speedStatus, "presentation speed status");
        var seat0Position = mainCamera.transform.position;
        var seat0Yaw = mainCamera.transform.eulerAngles.y;
        Require(Mathf.Abs(seat0Position.z) > .1f, "Seat 0 camera is not offset from board center");
        arena.SetViewerSeat(1);
        var mirrored = new Vector3(seat0Position.x, seat0Position.y, -seat0Position.z);
        Require(Vector3.Distance(mainCamera.transform.position, mirrored) < .001f, "Seat 1 camera was not mirrored across the board");
        Require(Mathf.Abs(Mathf.DeltaAngle(mainCamera.transform.eulerAngles.y, seat0Yaw + 180f)) < .01f, "Seat 1 camera yaw was not rotated 180 degrees");
        Debug.Log($"VISUAL_BOARD_SEAT1_MIRROR_PASSED seat0Z={seat0Position.z:F2} seat1Z={mainCamera.transform.position.z:F2}");
        arena.SetViewerSeat(0);
        Require(Vector3.Distance(mainCamera.transform.position, seat0Position) < .001f, "Seat 0 camera position was not restored");
        Require(Mathf.Abs(Mathf.DeltaAngle(mainCamera.transform.eulerAngles.y, seat0Yaw)) < .01f, "Seat 0 camera yaw was not restored");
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
        var hover = board.GetComponentsInChildren<CardHoverTarget>(true)
            .Single(value => value.Player == 1 && value.Location == 8 && value.Sequence == 1);
        var hoverCollider = hover.GetComponent<BoxCollider>();
        Require(Quaternion.Angle(hover.transform.rotation, Quaternion.identity) < .01f,
            "Flat spell/trap hover collider inherited the card's 90-degree wall rotation");
        Require(hoverCollider != null && hoverCollider.size.y <= .3f,
            "Flat spell/trap collider is a vertical wall");
        var groundRing = board.transform.Find("Summon Ground Ring");
        Require(groundRing != null && groundRing.GetComponent<MeshFilter>()?.sharedMesh?.name.StartsWith("Quad", StringComparison.Ordinal) == true,
            "Summon ring is not a readable rune quad");
        var ringRenderer = groundRing.GetComponent<Renderer>();
        Require(ringRenderer != null && ringRenderer.sharedMaterial != null &&
            ringRenderer.sharedMaterial.GetTexture("_BaseMap") != null,
            "Summon rune texture is missing");
        for (int player = 0; player < 2; player++)
        {
            var fieldSlot = layout.GetSlot(BoardZone.Field, player).position;
            var banishedSlot = layout.GetSlot(BoardZone.Banished, player).position;
            Require(Mathf.Abs(fieldSlot.z - banishedSlot.z) >= 2.8f,
                "Field and Banished overlap too closely for player " + player);
            Vector3 fieldScreen = mainCamera.WorldToScreenPoint(fieldSlot);
            Vector3 banishedScreen = mainCamera.WorldToScreenPoint(banishedSlot);
            Require(Mathf.Abs(fieldScreen.y - banishedScreen.y) / Mathf.Max(1f, Screen.height) >= .06f,
                "Field label projects onto the Banished counter for player " + player);
        }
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
        var faceUpSpell = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 18, 19 }, new[] {
            new DuelCardState(90000014, 0, 0, 8, 0, 1, true)
        }, 1, 0, 0);
        board.Reconcile(faceUpSpell);
        Require(board.ViewCount == 1, "Face-up spell did not create exactly one board view");
        var spellHover = board.GetComponentsInChildren<CardHoverTarget>(true)
            .Single(value => value.Player == 0 && value.Location == 8 && value.Sequence == 0);
        var spellRoot = spellHover.transform.parent;
        var spellLabel = spellRoot.GetComponentInChildren<TextMesh>(true);
        Require(spellLabel != null && spellLabel.text.Contains("星界契约法阵"),
            "Face-up spell label is missing or unreadable: " + (spellLabel == null ? "null" : spellLabel.text));
        var spellFront = spellRoot.Find("Front")?.GetComponent<Renderer>();
        Require(spellFront != null, "Face-up spell front renderer is missing");
        var spellBlock = new MaterialPropertyBlock();
        spellFront.GetPropertyBlock(spellBlock);
        Require(spellBlock.GetTexture("_BaseMap") != null, "Face-up spell has no shared card face texture");
        var attackState = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 18, 19 }, new[] {
            new DuelCardState(90000002, 0, 0, 4, 0, 1, true)
        }, 1, 0, 0);
        board.Reconcile(attackState);
        var defenseState = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 18, 19 }, new[] {
            new DuelCardState(90000002, 0, 0, 4, 0, 4, true)
        }, 1, 0, 0);
        board.Reconcile(defenseState);
        var pendingView = FindCardView(board, 90000002);
        var pendingCard = (DuelCardState)pendingView.GetType().GetField("PendingCard").GetValue(pendingView);
        Require((pendingCard.Position & 0xC) != 0,
            "PendingCard did not update from attack to defense during async model load");
        Require(board.ShieldVisible(0, 4, 0), "Defense shield missing after pending-card synchronization");
        var hand = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 17, 19 }, new[] {
            new DuelCardState(90000001, 0, 0, 2, 0, 1, false)
        }, 1, 0, 0);
        board.Reconcile(hand, new DuelEvent[] { new DrawEvent(0, new[] { new DrawnCard(90000001, 1) }) });
        Require(Vector3.Distance(board.PositionOf(0, 2, 0), layout.GetSlot(BoardZone.Deck, 0).position) < .001f, "Draw did not start at deck");
        var handView = board.GetComponentsInChildren<CardHoverTarget>().Single(x => x.Player == 0 && x.Location == 2);
        var handRoot = handView.transform.parent;
        handRoot.position = board.TargetOf(0, 2, 0);
        typeof(VisualBoardState).GetMethod("LateUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(board, null);
        Require(!handView.gameObject.activeInHierarchy, "3D hand card remains visible over the 2D hand after flight");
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
    static object FindCardView(VisualBoardState board, uint cardCode)
    {
        var field = typeof(VisualBoardState).GetField("cards",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var cards = (IDictionary)field.GetValue(board);
        foreach (var view in cards.Values)
        {
            var code = (uint)view.GetType().GetField("Code").GetValue(view);
            if (code == cardCode) return view;
        }
        throw new InvalidOperationException("Card view not found for " + cardCode);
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
