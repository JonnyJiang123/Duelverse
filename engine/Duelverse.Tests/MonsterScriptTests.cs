using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Duelverse.Protocol;
using Duelverse.Core;
using Duelverse.EngineAdapter.Native;
using NUnit.Framework;
namespace Duelverse.Tests;
public partial class MonsterScriptTests
{
    private sealed class OriginalRepository : ICardRepository
    {
        private readonly Dictionary<uint,SqliteCard> cards;
        public OriginalRepository(){using var db=new SqliteRepository(Path.Combine(TestContext.CurrentContext.TestDirectory,"cards.cdb"));cards=db.ReadAllCards().ToDictionary(c=>(uint)c.Id);}
        public bool TryGetCardData(uint code,out CardRecord record)
        {
            if(code==99000002){record=new CardRecord{Code=code,Type=2};return true;}
            if(code==99000001){record=new CardRecord{Code=code,Type=0x21,Level=4,Attribute=1,Race=1,Attack=1000,Defense=1000};return true;}
            if(!cards.TryGetValue(code,out var c)){record=null;return false;}
            record=new CardRecord{Code=code,Alias=(uint)c.Alias,Type=(uint)c.Type,Level=(uint)c.Level,Attribute=(uint)c.Attribute,Race=c.Race,Attack=(int)c.Attack,Defense=(int)c.Defense,SetCodes=c.SetCode==0?Array.Empty<ushort>():new[]{(ushort)c.SetCode}};return true;
        }
        public bool TryLoadScriptBytes(string name,out byte[] bytes)
        {
            string root=TestContext.CurrentContext.TestDirectory;
            string original=Path.Combine(root,"OriginalScripts",Path.GetFileName(name));
            string shared=Path.Combine(root,"Fixtures","ignis",Path.GetFileName(name));
            string test=Path.Combine(root,"Fixtures","test_cards",Path.GetFileName(name));
            string path=File.Exists(original)?original:File.Exists(test)?test:shared;
            if(File.Exists(path)){bytes=File.ReadAllBytes(path);return true;}bytes=Array.Empty<byte>();return false;
        }
    }
    [TestCase(90000001u)] [TestCase(90000002u)] [TestCase(90000003u)] [TestCase(90000004u)] [TestCase(90000005u)] [TestCase(90000006u)] [TestCase(90000007u)] [TestCase(90000008u)] [TestCase(90000009u)] [TestCase(90000010u)] [TestCase(90000011u)] [TestCase(90000012u)] [TestCase(90000013u)]
    public void MonsterScriptLoadsInNativeCore(uint code)
    {
        var errors=new List<string>();
        using var duel=new OcgDuelHandle(new OriginalRepository(),(type,text)=>{if(type==OcgLogType.Error || type==OcgLogType.FromScript)errors.Add(text);});
        duel.CreateAndStart(new ulong[]{1,2,3,4},Enumerable.Repeat(code,10).ToArray(),Enumerable.Repeat(90000007u,10).ToArray());
        duel.StepProcess();
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    private static void AddCard(OcgDuelHandle duel,uint code,byte player,uint location,uint sequence,uint position)
    {
        var field=typeof(OcgDuelHandle).GetField("duel",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var ptr=(IntPtr)field.GetValue(duel)!;
        var info=new OcgNewCardInfo{team=player,duelist=0,code=code,con=player,loc=location,seq=sequence,pos=position};
        OcgNative.OCG_DuelNewCard(ptr,ref info);
    }
    private static OcgDuelHandle Setup(Action<OcgDuelHandle> setup,List<string> errors)
    {
        var duel=new OcgDuelHandle(new OriginalRepository(),(type,text)=>{if(type==OcgLogType.Error||type==OcgLogType.FromScript)errors.Add(text);});
        duel.CreateAndStart(new ulong[]{11,22,33,44},Enumerable.Repeat(90000007u,20).ToArray(),Enumerable.Repeat(90000007u,20).ToArray(),OcgNative.DUEL_MODE_MR5|2);
        setup(duel);return duel;
    }
    private static IEnumerable<RawOcgFrame> Frames(byte[] bytes)=>OcgMessageFramer.ParseFrames(bytes,_=>true);
    private static IdleCommandPrompt FirstIdle(OcgDuelHandle duel)
    {
        for(int i=0;i<80;i++)
        {
            var result=duel.StepProcess();
            foreach(var frame in Frames(result.Messages))
            {
                if(frame.MessageType==1)Assert.Fail("Native core rejected response");
                if(frame.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
                if(frame.MessageType==11)return (IdleCommandPrompt)OcgPromptDecoder.Decode(frame);
            }
        }
        throw new InvalidOperationException("No idle prompt");
    }
    [Test] public void DragonSpecialSummonRequiresDragonOnField()
    {
        var errors=new List<string>();
        using var duel=Setup(d=>{AddCard(d,90000001,0,2,0,8);AddCard(d,90000003,0,4,0,1);},errors);
        var p=FirstIdle(duel);Assert.That(p.SpecialSummon.Any(c=>c.Code==90000001),Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShadowStalkerRequiresOpponentAndSummonsDefensively()
    {
        var errors=new List<string>();
        using var duel=Setup(d=>{AddCard(d,90000012,0,2,0,8);AddCard(d,90000007,1,4,0,1);},errors);
        var p=FirstIdle(duel);int index=p.SpecialSummon.ToList().FindIndex(c=>c.Code==90000012);Assert.That(index,Is.GreaterThanOrEqualTo(0));
        duel.SetResponse(ResponseEncoder.Command(1,(ushort)index));bool summoned=false;
        for(int i=0;i<100&&!summoned;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Invalid summon response");
            if(f.MessageType==18){var x=(PlacePrompt)OcgPromptDecoder.Decode(f);for(byte j=0;j<5;j++)if((x.UnavailableMask&(1u<<j))==0){duel.SetResponse(ResponseEncoder.Place(x.Player,4,j));break;}}
            if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
            if(f.MessageType==62){var e=(CardLocationEvent)OcgEventDecoder.Decode(f);if(e.Code==90000012){Assert.That(e.Location.Position,Is.EqualTo(4));summoned=true;}}
        }
        Assert.That(summoned,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void WindSpriteCanAttackDirectlyPastAnEnemyMonster()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000008,0,4,0,1);AddCard(d,90000007,1,4,0,1);},errors);
        var idle=FirstIdle(duel);Assert.That(idle.ToBattle,Is.True);duel.SetResponse(ResponseEncoder.Command(6));
        BattleCommandPrompt battle=null;
        for(int i=0;i<80 && battle==null;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());if(f.MessageType==10)battle=(BattleCommandPrompt)OcgPromptDecoder.Decode(f);}
        Assert.That(battle,Is.Not.Null);Assert.That(battle.Attackers.Any(x=>x.Card.Code==90000008&&x.DirectAttackable),Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void SynchroDragonIsOfferedWithLevelThreeTunerAndLevelFiveMonster()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000011,0,4,0,1);AddCard(d,90000009,0,4,1,1);AddCard(d,90000013,0,0x40,0,8);},errors);
        var p=FirstIdle(duel);Assert.That(p.SpecialSummon.Any(c=>c.Code==90000013),Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [TestCase(90000007u,false)] [TestCase(90000009u,true)]
    public void NormalMonsterIsSummonableWithRequiredTribute(uint code,bool tribute)
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,code,0,2,0,8);if(tribute)AddCard(d,90000007,0,4,0,1);},errors);
        var p=FirstIdle(duel);Assert.That(p.Summon.Any(c=>c.Code==code),Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShadowMagicianDiscardsAndSpecialSummonsFromHand()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000002,0,2,0,8),errors);
        var idle=FirstIdle(duel);int index=idle.Effects.ToList().FindIndex(x=>x.Card.Code==90000002);Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));
        bool discarded=false,summoned=false;
        for(int i=0;i<150&&!summoned;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Native core rejected effect response");
            if(f.MessageType==15)duel.SetResponse(ResponseEncoder.SelectCards(0));
            if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
            if(f.MessageType==18){var p=(PlacePrompt)OcgPromptDecoder.Decode(f);for(byte j=0;j<5;j++)if((p.UnavailableMask&(1u<<j))==0){duel.SetResponse(ResponseEncoder.Place(p.Player,4,j));break;}}
            if(f.MessageType==19)duel.SetResponse(ResponseEncoder.Integer(1));
            if(f.MessageType==50){var e=(MoveEvent)OcgEventDecoder.Decode(f);if(e.Previous.Location==2&&e.Current.Location==16)discarded=true;}
            if(f.MessageType==62){var e=(CardLocationEvent)OcgEventDecoder.Decode(f);if(e.Code==90000002)summoned=true;}
        }
        Assert.That(discarded,Is.True);Assert.That(summoned,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void HoundGainsAttackUntilDamageStep()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000005,0,4,0,1),errors);
        var idle=FirstIdle(duel);Assert.That(idle.ToBattle,Is.True);duel.SetResponse(ResponseEncoder.Command(6));bool damage=false;
        for(int i=0;i<150&&!damage;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Invalid battle response");
            if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
            if(f.MessageType==10){var p=(BattleCommandPrompt)OcgPromptDecoder.Decode(f);int index=p.Attackers.ToList().FindIndex(x=>x.Card.Code==90000005);Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(1,(ushort)index));}
            if(f.MessageType==91){var e=(DamageEvent)OcgEventDecoder.Decode(f);Assert.That((e.Player,e.Amount),Is.EqualTo(((byte)1,2000u)));damage=true;}
        }
        Assert.That(damage,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [DllImport("ocgcore",CallingConvention=CallingConvention.Cdecl)]
    private static extern IntPtr OCG_DuelQuery(IntPtr duel,out uint length,ref OcgQueryInfo info);
    private static uint QueryLevel(OcgDuelHandle duel,byte player,uint sequence)
    {
        var ptr=(IntPtr)typeof(OcgDuelHandle).GetField("duel",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(duel)!;
        var query=new OcgQueryInfo{flags=0x10,con=player,loc=4,seq=sequence};var data=OCG_DuelQuery(ptr,out uint length,ref query);
        if(data==IntPtr.Zero||length<10)throw new InvalidDataException("Missing level query");
        Assert.That(Marshal.ReadInt32(data,2),Is.EqualTo(0x10));return unchecked((uint)Marshal.ReadInt32(data,6));
    }
    private static void SummonFromHand(OcgDuelHandle duel,uint code)
    {
        var idle=FirstIdle(duel);int index=idle.Summon.ToList().FindIndex(c=>c.Code==code);
        Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(0,(ushort)index));
    }
    private static (bool Chained,bool Drew,bool SentToHand,bool Destroyed) ResolveEffect(OcgDuelHandle duel,uint code)
    {
        bool chained=false,drew=false,toHand=false,destroyed=false;
        for(int step=0;step<180;step++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==70 && ((ChainingEvent)OcgEventDecoder.Decode(f)).Code==code)chained=true;
            if(f.MessageType==1)Assert.Fail("Native core rejected effect response for "+code);
            if(f.MessageType==18){var p=(PlacePrompt)OcgPromptDecoder.Decode(f);for(byte j=0;j<5;j++)if((p.UnavailableMask&(1u<<j))==0){duel.SetResponse(ResponseEncoder.Place(p.Player,4,j));break;}}
            if(f.MessageType==19)duel.SetResponse(ResponseEncoder.Integer(1));
            if(f.MessageType==20)duel.SetResponse(ResponseEncoder.SelectCards(0));
            if(f.MessageType==12 || f.MessageType==13)duel.SetResponse(ResponseEncoder.YesNo(true));
            if(f.MessageType==15)duel.SetResponse(ResponseEncoder.SelectCards(0));
            if(f.MessageType==16){var p=(ChainPrompt)OcgPromptDecoder.Decode(f);int index=p.Options.ToList().FindIndex(x=>x.Code==code);if(index>=0){chained=true;duel.SetResponse(ResponseEncoder.Integer(index));}else duel.SetResponse(ResponseEncoder.Cancel());}
            if(f.MessageType==90)drew=true;
            if(f.MessageType==50){var e=(MoveEvent)OcgEventDecoder.Decode(f);if(e.Previous.Location==1&&e.Current.Location==2)toHand=true;if((e.Previous.Location==4||e.Previous.Location==8)&&e.Current.Location==16)destroyed=true;}
            if(f.MessageType==74&&chained)return(chained,drew,toHand,destroyed);
            if(f.MessageType==11&&step>2)return(chained,drew,toHand,destroyed);
        }
        return(chained,drew,toHand,destroyed);
    }
    [Test] public void HatchlingSearchMovesStarshineMonsterFromDeckToHand()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000003,0,2,0,8),errors);
        SummonFromHand(duel,90000003);var result=ResolveEffect(duel,90000003);
        Assert.That(result.Chained,Is.True);Assert.That(result.SentToHand,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShieldGuardianActivatesOnNormalSummon()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000004,0,2,0,8),errors);
        SummonFromHand(duel,90000004);var result=ResolveEffect(duel,90000004);
        Assert.That(result.Chained,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void TunerRaisesTargetLevelByOne()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000011,0,2,0,8),errors);
        SummonFromHand(duel,90000011);var result=ResolveEffect(duel,90000011);
        Assert.That(result.Chained,Is.True);Assert.That(QueryLevel(duel,0,0),Is.EqualTo(4));Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void FlippedGolemDestroysAnOpponentMonster()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000006,0,4,0,8);AddCard(d,90000007,1,4,0,1);},errors);
        var idle=FirstIdle(duel);int index=idle.Reposition.ToList().FindIndex(x=>x.Code==90000006);Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(2,(ushort)index));
        var result=ResolveEffect(duel,90000006);Assert.That(result.Chained,Is.True);Assert.That(result.Destroyed,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ApprenticeDrawsWhenTributed()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000010,0,4,0,1);AddCard(d,90000009,0,2,0,8);},errors);
        SummonFromHand(duel,90000009);var result=ResolveEffect(duel,90000010);
        Assert.That(result.Chained,Is.True);Assert.That(result.Drew,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShieldPreventsFirstEffectDestructionButNotSecond()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000004,0,2,0,8);AddCard(d,99000001,0,4,1,1);},errors);
        SummonFromHand(duel,90000004);Assert.That(ResolveEffect(duel,90000004).Chained,Is.True);
        var first=FirstIdle(duel);int index=first.Effects.ToList().FindIndex(x=>x.Card.Code==99000001);Assert.That(index,Is.GreaterThanOrEqualTo(0));
        duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));var prevented=ResolveEffect(duel,99000001);Assert.That(prevented.Chained,Is.True);Assert.That(prevented.Destroyed,Is.False);
        var second=FirstIdle(duel);index=second.Effects.ToList().FindIndex(x=>x.Card.Code==99000001);Assert.That(index,Is.GreaterThanOrEqualTo(0));
        duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));var destroyed=ResolveEffect(duel,99000001);Assert.That(destroyed.Destroyed,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void SynchroDragonNegatesOpponentSpell()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,99000002,0,2,0,8);AddCard(d,90000013,1,4,0,1);},errors);
        var idle=FirstIdle(duel);int index=idle.Effects.ToList().FindIndex(x=>x.Card.Code==99000002);Assert.That(index,Is.GreaterThanOrEqualTo(0));
        duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));bool offered=false,negated=false,drew=false,ended=false;
        for(int i=0;i<150&&!ended;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Native core rejected chain response");
            if(f.MessageType==18){var p=(PlacePrompt)OcgPromptDecoder.Decode(f);for(byte j=0;j<5;j++)if((p.UnavailableMask&(1u<<(8+j)))==0){duel.SetResponse(ResponseEncoder.Place(p.Player,8,j));break;}}
            if(f.MessageType==16){var p=(ChainPrompt)OcgPromptDecoder.Decode(f);int n=p.Options.ToList().FindIndex(x=>x.Code==90000013);if(n>=0){offered=true;duel.SetResponse(ResponseEncoder.Integer(n));}else duel.SetResponse(ResponseEncoder.Cancel());}
            if(f.MessageType==75)negated=true;if(f.MessageType==90)drew=true;if(f.MessageType==74)ended=true;
        }
        Assert.That(offered,Is.True);Assert.That(negated,Is.True);Assert.That(drew,Is.False);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void StarDragonDestroysOpponentBackRow()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000001,0,4,0,1);AddCard(d,99000002,1,8,0,1);AddCard(d,99000002,1,8,1,1);},errors);
        var idle=FirstIdle(duel);int index=idle.Effects.ToList().FindIndex(x=>x.Card.Code==90000001);Assert.That(index,Is.GreaterThanOrEqualTo(0));
        duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));var result=ResolveEffect(duel,90000001);
        Assert.That(result.Chained,Is.True);Assert.That(result.Destroyed,Is.True);
        Assert.That(FirstIdle(duel).Effects.Any(x=>x.Card.Code==90000001),Is.False,"Destroy effect must be once per turn");Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void SpecialSummonConditionsAreNotOfferedWithoutRequiredMonsters()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000001,0,2,0,8);AddCard(d,90000012,0,2,0,8);},errors);
        var idle=FirstIdle(duel);Assert.That(idle.SpecialSummon.Any(x=>x.Code==90000001||x.Code==90000012),Is.False);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShadowMagicianDealsEffectDamageAfterDestroyingMonster()
    {
        var errors=new List<string>();using var duel=Setup(d=>{AddCard(d,90000002,0,4,0,1);AddCard(d,90000007,1,4,0,1);},errors);
        var idle=FirstIdle(duel);Assert.That(idle.ToBattle,Is.True);duel.SetResponse(ResponseEncoder.Command(6));bool battleDamage=false,effectDamage=false;
        for(int i=0;i<180&&!effectDamage;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Invalid battle response");
            if(f.MessageType==10){var p=(BattleCommandPrompt)OcgPromptDecoder.Decode(f);int index=p.Attackers.ToList().FindIndex(x=>x.Card.Code==90000002);Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(1,(ushort)index));}
            if(f.MessageType==15)duel.SetResponse(ResponseEncoder.SelectCards(0));
            if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
            if(f.MessageType==12||f.MessageType==13)duel.SetResponse(ResponseEncoder.YesNo(true));
            if(f.MessageType==91){var e=(DamageEvent)OcgEventDecoder.Decode(f);if(e.Amount==600)battleDamage=true;if(e.Amount==500)effectDamage=true;}
        }
        Assert.That(battleDamage,Is.True);Assert.That(effectDamage,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test] public void ShadowMagicianDiscardsAndSpecialSummonsFromGrave()
    {
        var errors=new List<string>();using var duel=Setup(d=>AddCard(d,90000002,0,16,0,1),errors);
        var idle=FirstIdle(duel);int index=idle.Effects.ToList().FindIndex(x=>x.Card.Code==90000002 && x.Card.Location==16);Assert.That(index,Is.GreaterThanOrEqualTo(0));duel.SetResponse(ResponseEncoder.Command(5,(ushort)index));
        bool discarded=false,summoned=false;
        for(int i=0;i<150&&!summoned;i++)foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1)Assert.Fail("Native core rejected effect response");
            if(f.MessageType==15)duel.SetResponse(ResponseEncoder.SelectCards(0));
            if(f.MessageType==16)duel.SetResponse(ResponseEncoder.Cancel());
            if(f.MessageType==18){var p=(PlacePrompt)OcgPromptDecoder.Decode(f);for(byte j=0;j<5;j++)if((p.UnavailableMask&(1u<<j))==0){duel.SetResponse(ResponseEncoder.Place(p.Player,4,j));break;}}
            if(f.MessageType==19)duel.SetResponse(ResponseEncoder.Integer(1));
            if(f.MessageType==50){var e=(MoveEvent)OcgEventDecoder.Decode(f);if(e.Previous.Location==2&&e.Current.Location==16)discarded=true;}
            if(f.MessageType==62){var e=(CardLocationEvent)OcgEventDecoder.Decode(f);if(e.Code==90000002)summoned=true;}
        }
        Assert.That(discarded,Is.True);Assert.That(summoned,Is.True);Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
}
