using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Duelverse.Core;
using Duelverse.DuelWorker;
using Duelverse.EngineAdapter.Native;
using NUnit.Framework;

namespace Duelverse.Tests;

public class DuelWorkerSessionTests
{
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

        Assert.That(
            snapshotA.State.Cards
                .Where(card => card.Controller == 1 && card.Location == 2)
                .All(card => card.Code == 0),
            Is.True);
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
        Assert.That(snapshotA.VisualEvents.Where(e => e.Type == "draw" && e.Player == 1).All(e => e.Code == 0),
            Is.True, "Opponent draw events must never leak the drawn card code.");
        Assert.That(snapshotA.VisualEvents.Where(e => e.Type == "card_location")
            .Where(e => e.Location.Controller == 1 && e.Location.Location == 8)
            .All(e => e.Code == 0), Is.True, "Face-down opponent sets must not leak their code.");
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
}
