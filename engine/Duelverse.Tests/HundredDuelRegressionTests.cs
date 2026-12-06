using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;
public class HundredDuelRegressionTests
{
    [Test] public void OneHundredSeededBotDuelsCompleteWithoutRetriesWithin15Seconds()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        var failures=new List<string>(); int completed=0; var timer=Stopwatch.StartNew();
        for(ulong seed=1;seed<=100;seed++)
        {
            try { RunDuel(seed,repo,pack); completed++; }
            catch(Exception ex) { failures.Add($"seed {seed}: {ex.GetType().Name}: {ex.Message}"); }
        }
        timer.Stop();
        TestContext.WriteLine($"Completed {completed}/100 seeded duels in {timer.Elapsed.TotalSeconds:F3}s");
        Assert.That(failures,Is.Empty,string.Join("\n",failures));
        Assert.That(timer.Elapsed.TotalSeconds,Is.LessThan(15),"100 duels exceeded the performance budget.");
    }
    private static void RunDuel(ulong seed,PackCardRepository repo,CardPack pack)
    {
        var errors=new List<string>(); DuelPrompt prompt=null; bool won=false;
        using var adapter=new LocalOcgCoreAdapter(repo,_=>{},(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        var bots=new[]{new HeuristicDuelBot(repo),new HeuristicDuelBot(repo)};
        adapter.OnEventsProduced+=batch=>{if(batch.Any(e=>e is WinEvent))won=true;};adapter.OnPromptRequested+=p=>prompt=p;
        var a=pack.Decks[(int)(seed%2)]; var b=pack.Decks[(int)((seed+1)%2)];
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{seed,seed*17+1,seed*113+2,seed*997+3},a.Main.ToArray(),b.Main.ToArray(),a.Extra.ToArray(),b.Extra.ToArray()));
        for(int step=0;step<1000&&!won;step++)
        {
            prompt=null;adapter.StepUntilAwaitingOrEnd(); if(won)break;
            if(prompt is RetryPrompt)throw new InvalidOperationException($"MSG_RETRY at step {step}");
            if(prompt==null)throw new InvalidOperationException($"No prompt or win at step {step}");
            byte player=Player(prompt);
            try { adapter.SubmitResponse(bots[player].Decide(prompt,adapter.QueryAuthoritativeSnapshot(player))); }
            catch(Exception ex) { throw new InvalidOperationException($"step {step}, prompt {prompt.GetType().Name}: {ex.Message}",ex); }
        }
        if(!won)throw new InvalidOperationException("Step limit reached without a winner");
        if(errors.Count>0)throw new InvalidOperationException("Native/Lua errors: "+string.Join("; ",errors));
    }
    private static byte Player(DuelPrompt p) => p switch {
        IdleCommandPrompt x=>x.Player, BattleCommandPrompt x=>x.Player, ChainPrompt x=>x.Player,
        EffectYesNoPrompt x=>x.Player, YesNoPrompt x=>x.Player, OptionPrompt x=>x.Player,
        PositionPrompt x=>x.Player, PlacePrompt x=>x.Player, CardSelectionPrompt x=>x.Player,
        TributePrompt x=>x.Player, SelectUnselectPrompt x=>x.Player, SumSelectionPrompt x=>x.Player,
        _=>throw new InvalidOperationException($"Unsupported prompt {p.MessageType} ({p.GetType().Name})") };
}
