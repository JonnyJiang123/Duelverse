using System.Collections.Generic;

namespace Duelverse.Protocol
{
    public abstract class DuelEvent { public byte MessageType { get; } protected DuelEvent(byte type) { MessageType = type; } }
    public sealed class HintEvent : DuelEvent
    {
        public byte HintType { get; } public byte Player { get; } public ulong Value { get; }
        public HintEvent(byte hintType, byte player, ulong value) : base(2) { HintType=hintType; Player=player; Value=value; }
    }
    public sealed class ConfirmCardsEvent : DuelEvent
    { public byte Player { get; } public IReadOnlyList<PromptCard> Cards { get; }
      public ConfirmCardsEvent(byte type,byte player,IReadOnlyList<PromptCard> cards):base(type) { Player=player;Cards=cards; } }
    public sealed class ShuffleCardsEvent : DuelEvent
    { public byte Player { get; } public IReadOnlyList<uint> Codes { get; }
      public ShuffleCardsEvent(byte type,byte player,IReadOnlyList<uint> codes):base(type) { Player=player;Codes=codes; } }
    public sealed class ShuffleDeckEvent : DuelEvent
    { public byte Player { get; } public ShuffleDeckEvent(byte player):base(32) { Player=player; } }
    public sealed class CardHintEvent : DuelEvent
    { public LocInfoDto Location { get; } public byte HintType { get; } public ulong Value { get; }
      public CardHintEvent(LocInfoDto location,byte type,ulong value):base(160) { Location=location;HintType=type;Value=value; } }
    public sealed class StartEvent : DuelEvent
    {
        public byte PlayerType { get; } public uint Life0 { get; } public uint Life1 { get; }
        public ushort Deck0 { get; } public ushort Extra0 { get; } public ushort Deck1 { get; } public ushort Extra1 { get; }
        public StartEvent(byte player, uint life0, uint life1, ushort deck0, ushort extra0, ushort deck1, ushort extra1) : base(4)
        { PlayerType=player; Life0=life0; Life1=life1; Deck0=deck0; Extra0=extra0; Deck1=deck1; Extra1=extra1; }
    }
    public sealed class WinEvent : DuelEvent
    { public byte Player { get; } public byte Reason { get; } public WinEvent(byte player, byte reason) : base(5) { Player=player; Reason=reason; } }
    public sealed class TurnEvent : DuelEvent
    { public byte Player { get; } public TurnEvent(byte player) : base(40) { Player=player; } }
    public sealed class PhaseEvent : DuelEvent
    { public ushort Phase { get; } public PhaseEvent(ushort phase) : base(41) { Phase=phase; } }
    public readonly struct DrawnCard
    { public uint Code { get; } public uint Position { get; } public DrawnCard(uint code,uint position) { Code=code; Position=position; } }
    public sealed class DrawEvent : DuelEvent
    { public byte Player { get; } public IReadOnlyList<DrawnCard> Cards { get; } public DrawEvent(byte player,IReadOnlyList<DrawnCard> cards) : base(90) { Player=player; Cards=cards; } }
    public sealed class MoveEvent : DuelEvent
    { public uint Code { get; } public LocInfoDto Previous { get; } public LocInfoDto Current { get; } public uint Reason { get; }
      public MoveEvent(uint code,LocInfoDto previous,LocInfoDto current,uint reason) : base(50) { Code=code;Previous=previous;Current=current;Reason=reason; } }
    public sealed class PositionChangeEvent : DuelEvent
    { public uint Code { get; } public byte Controller { get; } public byte Location { get; } public byte Sequence { get; } public byte Previous { get; } public byte Current { get; }
      public PositionChangeEvent(uint code,byte controller,byte location,byte sequence,byte previous,byte current):base(53) { Code=code;Controller=controller;Location=location;Sequence=sequence;Previous=previous;Current=current; } }
    public sealed class CardLocationEvent : DuelEvent
    { public uint Code { get; } public LocInfoDto Location { get; }
      public CardLocationEvent(byte type,uint code,LocInfoDto location):base(type) { Code=code;Location=location; } }
    public sealed class ChainingEvent : DuelEvent
    { public uint Code { get; } public LocInfoDto Location { get; } public byte TriggerController { get; } public byte TriggerLocation { get; }
      public uint TriggerSequence { get; } public ulong Description { get; } public uint ChainCount { get; }
      public ChainingEvent(uint code,LocInfoDto location,byte controller,byte triggerLocation,uint sequence,ulong description,uint chainCount):base(70)
      { Code=code;Location=location;TriggerController=controller;TriggerLocation=triggerLocation;TriggerSequence=sequence;Description=description;ChainCount=chainCount; } }
    public sealed class ChainSolvingEvent : DuelEvent
    { public byte ChainCount { get; } public ChainSolvingEvent(byte count):base(72) { ChainCount=count; } }
    public sealed class ChainStateEvent : DuelEvent
    { public byte ChainCount { get; } public ChainStateEvent(byte type,byte count):base(type) { ChainCount=count; } }
    public sealed class LifeChangeEvent : DuelEvent
    { public byte Player { get; } public uint Amount { get; } public LifeChangeEvent(byte type,byte player,uint amount):base(type) { Player=player;Amount=amount; } }
    public sealed class LocationPairEvent : DuelEvent
    { public LocInfoDto Source { get; } public LocInfoDto Target { get; } public LocationPairEvent(byte type,LocInfoDto source,LocInfoDto target):base(type) { Source=source;Target=target; } }
    public sealed class TargetLocationsEvent : DuelEvent
    { public IReadOnlyList<LocInfoDto> Locations { get; } public TargetLocationsEvent(byte type,IReadOnlyList<LocInfoDto> locations):base(type) { Locations=locations; } }
    public readonly struct BattleCard
    { public LocInfoDto Location { get; } public int Attack { get; } public int Defense { get; } public bool Destroyed { get; }
      public BattleCard(LocInfoDto location,int attack,int defense,bool destroyed) { Location=location;Attack=attack;Defense=defense;Destroyed=destroyed; } }
    public sealed class BattleEvent : DuelEvent
    { public BattleCard Attacker { get; } public BattleCard Target { get; } public BattleEvent(BattleCard attacker,BattleCard target):base(111) { Attacker=attacker;Target=target; } }
    public sealed class EmptyEvent : DuelEvent { public EmptyEvent(byte type):base(type) {} }
    public sealed class AttackEvent : DuelEvent
    { public LocInfoDto Attacker { get; } public LocInfoDto Target { get; } public AttackEvent(LocInfoDto attacker,LocInfoDto target):base(110) { Attacker=attacker;Target=target; } }
    public sealed class DamageEvent : DuelEvent
    { public byte Player { get; } public uint Amount { get; } public DamageEvent(byte player,uint amount):base(91) { Player=player;Amount=amount; } }
}
