using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Duelverse.Core;
using Duelverse.DuelWorker;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class DuelWorkerSessionTests
{
    [Test]
    public void FaceDownPositionUsesBitmaskAndNeverLeaksOpponentCode()
    {
        var visible = new HashSet<(byte, uint, uint)> { (1, 4, 0) };
        var events = new DuelEvent[]
        {
            new PositionChangeEvent(90000007, 1, 4, 0, 0x1, 0x8),
            new PositionChangeEvent(90000007, 1, 4, 0, 0x1, 0x2),
            new MoveEvent(90000007, new LocInfoDto(1, 4, 0, 0x8), new LocInfoDto(1, 4, 0, 0x8), 0),
            new CardLocationEvent(54, 90000007, new LocInfoDto(1, 8, 0, 0x8))
        };
        var sanitized = DuelWorkerSession.SanitizeVisualEvents(events, 0, visible);
        Assert.That(sanitized.Select(value => value.Code), Is.All.Zero,
            "Opponent face-down 0x8/0x2 mask values leaked a card code.");
        Assert.That(sanitized[0].CurrentPosition, Is.EqualTo(0x8));
        Assert.That(sanitized[1].CurrentPosition, Is.EqualTo(0x2));
        var faceUp = DuelWorkerSession.SanitizeVisualEvents(
            new DuelEvent[] { new PositionChangeEvent(90000007, 1, 4, 0, 0x8, 0x1) }, 0, visible);
        Assert.That(faceUp[0].Code, Is.EqualTo(90000007),
            "A face-up public position must preserve its visible card code.");
    }

    [Test]
    public void ViewerPacketsNeverContainOpponentHandOrFaceDownCards()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        using var worker = new DuelWorkerSession(
            Path.Combine(root, "Packs"),
            Path.Combine(root, "Fixtures", "ignis"),
            _ => { },
            testMode: true);
        var command = new WorkerCommand
        {
            SchemaVersion = 1,
            CommandId = "start-verification",
            Type = "start",
            RoomId = "room-verification",
            Start = new StartDuelCommand
            {
                Players =
                {
                    new WorkerPlayer { PlayerId = "player-a", Seat = 0 },
                    new WorkerPlayer { PlayerId = "player-b", Seat = 1 }
                },
                DeckIds = new[] { "astral_dragon", "shadow_mage" },
                Seeds = new ulong[] { 1, 2, 3, 4 },
                Flags = OcgNative.DUEL_MODE_MR5,
                TestSetCard = new TestSetCard
                {
                    Team = 1,
                    Code = 90000022,
                    Location = 8,
                    Sequence = 0,
                    Position = 8
                }
            }
        };

        var batches = worker.Start(command);
        Assert.That(batches, Has.Count.EqualTo(2));
        var viewA = batches.Single(batch => batch.Events[0].DuelSnapshot!.PlayerId == "player-a");
        var viewB = batches.Single(batch => batch.Events[0].DuelSnapshot!.PlayerId == "player-b");
        var snapshotA = viewA.Events[0].DuelSnapshot!;
        var snapshotB = viewB.Events[0].DuelSnapshot!;

        var opponentHand = snapshotA.State.Cards
            .Where(card => card.Controller == 1 && card.Location == 2)
            .ToArray();
        Assert.That(opponentHand, Has.Length.GreaterThan(0),
            "The fixture must contain at least one opponent hand card.");
        Assert.That(opponentHand.All(card => card.Code == 0), Is.True);
        Assert.That(
            snapshotA.State.Cards.Single(card => card.Controller == 1 && card.Location == 8).Code,
            Is.Zero);
        Assert.That(
            snapshotB.State.Cards.Single(card => card.Controller == 1 && card.Location == 8).Code,
            Is.EqualTo(90000022));
        Assert.That(snapshotA.Prompt, Is.Not.Null);
        Assert.That(snapshotA.Prompt.PayloadBase64, Is.Not.Empty);
        Assert.That(snapshotB.Prompt, Is.Null);

        string packetA = JsonSerializer.Serialize(viewA);
        Assert.That(packetA, Does.Not.Contain("\"code\":90000022"));
        Assert.That(packetA, Does.Not.Contain("\"code\":90000024"));
        var opponentDraws = snapshotA.VisualEvents
            .Where(e => e.Type == "draw" && e.Player == 1)
            .ToArray();
        Assert.That(opponentDraws, Is.Not.Empty,
            "The fixture must emit at least one opponent draw event.");
        Assert.That(opponentDraws.All(e => e.Code == 0), Is.True,
            "Opponent draw events must never leak the drawn card code.");

        // The injected face-down trap is real (state proves it) but placement via
        // OCG_DuelNewCard does not emit MSG_SET. Real MSG_SET/MSG_MOVE sanitization is
        // covered by RealEngineSetEventsAreSanitizedForOpponentViewer below.
        var setEvents = snapshotA.VisualEvents
            .Where(e => e.Type == "card_location" && e.Location.Controller == 1 && e.Location.Location == 8)
            .ToArray();
        Assert.That(setEvents, Is.Not.Empty,
            "The fixture must emit at least one face-down card_location event.");
        Assert.That(setEvents.All(e => e.Code == 0), Is.True,
            "Any face-down opponent card_location event must be masked.");
    }

    [Test]
    public void RealEngineSetEventsAreSanitizedForOpponentViewer()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        var pack = new CardPackLoader().Scan(Path.Combine(root, "Packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "Fixtures", "ignis"));
        var errors = new List<string>();
        var events = new List<DuelEvent>();
        using var adapter = new LocalOcgCoreAdapter(repo, _ => { },
            (type, text) => { if (type == OcgLogType.Error || type == OcgLogType.FromScript) errors.Add(text); });
        DuelPrompt prompt = null;
        adapter.OnEventsProduced += batch => events.AddRange(batch);
        adapter.OnPromptRequested += value => prompt = value;
        adapter.InitializeDuel(new DuelStartConfig(
            new ulong[] { 11, 22, 33, 44 },
            pack.Decks.Single(deck => deck.Name == "astral_dragon").Main.ToArray(),
            pack.Decks.Single(deck => deck.Name == "shadow_mage").Main.ToArray(),
            pack.Decks.Single(deck => deck.Name == "astral_dragon").Extra.ToArray(),
            pack.Decks.Single(deck => deck.Name == "shadow_mage").Extra.ToArray(),
            OcgNative.DUEL_MODE_MR5 | 2));

        // Both seats are played by the deterministic heuristic bot using their own
        // filtered snapshots, so the engine performs genuine summons/sets/moves.
        var bots = new[] { new HeuristicDuelBot(repo), new HeuristicDuelBot(repo) };
        bool sawOpponentEvent = false;
        for (int i = 0; i < 500 && !sawOpponentEvent; i++)
        {
            prompt = null;
            adapter.StepUntilAwaitingOrEnd();
            sawOpponentEvent = events.Any(e =>
                (e is CardLocationEvent or MoveEvent or PositionChangeEvent) &&
                ControllerOf(e) == 1);
            if (sawOpponentEvent || prompt == null) continue;
            int player = PromptPlayer(prompt);
            if (player < 0) continue;
            adapter.SubmitResponse(bots[player].Decide(prompt, adapter.QueryAuthoritativeSnapshot(player)));
        }
        Assert.That(sawOpponentEvent, Is.True,
            "A real engine duel must emit at least one opponent card_location/move/position event.");

        var viewerState = adapter.QueryAuthoritativeSnapshot(0);
        var visible = DuelWorkerSession.BuildVisibleSet(viewerState);
        var sanitized = DuelWorkerSession.SanitizeVisualEvents(events, 0, visible);
        var opponentEvents = sanitized
            .Where(e => (e.Type == "card_location" || e.Type == "move" || e.Type == "position") &&
                        EventLocation(e).Controller == 1)
            .ToArray();
        Assert.That(opponentEvents, Is.Not.Empty,
            "Sanitized output must surface opponent events for the face-down round-trip check.");

        var cards = viewerState.Cards
            .Where(card => card.Controller == 1)
            .ToDictionary(card => (card.Location, card.Sequence));
        foreach (var ev in opponentEvents)
        {
            var location = EventLocation(ev);
            var key = (location.Location, location.Sequence);
            bool publicCard = cards.TryGetValue(key, out var card) && card.IsPublic && card.CardCode != 0;
            if (!publicCard)
                Assert.That(ev.Code, Is.Zero,
                    $"Opponent event {ev.Type} at ({location.Location},{location.Sequence}) leaked a masked card code.");
        }

        // At least one hidden opponent card must exist and have zeroed events.
        bool hasMaskedOpponentCard = cards.Values.Any(card => !card.IsPublic);
        Assert.That(hasMaskedOpponentCard, Is.True,
            "The duel must contain at least one hidden opponent card to prove masking.");
        Assert.That(errors, Is.Empty, string.Join("\n", errors));
    }

    [Test]
    public void CustomDeckPayloadStartsWithoutServerDeckIds()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        var pack = new CardPackLoader().Scan(Path.Combine(root, "Packs")).Single();
        var player = pack.Decks.Single(deck => deck.Name == "astral_dragon");
        var opponent = pack.Decks.Single(deck => deck.Name == "shadow_mage");
        using var worker = new DuelWorkerSession(
            Path.Combine(root, "Packs"),
            Path.Combine(root, "Fixtures", "ignis"),
            _ => { },
            testMode: true);
        var command = new WorkerCommand
        {
            SchemaVersion = 1,
            CommandId = "custom-start",
            Type = "start",
            RoomId = "custom-room",
            Start = new StartDuelCommand
            {
                Players =
                {
                    new WorkerPlayer { PlayerId = "custom-a", Seat = 0 },
                    new WorkerPlayer { PlayerId = "custom-b", Seat = 1 }
                },
                DeckIds = new[] { "custom-a", "custom-b" },
                Decks = new[]
                {
                    new WorkerDeck { Main = player.Main.ToArray(), Extra = player.Extra.ToArray() },
                    new WorkerDeck { Main = opponent.Main.ToArray(), Extra = opponent.Extra.ToArray() }
                },
                Seeds = new ulong[] { 11, 12, 13, 14 },
                Flags = OcgNative.DUEL_MODE_MR5
            }
        };
        var batches = worker.Start(command);
        Assert.That(batches, Has.Count.EqualTo(2));
        Assert.That(batches.All(batch => batch.Events[0].DuelSnapshot!.State.Cards.Length > 0), Is.True);
    }

    [Test]
    public void RejectsIllegalCustomDeck()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        using var worker = new DuelWorkerSession(
            Path.Combine(root, "Packs"),
            Path.Combine(root, "Fixtures", "ignis"),
            _ => { },
            testMode: true);
        var command = new WorkerCommand
        {
            SchemaVersion = 1,
            CommandId = "illegal-deck",
            Type = "start",
            RoomId = "illegal-room",
            Start = new StartDuelCommand
            {
                Players =
                {
                    new WorkerPlayer { PlayerId = "bad-a", Seat = 0 },
                    new WorkerPlayer { PlayerId = "bad-b", Seat = 1 }
                },
                DeckIds = new[] { "custom-a", "custom-b" },
                Decks = new[]
                {
                    new WorkerDeck { Main = Enumerable.Repeat(90000007u, 5).ToArray(), Extra = Array.Empty<uint>() },
                    new WorkerDeck { Main = Enumerable.Repeat(90000007u, 20).ToArray(), Extra = Array.Empty<uint>() }
                },
                Seeds = new ulong[] { 11, 12, 13, 14 },
                Flags = OcgNative.DUEL_MODE_MR5
            }
        };
        Assert.Throws<InvalidDataException>(() => worker.Start(command));
    }

    private static int PromptPlayer(DuelPrompt prompt) => prompt switch
    {
        IdleCommandPrompt item => item.Player,
        BattleCommandPrompt item => item.Player,
        ChainPrompt item => item.Player,
        EffectYesNoPrompt item => item.Player,
        YesNoPrompt item => item.Player,
        OptionPrompt item => item.Player,
        PositionPrompt item => item.Player,
        PlacePrompt item => item.Player,
        CardSelectionPrompt item => item.Player,
        TributePrompt item => item.Player,
        SelectUnselectPrompt item => item.Player,
        SumSelectionPrompt item => item.Player,
        _ => -1
    };

    private static byte ControllerOf(DuelEvent item) => item switch
    {
        CardLocationEvent value => value.Location.Controller,
        MoveEvent value => value.Current.Controller,
        PositionChangeEvent value => value.Controller,
        _ => 255
    };

    private static VisualLocation EventLocation(VisualEvent item) => item.Type switch
    {
        "move" => item.Current,
        _ => item.Location
    };
}
