using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;
public class LocalAdapterTests
{
    [Test] public void StartsRealDecksAndRespondsToPromptWithoutNativePointers()
    {
        var root=Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs");
        var pack=new CardPackLoader().Scan(root).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        var warnings=new List<string>();var errors=new List<string>();
        using IDuelEngineAdapter adapter=new LocalOcgCoreAdapter(repo,warnings.Add,(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        var events=new List<DuelEvent>();DuelPrompt prompt=null;
        adapter.OnEventsProduced+=batch=>events.AddRange(batch);
        adapter.OnPromptRequested+=p=>prompt=p;
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{1,2,3,4},pack.Decks[0].Main.ToArray(),pack.Decks[1].Main.ToArray(),pack.Decks[0].Extra.ToArray(),pack.Decks[1].Extra.ToArray()));
        adapter.StepUntilAwaitingOrEnd();
        Assert.That(events.OfType<DrawEvent>().Count(),Is.EqualTo(2));
        Assert.That(events.OfType<DrawEvent>().Sum(e=>e.Cards.Count),Is.EqualTo(10));
        Assert.That(prompt,Is.Not.Null);
        Assert.Throws<InvalidOperationException>(()=>adapter.StepUntilAwaitingOrEnd());
        if(prompt is ChainPrompt)adapter.SubmitResponse(DuelResponseDto.Integer(-1));
        else if(prompt is IdleCommandPrompt)adapter.SubmitResponse(DuelResponseDto.Command(7));
        else Assert.Fail("Unexpected initial prompt: "+prompt.GetType().Name);
        Assert.Throws<InvalidOperationException>(()=>adapter.SubmitResponse(DuelResponseDto.Integer(-1)));
        adapter.StepUntilAwaitingOrEnd();
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void SynchroSummonThroughAdapterSelectsMaterials()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        var errors=new List<string>();
        using var adapter=new LocalOcgCoreAdapter(repo,_=>{},(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        DuelPrompt prompt=null;var events=new List<DuelEvent>();
        adapter.OnPromptRequested+=p=>prompt=p;adapter.OnEventsProduced+=batch=>events.AddRange(batch);
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{11,22,33,44},Enumerable.Repeat(90000007u,20).ToArray(),Enumerable.Repeat(90000007u,20).ToArray(),new uint[]{90000013},flags:OcgNative.DUEL_MODE_MR5|2));
        var handle=(OcgDuelHandle)typeof(LocalOcgCoreAdapter).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(adapter);
        var ptr=(IntPtr)typeof(OcgDuelHandle).GetField("duel",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(handle);
        foreach(var pair in new[]{(90000011u,0u),(90000009u,1u)}){var card=new OcgNewCardInfo{team=0,duelist=0,code=pair.Item1,con=0,loc=4,seq=pair.Item2,pos=1};OcgNative.OCG_DuelNewCard(ptr,ref card);}
        bool chosen=false,selected=false,summoned=false;
        for(int i=0;i<60&&!summoned;i++)
        {
            prompt=null;adapter.StepUntilAwaitingOrEnd();
            summoned=events.OfType<CardLocationEvent>().Any(e=>e.MessageType==62 && e.Code==90000013);
            if(summoned)break;
            if(prompt is IdleCommandPrompt idle){int n=idle.SpecialSummon.ToList().FindIndex(x=>x.Code==90000013);Assert.That(n,Is.GreaterThanOrEqualTo(0));adapter.SubmitResponse(DuelResponseDto.Command(1,(ushort)n));chosen=true;}
            else if(prompt is SelectUnselectPrompt select){selected=true;adapter.SubmitResponse(select.Finishable?DuelResponseDto.Integer(-1):DuelResponseDto.SelectUnselect(0));}
            else if(prompt is PositionPrompt position)adapter.SubmitResponse(DuelResponseDto.Integer((position.Positions & 1)!=0?1:4));
            else if(prompt is ChainPrompt)adapter.SubmitResponse(DuelResponseDto.Integer(-1));
            else if(prompt is PlacePrompt place){int n=Enumerable.Range(0,5).First(x=>(place.UnavailableMask&(1u<<x))==0);adapter.SubmitResponse(DuelResponseDto.Places(new PlaceSelection(place.Player,4,(byte)n)));}
            else Assert.Fail("Unexpected prompt: "+prompt?.GetType().Name);
        }
        Assert.That(chosen,Is.True);Assert.That(selected,Is.True);Assert.That(summoned,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void RealDecksCanReachDuelEndThroughAdapter()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        var errors=new List<string>();var events=new List<DuelEvent>();DuelPrompt prompt=null;
        using IDuelEngineAdapter adapter=new LocalOcgCoreAdapter(repo,_=>{},(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        adapter.OnEventsProduced+=batch=>events.AddRange(batch);adapter.OnPromptRequested+=p=>prompt=p;
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{1,2,3,4},pack.Decks[0].Main.ToArray(),pack.Decks[1].Main.ToArray(),pack.Decks[0].Extra.ToArray(),pack.Decks[1].Extra.ToArray()));
        for(int i=0;i<300&&!events.OfType<WinEvent>().Any();i++)
        {
            prompt=null;adapter.StepUntilAwaitingOrEnd();
            if(events.OfType<WinEvent>().Any())break;
            if(prompt is IdleCommandPrompt idle){Assert.That(idle.ToEnd,Is.True);adapter.SubmitResponse(DuelResponseDto.Command(7));}
            else if(prompt is ChainPrompt chain)adapter.SubmitResponse(DuelResponseDto.Integer(chain.Forced?0:-1));
            else if(prompt is CardSelectionPrompt cards)adapter.SubmitResponse(DuelResponseDto.SelectCards(Enumerable.Range(0,(int)cards.Min).Select(x=>(uint)x).ToArray()));
            else if(prompt is YesNoPrompt || prompt is EffectYesNoPrompt)adapter.SubmitResponse(DuelResponseDto.Integer(0));
            else Assert.Fail("Unexpected prompt: "+prompt?.GetType().Name);
        }
        Assert.That(events.OfType<WinEvent>().Count(),Is.EqualTo(1));
        Assert.That(events.OfType<TurnEvent>().Count(),Is.GreaterThan(10));
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
}
