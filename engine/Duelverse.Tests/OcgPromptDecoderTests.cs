using System;
using System.IO;
using Duelverse.Protocol;
using NUnit.Framework;
namespace Duelverse.Tests;
public class OcgPromptDecoderTests
{
    static byte[] Bytes(Action<BinaryWriter> f){using var s=new MemoryStream();using(var w=new BinaryWriter(s,System.Text.Encoding.UTF8,true))f(w);return s.ToArray();}
    static DuelPrompt Read(byte type,Action<BinaryWriter> f)=>OcgPromptDecoder.Decode(new RawOcgFrame(type,Bytes(f)));
    static void Card(BinaryWriter w,uint code=0x11223344){w.Write(code);w.Write((byte)1);w.Write((byte)4);w.Write(0x12345678u);}
    static void ShortCard(BinaryWriter w){w.Write(0x55667788u);w.Write((byte)1);w.Write((byte)4);w.Write((byte)7);}
    static void Loc(BinaryWriter w){w.Write((byte)1);w.Write((byte)4);w.Write(0x12345678u);w.Write(0x87654321u);}
    [Test] public void BattleAttackList_SequenceAndDirectAttackAreSingleBytes()
    {
        var p=(BattleCommandPrompt)Read(10,w=>{w.Write((byte)0);w.Write(1u);Card(w);w.Write(0x1122334455667788ul);w.Write((byte)9);w.Write(2u);ShortCard(w);w.Write((byte)1);ShortCard(w);w.Write((byte)0);w.Write((byte)1);w.Write((byte)0);});
        Assert.That((p.Effects[0].Card.Sequence,p.Effects[0].Description,p.Effects[0].Mode),Is.EqualTo((0x12345678u,0x1122334455667788ul,(byte)9)));
        Assert.That((p.Attackers[0].Card.Sequence,p.Attackers[0].DirectAttackable,p.Attackers[1].Card.Code,p.Attackers[1].DirectAttackable,p.ToMain2,p.ToEnd),Is.EqualTo((7u,true,0x55667788u,false,true,false)));
    }
    [Test] public void IdleUsesShortRepositionSequenceOnly()
    {
        var p=(IdleCommandPrompt)Read(11,w=>{w.Write((byte)0);w.Write(1u);Card(w);w.Write(0u);w.Write(1u);ShortCard(w);w.Write(1u);Card(w,99);w.Write(0u);w.Write(0u);w.Write((byte)1);w.Write((byte)0);w.Write((byte)1);});
        Assert.That((p.Summon[0].Sequence,p.Reposition[0].Sequence,p.MonsterSet[0].Code,p.ToBattle,p.CanShuffle),Is.EqualTo((0x12345678u,7u,99u,true,true)));
    }
    [Test] public void EffectYesNo(){var p=(EffectYesNoPrompt)Read(12,w=>{w.Write((byte)1);w.Write(123u);Loc(w);w.Write(0x123456789abcdef0ul);});Assert.That((p.Player,p.Code,p.Location.Position,p.Description),Is.EqualTo(((byte)1,123u,0x87654321u,0x123456789abcdef0ul)));}
    [Test] public void YesNo(){var p=(YesNoPrompt)Read(13,w=>{w.Write((byte)1);w.Write(0x123456789abcdef0ul);});Assert.That(p.Description,Is.EqualTo(0x123456789abcdef0ul));}
    [Test] public void CardSelection(){var p=(CardSelectionPrompt)Read(15,w=>{w.Write((byte)1);w.Write((byte)1);w.Write(1u);w.Write(2u);w.Write(1u);w.Write(99u);Loc(w);});Assert.That((p.Cancelable,p.Min,p.Max,p.Cards[0].Location.Sequence),Is.EqualTo((true,1u,2u,0x12345678u)));}
    [Test] public void Chain(){var p=(ChainPrompt)Read(16,w=>{w.Write((byte)0);w.Write((byte)2);w.Write((byte)1);w.Write(3u);w.Write(4u);w.Write(1u);w.Write(99u);Loc(w);w.Write(0x123456789abcdef0ul);w.Write((byte)5);});Assert.That((p.SpecialCount,p.Forced,p.Timing,p.OpponentTiming,p.Options[0].Description,p.Options[0].Mode),Is.EqualTo(((byte)2,true,3u,4u,0x123456789abcdef0ul,(byte)5)));}
    [Test] public void Place(){var p=(PlacePrompt)Read(18,w=>{w.Write((byte)1);w.Write((byte)1);w.Write(0xabcdef01u);});Assert.That((p.Player,p.Count,p.UnavailableMask),Is.EqualTo(((byte)1,(byte)1,0xabcdef01u)));}
    [Test] public void Position(){var p=(PositionPrompt)Read(19,w=>{w.Write((byte)1);w.Write(42u);w.Write((byte)5);});Assert.That((p.Code,p.Positions),Is.EqualTo((42u,(byte)5)));}
    [Test] public void Tribute(){var p=(TributePrompt)Read(20,w=>{w.Write((byte)0);w.Write((byte)0);w.Write(2u);w.Write(3u);w.Write(1u);Card(w);w.Write((byte)2);});Assert.That((p.Cards[0].Card.Sequence,p.Cards[0].ReleaseValue),Is.EqualTo((0x12345678u,(byte)2)));}
    [Test] public void Retry(){Assert.That(Read(1,_=>{}),Is.InstanceOf<RetryPrompt>());}
    [Test] public void RejectsExcessiveListCount(){Assert.Throws<InvalidDataException>(()=>Read(10,w=>{w.Write((byte)0);w.Write(uint.MaxValue);}));}
    [Test] public void MultiplePlaces(){Assert.That(ResponseEncoder.Places(new PlaceSelection(0,4,2),new PlaceSelection(1,8,7)),Is.EqualTo(new byte[]{0,4,2,1,8,7}));Assert.Throws<ArgumentException>(()=>ResponseEncoder.Places(new PlaceSelection(0,4,2),new PlaceSelection(0,4,2)));}
    [Test] public void EncodesResponses(){Assert.That(ResponseEncoder.Command(1,2),Is.EqualTo(new byte[]{1,0,2,0}));Assert.That(ResponseEncoder.Cancel(),Is.EqualTo(new byte[]{255,255,255,255}));Assert.That(ResponseEncoder.YesNo(true),Is.EqualTo(new byte[]{1,0,0,0}));Assert.That(ResponseEncoder.Place(1,4,3),Is.EqualTo(new byte[]{1,4,3}));Assert.That(ResponseEncoder.SelectCards(2,7),Is.EqualTo(new byte[]{0,0,0,0,2,0,0,0,2,0,0,0,7,0,0,0}));}
    [Test] public void OptionUsesByteCountAnd64BitDescriptions()
    {var p=(OptionPrompt)Read(14,w=>{w.Write((byte)1);w.Write((byte)2);w.Write(11ul);w.Write(0x123456789abcdef0ul);});Assert.That(p.Options,Is.EqualTo(new ulong[]{11,0x123456789abcdef0}));}
    [Test] public void SelectUnselectPreservesBothLists()
    {var p=(SelectUnselectPrompt)Read(26,w=>{w.Write((byte)1);w.Write((byte)1);w.Write((byte)0);w.Write(1u);w.Write(2u);w.Write(1u);w.Write(111u);Loc(w);w.Write(1u);w.Write(222u);Loc(w);});Assert.That((p.Finishable,p.Selectable[0].Code,p.Selected[0].Code),Is.EqualTo((true,111u,222u)));Assert.That(ResponseEncoder.SelectUnselect(4),Is.EqualTo(new byte[]{1,0,0,0,4,0,0,0}));}
    [Test] public void SelectSumPreservesRequiredAndOptionalValues()
    {var p=(SumSelectionPrompt)Read(23,w=>{w.Write((byte)0);w.Write((byte)1);w.Write(8u);w.Write(1u);w.Write(2u);w.Write(1u);w.Write(11u);Loc(w);w.Write(3u);w.Write(1u);w.Write(22u);Loc(w);w.Write(5u);});Assert.That((p.Target,p.Required[0].Value,p.Choices[0].Value),Is.EqualTo((8u,3u,5u)));}
}
