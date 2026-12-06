using System;
using System.IO;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class WindBotAdapterTests
{
    [Test]
    public void LocalWorkerUsesWindBotBattleStrategy()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        string worker = Path.Combine(root, "Duelverse.WindBotWorker.dll");
        string database = Path.Combine(root, "cards.cdb");
        string dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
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

        using var bot = new WindBotAdapter(dotnet, worker, database, root);
        var response = bot.Decide(prompt, state);

        Assert.That(BitConverter.ToInt32(response.ToArray(), 0), Is.EqualTo(1), "WindBot should choose ATTACK for a lethal favorable battle.");
        Assert.That(bot.IsRunning, Is.True);
    }
}
