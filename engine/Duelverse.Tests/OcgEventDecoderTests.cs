using System;
using System.IO;
using Duelverse.Protocol;
using NUnit.Framework;
namespace Duelverse.Tests;
public class OcgEventDecoderTests
{
    private static byte[] Bytes(Action<BinaryWriter> write)
    { using var m=new MemoryStream(); using(var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true)) write(w); return m.ToArray(); }
    private static void Loc(BinaryWriter w) { w.Write((byte)1);w.Write((byte)4);w.Write(0x12345678u);w.Write(0x90abcdefu); }
    private static DuelEvent Read(byte type,Action<BinaryWriter> write) => OcgEventDecoder.Decode(new RawOcgFrame(type,Bytes(write)));
    [Test] public void HintKeepsFull64BitValue() {var e=(HintEvent)Read(2,w=>{w.Write((byte)3);w.Write((byte)1);w.Write(0x1122334455667788ul);});Assert.That((e.HintType,e.Player,e.Value),Is.EqualTo(((byte)3,(byte)1,0x1122334455667788ul)));}
    [TestCase((byte)30)] [TestCase((byte)31)] public void ConfirmCardsUseTenByteEntries(byte type) {var e=(ConfirmCardsEvent)Read(type,w=>{w.Write((byte)1);w.Write(1u);w.Write(99u);w.Write((byte)0);w.Write((byte)2);w.Write(0x12345678u);});Assert.That((e.Player,e.Cards[0].Code,e.Cards[0].Sequence),Is.EqualTo(((byte)1,99u,0x12345678u)));Assert.Throws<InvalidDataException>(()=>Read(type,w=>{w.Write((byte)0);w.Write(uint.MaxValue);}));}
    [TestCase((byte)33)] [TestCase((byte)39)] public void ShuffleCardsUse32BitCount(byte type) {var e=(ShuffleCardsEvent)Read(type,w=>{w.Write((byte)1);w.Write(2u);w.Write(99u);w.Write(101u);});Assert.That(e.Codes,Is.EqualTo(new uint[]{99,101}));Assert.Throws<InvalidDataException>(()=>Read(type,w=>{w.Write((byte)0);w.Write(uint.MaxValue);}));}
    [Test] public void ShuffleDeck() {var e=(ShuffleDeckEvent)Read(32,w=>w.Write((byte)1));Assert.That(e.Player,Is.EqualTo(1));}
    [Test] public void CardHintUses64BitValue() {var e=(CardHintEvent)Read(160,w=>{Loc(w);w.Write((byte)3);w.Write(0x1122334455667788ul);});Assert.That((e.Location.Sequence,e.HintType,e.Value),Is.EqualTo((0x12345678u,(byte)3,0x1122334455667788ul)));}
    [Test] public void Start() { var e=(StartEvent)Read(4,w=>{w.Write((byte)1);w.Write(8000u);w.Write(7000u);w.Write((ushort)40);w.Write((ushort)15);w.Write((ushort)39);w.Write((ushort)14);}); Assert.That((e.PlayerType,e.Life0,e.Life1,e.Deck0,e.Extra0,e.Deck1,e.Extra1),Is.EqualTo(((byte)1,8000u,7000u,(ushort)40,(ushort)15,(ushort)39,(ushort)14))); }
    [Test] public void Win() {var e=(WinEvent)Read(5,w=>{w.Write((byte)1);w.Write((byte)2);});Assert.That((e.Player,e.Reason),Is.EqualTo(((byte)1,(byte)2)));}
    [Test] public void NewTurn() {var e=(TurnEvent)Read(40,w=>w.Write((byte)1));Assert.That(e.Player,Is.EqualTo(1));}
    [Test] public void NewPhase() {var e=(PhaseEvent)Read(41,w=>w.Write((ushort)0x200));Assert.That(e.Phase,Is.EqualTo(0x200));}
    [Test] public void Draw() {var e=(DrawEvent)Read(90,w=>{w.Write((byte)1);w.Write(2u);w.Write(100u);w.Write(8u);w.Write(200u);w.Write(1u);});Assert.That(e.Cards.Count,Is.EqualTo(2));Assert.That((e.Player,e.Cards[1].Code,e.Cards[1].Position),Is.EqualTo(((byte)1,200u,1u)));}
    [Test] public void Move() {var e=(MoveEvent)Read(50,w=>{w.Write(987u);Loc(w);Loc(w);w.Write(0x11223344u);});Assert.That((e.Code,e.Previous.Sequence,e.Current.Position,e.Reason),Is.EqualTo((987u,0x12345678u,0x90abcdefu,0x11223344u)));}
    [Test] public void PositionChange() {var e=(PositionChangeEvent)Read(53,w=>{w.Write(123u);w.Write((byte)1);w.Write((byte)4);w.Write((byte)2);w.Write((byte)8);w.Write((byte)1);});Assert.That((e.Code,e.Controller,e.Location,e.Sequence,e.Previous,e.Current),Is.EqualTo((123u,(byte)1,(byte)4,(byte)2,(byte)8,(byte)1)));}
    [TestCase((byte)54)] [TestCase((byte)60)] [TestCase((byte)62)] public void CardLocation(byte type) {var e=(CardLocationEvent)Read(type,w=>{w.Write(55u);Loc(w);});Assert.That((e.MessageType,e.Code,e.Location.Sequence),Is.EqualTo((type,55u,0x12345678u)));}
    [Test] public void Chaining() {var e=(ChainingEvent)Read(70,w=>{w.Write(42u);Loc(w);w.Write((byte)0);w.Write((byte)8);w.Write(0x11223344u);w.Write(0x1122334455667788ul);w.Write(257u);});Assert.That((e.Code,e.TriggerLocation,e.TriggerSequence,e.Description,e.ChainCount),Is.EqualTo((42u,(byte)8,0x11223344u,0x1122334455667788ul,257u)));}
    [Test] public void ChainSolving() {var e=(ChainSolvingEvent)Read(72,w=>w.Write((byte)3));Assert.That(e.ChainCount,Is.EqualTo(3));}
    [TestCase((byte)71)] [TestCase((byte)73)] [TestCase((byte)75)] [TestCase((byte)76)] public void ChainStates(byte type) {var e=(ChainStateEvent)Read(type,w=>w.Write((byte)3));Assert.That((e.MessageType,e.ChainCount),Is.EqualTo((type,(byte)3)));}
    [TestCase((byte)92)] [TestCase((byte)94)] [TestCase((byte)100)] public void LifeUpdates(byte type) {var e=(LifeChangeEvent)Read(type,w=>{w.Write((byte)1);w.Write(1234u);});Assert.That((e.Player,e.Amount),Is.EqualTo(((byte)1,1234u)));}
    [TestCase((byte)93)] [TestCase((byte)96)] [TestCase((byte)97)] public void PairedLocations(byte type) {var e=(LocationPairEvent)Read(type,w=>{Loc(w);Loc(w);});Assert.That(e.Target.Sequence,Is.EqualTo(0x12345678u));}
    [Test] public void TargetLocationsAreLengthChecked() {var e=(TargetLocationsEvent)Read(83,w=>{w.Write(1u);Loc(w);});Assert.That(e.Locations[0].Position,Is.EqualTo(0x90abcdefu));Assert.Throws<InvalidDataException>(()=>Read(83,w=>w.Write(uint.MaxValue)));}
    [Test] public void BattleHasTwoCompleteCardRecords() {var e=(BattleEvent)Read(111,w=>{Loc(w);w.Write(-1);w.Write(1000);w.Write((byte)0);Loc(w);w.Write(2300);w.Write(1200);w.Write((byte)1);});Assert.That((e.Attacker.Attack,e.Target.Defense,e.Target.Destroyed),Is.EqualTo((-1,1200,true)));}
    [TestCase((byte)61)] [TestCase((byte)63)] [TestCase((byte)65)] [TestCase((byte)74)] [TestCase((byte)112)] [TestCase((byte)113)] [TestCase((byte)114)] public void EmptyEvents(byte type) {var e=(EmptyEvent)Read(type,_=>{});Assert.That(e.MessageType,Is.EqualTo(type));}
    [Test] public void Attack() {var e=(AttackEvent)Read(110,w=>{Loc(w);Loc(w);});Assert.That((e.Attacker.Sequence,e.Target.Position),Is.EqualTo((0x12345678u,0x90abcdefu)));}
    [Test] public void Damage() {var e=(DamageEvent)Read(91,w=>{w.Write((byte)1);w.Write(1800u);});Assert.That((e.Player,e.Amount),Is.EqualTo(((byte)1,1800u)));}
    [Test] public void DrawRejectsImpossibleCount() {Assert.Throws<InvalidDataException>(()=>Read(90,w=>{w.Write((byte)0);w.Write(uint.MaxValue);}));}
    [Test] public void RejectsUnexpectedTrailingBytes() {Assert.Throws<InvalidDataException>(()=>Read(40,w=>{w.Write((byte)1);w.Write((byte)2);}));}
}
