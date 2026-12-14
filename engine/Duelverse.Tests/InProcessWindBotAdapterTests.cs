#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class InProcessWindBotAdapterTests
{
    [Test]
    public void ChoosesFavorableAttackWithoutStartingAChildProcess()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        string database = Path.Combine(root, "cards.cdb");
        var state = new AuthoritativeDuelState(
            new uint[] { 8000, 8000 },
            new uint[] { 15, 15 },
            new[]
            {
                new DuelCardState(90000007, 1, 1, 4, 0, 1, true, 1800, 1200),
                new DuelCardState(90000003, 0, 0, 4, 0, 1, true, 1200, 800)
            }, 1, 0, 0x80);
        var prompt = new BattleCommandPrompt(
            1,
            Array.Empty<EffectOption>(),
            new[] { new AttackOption(new PromptCard(90000007, 1, 4, 0), false) },
            true,
            true);

        using var bot = new InProcessWindBotAdapter(database);
        var response = bot.Decide(prompt, state);

        Assert.That(BitConverter.ToInt32(response.ToArray(), 0), Is.EqualTo(1),
            "WindBot should choose ATTACK for a lethal favorable battle.");
    }

    [Test]
    public void CompletesARealDuelAgainstHeuristicOpponent()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        var pack = new CardPackLoader().Scan(Path.Combine(root, "Packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "Fixtures", "ignis"));
        var errors = new List<string>();
        DuelPrompt? prompt = null;
        bool won = false;
        using var adapter = new LocalOcgCoreAdapter(
            repo,
            _ => { },
            (type, text) =>
            {
                if (type == OcgLogType.Error || type == OcgLogType.FromScript) errors.Add(text);
            });
        using var windBot = new InProcessWindBotAdapter(Path.Combine(root, "cards.cdb"));
        var heuristic = new HeuristicDuelBot(repo);
        adapter.OnEventsProduced += batch => won |= batch.Any(item => item is WinEvent);
        adapter.OnPromptRequested += value => prompt = value;
        var player = pack.Decks.Single(deck => deck.Name == "astral_dragon");
        var opponent = pack.Decks.Single(deck => deck.Name == "shadow_mage");
        adapter.InitializeDuel(new DuelStartConfig(
            new ulong[] { 41, 42, 43, 44 },
            player.Main.ToArray(),
            opponent.Main.ToArray(),
            player.Extra.ToArray(),
            opponent.Extra.ToArray()));

        for (int step = 0; step < 1000 && !won; step++)
        {
            prompt = null;
            adapter.StepUntilAwaitingOrEnd();
            if (won) break;
            Assert.That(prompt, Is.Not.Null, $"No prompt or win at step {step}.");
            byte playerId = Player(prompt!);
            var state = adapter.QueryAuthoritativeSnapshot(playerId);
            var response = playerId == 0
                ? heuristic.Decide(prompt!, state)
                : windBot.Decide(prompt!, state);
            adapter.SubmitResponse(response);
        }

        Assert.That(won, Is.True, "The in-process duel did not reach a winner.");
        Assert.That(errors, Is.Empty, string.Join("\n", errors));
    }

    private static byte Player(DuelPrompt prompt) => prompt switch
    {
        IdleCommandPrompt value => value.Player,
        BattleCommandPrompt value => value.Player,
        ChainPrompt value => value.Player,
        EffectYesNoPrompt value => value.Player,
        YesNoPrompt value => value.Player,
        OptionPrompt value => value.Player,
        PositionPrompt value => value.Player,
        PlacePrompt value => value.Player,
        CardSelectionPrompt value => value.Player,
        TributePrompt value => value.Player,
        SelectUnselectPrompt value => value.Player,
        SumSelectionPrompt value => value.Player,
        _ => throw new InvalidOperationException($"Unsupported prompt {prompt.MessageType} ({prompt.GetType().Name})")
    };
}
