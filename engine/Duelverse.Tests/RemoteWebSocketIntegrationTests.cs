using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class RemoteWebSocketIntegrationTests
{
    [Test]
    public void ConnectionFailureMarksAdapterFailedWithLastError()
    {
        using var adapter = new RemoteWebSocketAdapter(
            new RemoteDuelConnection("ws://127.0.0.1:1/ws", "offline", "Offline", "astral_dragon"));
        adapter.InitializeDuel(LocalConfig(), waitForFirstSnapshot: false);
        WaitUntil(() => adapter.Failed, 5);
        Assert.That(adapter.LastError, Is.Not.Empty);
    }

    [Test]
    [Explicit("Requires a local Phase 5 gateway and authoritative duel worker.")]
    public void TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect()
    {
        string url = Environment.GetEnvironmentVariable("DUELVERSE_GATEWAY_URL")
            ?? "ws://127.0.0.1:18090/ws";
        string root = TestContext.CurrentContext.TestDirectory;
        var pack = new CardPackLoader().Scan(Path.Combine(root, "Packs")).Single();
        var repository = new PackCardRepository(pack, Path.Combine(root, "Fixtures", "ignis"));
        var bots = new[]
        {
            new HeuristicDuelBot(repository),
            new HeuristicDuelBot(repository)
        };
        var wins = new List<WinEvent>();
        var remoteA = new RemoteWebSocketAdapter(
            new RemoteDuelConnection(url, "remote-a", "Remote A", "astral_dragon"));
        remoteA.OnEventsProduced += events => { lock (wins) wins.AddRange(events.OfType<WinEvent>()); };
        var remoteB = new RemoteWebSocketAdapter(
            new RemoteDuelConnection(url, "remote-b", "Remote B", "shadow_mage"));
        remoteB.OnEventsProduced += events => { lock (wins) wins.AddRange(events.OfType<WinEvent>()); };

        try
        {
            var startA = Task.Run(() => remoteA.InitializeDuel(LocalConfig()));
            remoteB.InitializeDuel(LocalConfig());
            startA.GetAwaiter().GetResult();
            WaitUntil(() => remoteA.QueryAuthoritativeSnapshot(remoteA.ViewerSeat) != null, 10);

            var reconnect = remoteA.Connection;
            int originalSeat = remoteA.ViewerSeat;
            ulong sequenceBeforeDrop = remoteA.LastRoomSequence;
            remoteA.Dispose();
            remoteA = new RemoteWebSocketAdapter(reconnect);
            remoteA.OnEventsProduced += events => { lock (wins) wins.AddRange(events.OfType<WinEvent>()); };
            remoteA.InitializeDuel(LocalConfig());
            Assert.That(remoteA.LastRoomSequence, Is.GreaterThanOrEqualTo(sequenceBeforeDrop));
            Assert.That(remoteA.ViewerSeat, Is.EqualTo(originalSeat));

            int decisions = 0;
            while (true)
            {
                remoteA.Pump();
                remoteB.Pump();
                lock (wins) if (wins.Count > 0) break;
                var choices = new[]
                {
                    (adapter: (IDuelEngineAdapter)remoteA, seat: remoteA.ViewerSeat),
                    (adapter: (IDuelEngineAdapter)remoteB, seat: remoteB.ViewerSeat)
                };
                var active = choices.FirstOrDefault(item => CurrentPrompt(item.adapter) != null);
                if (active.adapter == null)
                {
                    Thread.Sleep(5);
                    continue;
                }
                var prompt = CurrentPrompt(active.adapter)!;
                Assert.That(Player(prompt), Is.EqualTo(active.seat));
                active.adapter.SubmitResponse(bots[active.seat].Decide(
                    prompt,
                    active.adapter.QueryAuthoritativeSnapshot(active.seat)));
                active.adapter.StepUntilAwaitingOrEnd();
                decisions++;
                Assert.That(decisions, Is.LessThan(2000), "Remote duel exceeded the decision limit.");
            }

            lock (wins)
            {
                Assert.That(wins, Is.Not.Empty);
                Assert.That(wins.Select(win => win.Player).Distinct().Count(), Is.EqualTo(1));
            }
            Assert.That(decisions, Is.GreaterThan(0));
            TestContext.Progress.WriteLine(
                $"REMOTE_RECONNECT_PASS decisions={decisions} sequence={remoteA.LastRoomSequence}");
        }
        finally
        {
            remoteA.Dispose();
            remoteB.Dispose();
        }
    }

    private static DuelStartConfig LocalConfig()
        => new DuelStartConfig(new ulong[] { 1, 2, 3, 4 }, Array.Empty<uint>(), Array.Empty<uint>());

    private static DuelPrompt CurrentPrompt(IDuelEngineAdapter adapter)
        => adapter is RemoteWebSocketAdapter remote ? remote.CurrentPrompt : null;

    private static void WaitUntil(Func<bool> condition, int seconds)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new TimeoutException();
            Thread.Sleep(10);
        }
    }

    private static byte Player(DuelPrompt prompt)
    {
        if (prompt is IdleCommandPrompt idle) return idle.Player;
        if (prompt is BattleCommandPrompt battle) return battle.Player;
        if (prompt is ChainPrompt chain) return chain.Player;
        if (prompt is EffectYesNoPrompt effect) return effect.Player;
        if (prompt is YesNoPrompt yesNo) return yesNo.Player;
        if (prompt is OptionPrompt option) return option.Player;
        if (prompt is PositionPrompt position) return position.Player;
        if (prompt is PlacePrompt place) return place.Player;
        if (prompt is CardSelectionPrompt cards) return cards.Player;
        if (prompt is TributePrompt tribute) return tribute.Player;
        if (prompt is SelectUnselectPrompt select) return select.Player;
        if (prompt is SumSelectionPrompt sum) return sum.Player;
        throw new InvalidOperationException("Unsupported remote prompt " + prompt.MessageType);
    }
}
