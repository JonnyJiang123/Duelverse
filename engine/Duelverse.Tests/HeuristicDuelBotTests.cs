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
public class HeuristicDuelBotTests
{
    [Test] public void BotsFinishRealDuelByLifePointDamage()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        var errors=new List<string>(); var events=new List<DuelEvent>(); DuelPrompt prompt=null;
        using var adapter=new LocalOcgCoreAdapter(repo,_=>{},(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        var bots=new[]{new HeuristicDuelBot(repo),new HeuristicDuelBot(repo)};
        adapter.OnEventsProduced+=batch=>events.AddRange(batch);adapter.OnPromptRequested+=p=>prompt=p;
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{1,2,3,4},pack.Decks[0].Main.ToArray(),pack.Decks[1].Main.ToArray(),pack.Decks[0].Extra.ToArray(),pack.Decks[1].Extra.ToArray()));
        for(int i=0;i<1000&&!events.OfType<WinEvent>().Any();i++)
        {
            prompt=null;adapter.StepUntilAwaitingOrEnd(); if(events.OfType<WinEvent>().Any())break;
            Assert.That(prompt,Is.Not.Null);
            byte player=Player(prompt);
            adapter.SubmitResponse(bots[player].Decide(prompt,adapter.QueryAuthoritativeSnapshot(player)));
        }
        Assert.That(events.OfType<WinEvent>().Count(),Is.GreaterThanOrEqualTo(1));
        Assert.That(adapter.QueryAuthoritativeSnapshot(0).LifePoints.Any(lp=>lp==0),Is.True, $"LP={string.Join(",",adapter.QueryAuthoritativeSnapshot(0).LifePoints)} wins={string.Join(",",events.OfType<WinEvent>().Select(x=>$"{x.Player}:{x.Reason}"))} attacks={events.OfType<AttackEvent>().Count()} turns={events.OfType<TurnEvent>().Count()}");
        Assert.That(events.OfType<AttackEvent>().Any(),Is.True);
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ChoosesFavorableAttackAndActivatesBothTrapTypes()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var bot=new HeuristicDuelBot(new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis")));
        var state=new AuthoritativeDuelState(new uint[]{8000,8000},new uint[]{15,15},new[]{
            new DuelCardState(90000007,0,0,4,0,1,true,1800,1200),
            new DuelCardState(90000003,1,1,4,0,1,true,1200,800)},1,0,8);
        var attack=new BattleCommandPrompt(0,Array.Empty<EffectOption>(),new[]{new AttackOption(new PromptCard(90000007,0,4,0),false)},true,true);
        Assert.That(Value(bot.Decide(attack,state)),Is.EqualTo(1));
        var dangerous=new AuthoritativeDuelState(new uint[]{8000,8000},new uint[]{15,15},new[]{
            new DuelCardState(90000007,0,0,4,0,1,true,1800,1200),
            new DuelCardState(90000001,1,1,4,0,1,true,2500,2000)},1,0,8);
        Assert.That(Value(bot.Decide(attack,dangerous)),Is.EqualTo(2));
        foreach(uint code in new uint[]{90000021,90000023})
        {
            var option=new ChainOption(code,new LocInfoDto(0,8,0,8),0,0);
            var chain=new ChainPrompt(0,0,false,0x1000,0,new[]{option});
            Assert.That(Value(bot.Decide(chain,state)),Is.Zero);
        }
    }
    private static int Value(DuelResponseDto response)
    {
        var property=typeof(DuelResponseDto).GetProperty("Bytes",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        return BitConverter.ToInt32((byte[])property.GetValue(response),0);
    }
    private static byte Player(DuelPrompt p) => p switch {
        IdleCommandPrompt x=>x.Player, BattleCommandPrompt x=>x.Player, ChainPrompt x=>x.Player,
        EffectYesNoPrompt x=>x.Player, YesNoPrompt x=>x.Player, OptionPrompt x=>x.Player,
        PositionPrompt x=>x.Player, PlacePrompt x=>x.Player, CardSelectionPrompt x=>x.Player,
        TributePrompt x=>x.Player, SelectUnselectPrompt x=>x.Player, SumSelectionPrompt x=>x.Player,
        _=>throw new InvalidOperationException($"Unexpected prompt {p.GetType().Name} ({p.MessageType})") };
}
