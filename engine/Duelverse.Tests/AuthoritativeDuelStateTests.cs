using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using NUnit.Framework;

namespace Duelverse.Tests;
public class AuthoritativeDuelStateTests
{
    [Test] public void SnapshotQueryRequestsThePublicFlag()
    {
        Assert.That(NativeStateQuery.QueryFlags & NativeStateQuery.IsPublicFlag,
            Is.EqualTo(NativeStateQuery.IsPublicFlag),
            "NativeStateQuery must request QUERY_IS_PUBLIC so public hand cards are visible.");
        Assert.That(NativeStateQuery.QueryFlags & 0x303u, Is.EqualTo(0x303u));
        Assert.That(NativeStateQuery.QueryFlags & 0x40000u, Is.EqualTo(0x40000u));
    }

    [Test] public void FiltersBothViewsAndPreservesPublicInformation()
    {
        var cards=new[]{
            new DuelCardState(101,1,1,2,0,8,false),
            new DuelCardState(102,1,1,2,1,8,true),
            new DuelCardState(103,1,1,8,0,8,false),
            new DuelCardState(104,1,1,4,0,1,true),
            new DuelCardState(105,1,1,32,0,8,false),
            new DuelCardState(106,1,1,16,0,1,true),
            new DuelCardState(107,1,1,64,0,8,false)};
        var state=new AuthoritativeDuelState(new uint[]{8000,7000},new uint[]{15,14},cards,2,1,4);
        var view=state.ForViewer(0);
        Assert.That(view.Cards.Select(c=>c.CardCode),Is.EqualTo(new uint[]{0,102,0,104,0,106,0}));
        Assert.That(state.ForViewer(1).Cards.Select(c=>c.CardCode),Is.EqualTo(cards.Select(c=>c.CardCode)));
        Assert.That(view.LifePoints,Is.EqualTo(new uint[]{8000,7000}));
        Assert.Throws<ArgumentOutOfRangeException>(()=>state.ForViewer(2));
    }
    [Test] public void RealEngineSnapshotsUpdateAndMaskOpponentHandAndSetCard()
    {
        var pack=new CardPackLoader().Scan(Path.Combine(TestContext.CurrentContext.TestDirectory,"Packs")).Single();
        var repo=new PackCardRepository(pack,Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures","ignis"));
        using var adapter=new LocalOcgCoreAdapter(repo,_=>{});
        adapter.InitializeDuel(new DuelStartConfig(new ulong[]{1,2,3,4},pack.Decks[0].Main.ToArray(),pack.Decks[1].Main.ToArray()));
        var initial=adapter.QueryAuthoritativeSnapshot(0);
        var handle=(OcgDuelHandle)typeof(LocalOcgCoreAdapter).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(adapter);
        var ptr=(IntPtr)typeof(OcgDuelHandle).GetField("duel",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(handle);
        var set=new OcgNewCardInfo{team=1,duelist=0,code=90000001,con=1,loc=8,seq=0,pos=8};
        OcgNative.OCG_DuelNewCard(ptr,ref set);
        adapter.StepUntilAwaitingOrEnd();
        var view=adapter.QueryAuthoritativeSnapshot(0); var other=adapter.QueryAuthoritativeSnapshot(1);
        Assert.That(view.Cards.Count(c=>c.Controller==1 && c.Location==2),Is.EqualTo(5));
        Assert.That(view.Cards.Where(c=>c.Controller==1 && c.Location==2).All(c=>c.CardCode==0),Is.True);
        Assert.That(other.Cards.Where(c=>c.Controller==1 && c.Location==2).All(c=>c.CardCode!=0),Is.True);
        Assert.That(view.Cards.Single(c=>c.Controller==1 && c.Location==8).CardCode,Is.Zero);
        Assert.That(other.Cards.Single(c=>c.Controller==1 && c.Location==8).CardCode,Is.EqualTo(90000001));
        Assert.That(view.DeckCounts,Is.EqualTo(new uint[]{15,15}));
        Assert.That(initial.DeckCounts,Is.EqualTo(new uint[]{20,20}));
        Assert.That(view.LifePoints,Is.EqualTo(new uint[]{8000,8000}));
        Assert.That(view.TurnNumber,Is.EqualTo(1));
        Assert.That(view.Cards.Any(c=>c.Location==1),Is.False);
    }
}
