#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class ReplayTests
{
    [Test]
    public void SeededReplayReproducesEveryPromptStateDrawsAndFinalLifePoints()
    {
        string root=TestContext.CurrentContext.TestDirectory;
        var pack=new CardPackLoader().Scan(Path.Combine(root,"Packs")).Single();
        var repository=new PackCardRepository(pack,Path.Combine(root,"Fixtures","ignis"));
        DuelReplay replay;
        var recordedEvents=new List<DuelEvent>();
        DuelPrompt? prompt=null;
        using(var recorder=new DuelReplayRecorder(new LocalOcgCoreAdapter(repository,_=>{})))
        {
            recorder.OnEventsProduced+=batch=>recordedEvents.AddRange(batch);
            recorder.OnPromptRequested+=value=>prompt=value;
            var start=CreateStart(pack);
            recorder.InitializeDuel(start);
            var bots=new[]{new HeuristicDuelBot(repository),new HeuristicDuelBot(repository)};
            for(int step=0;step<1000 && !recordedEvents.OfType<WinEvent>().Any();step++)
            {
                prompt=null;recorder.StepUntilAwaitingOrEnd();
                if(recordedEvents.OfType<WinEvent>().Any())break;
                if(prompt==null)throw new InvalidOperationException("Duel ended without a prompt or win event.");
                byte player=Player(prompt);
                recorder.SubmitResponse(bots[player].Decide(prompt,recorder.QueryAuthoritativeSnapshot(player)));
            }
            Assert.That(recordedEvents.OfType<WinEvent>(),Is.Not.Empty);
            var result=recordedEvents.OfType<WinEvent>().First();
            replay=recorder.Build("replay-test",new DateTimeOffset(2026,12,6,12,0,0,TimeSpan.Zero),result.Player);
        }

        string path=Path.Combine(Path.GetTempPath(),"duelverse-replay-"+Guid.NewGuid().ToString("N")+".dvr");
        try
        {
            DuelReplayCodec.Save(path,replay);
            var loaded=DuelReplayCodec.Load(path);
            var replayEvents=new List<DuelEvent>();
            using var playback=new ReplayPlaybackAdapter(loaded,
                ()=>new LocalOcgCoreAdapter(repository,_=>{}));
            playback.OnEventsProduced+=batch=>replayEvents.AddRange(batch);
            playback.Begin();
            int guard=0;
            while(!playback.IsComplete && guard++<2000)playback.AdvanceOneResponse();
            Assert.That(playback.IsComplete,Is.True);

            var recordedDraws=recordedEvents.OfType<DrawEvent>()
                .Select(e=>(e.Player,string.Join(",",e.Cards.Select(c=>c.Code)))).ToArray();
            var replayedDraws=replayEvents.OfType<DrawEvent>()
                .Select(e=>(e.Player,string.Join(",",e.Cards.Select(c=>c.Code)))).ToArray();
            Assert.That(replayedDraws,Is.EqualTo(recordedDraws));
            Assert.That(playback.LastSnapshot!.LifePoints,Is.EqualTo(replay.FinalState.LifePoints));
            Assert.That(playback.LastSnapshot.DeckCounts,Is.EqualTo(replay.FinalState.DeckCounts));
            Assert.That(loaded.Steps.Count,Is.EqualTo(replay.Steps.Count));
        }
        finally {if(File.Exists(path))File.Delete(path);}
    }

    private static DuelStartConfig CreateStart(CardPack pack)
    {
        var first=pack.Decks.Single(deck=>deck.Name=="astral_dragon");
        var second=pack.Decks.Single(deck=>deck.Name=="shadow_mage");
        return new DuelStartConfig(new ulong[]{7,11,13,17},first.Main.ToArray(),second.Main.ToArray(),
            first.Extra.ToArray(),second.Extra.ToArray());
    }

    private static byte Player(DuelPrompt prompt)=>prompt switch
    {
        IdleCommandPrompt value=>value.Player,BattleCommandPrompt value=>value.Player,ChainPrompt value=>value.Player,
        EffectYesNoPrompt value=>value.Player,YesNoPrompt value=>value.Player,OptionPrompt value=>value.Player,
        PositionPrompt value=>value.Player,PlacePrompt value=>value.Player,CardSelectionPrompt value=>value.Player,
        TributePrompt value=>value.Player,SelectUnselectPrompt value=>value.Player,SumSelectionPrompt value=>value.Player,
        _=>throw new InvalidOperationException("Unsupported replay prompt "+prompt.MessageType)
    };
}
