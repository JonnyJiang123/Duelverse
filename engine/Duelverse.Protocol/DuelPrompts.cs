using System.Collections.Generic;
namespace Duelverse.Protocol
{
    public abstract class DuelPrompt { public byte MessageType { get; } protected DuelPrompt(byte type) { MessageType=type; } }
    public sealed class RetryPrompt : DuelPrompt { public RetryPrompt():base(1){} }
    public readonly struct PromptCard
    {
        public uint Code { get; } public byte Controller { get; } public byte Location { get; } public uint Sequence { get; }
        public PromptCard(uint code,byte controller,byte location,uint sequence){Code=code;Controller=controller;Location=location;Sequence=sequence;}
    }
    public readonly struct EffectOption
    {
        public PromptCard Card { get; } public ulong Description { get; } public byte Mode { get; }
        public EffectOption(PromptCard card,ulong description,byte mode){Card=card;Description=description;Mode=mode;}
    }
    public readonly struct AttackOption
    {
        public PromptCard Card { get; } public bool DirectAttackable { get; }
        public AttackOption(PromptCard card,bool direct){Card=card;DirectAttackable=direct;}
    }
    public sealed class IdleCommandPrompt : DuelPrompt
    {
        public byte Player { get; } public IReadOnlyList<PromptCard> Summon { get; } public IReadOnlyList<PromptCard> SpecialSummon { get; } public IReadOnlyList<PromptCard> Reposition { get; } public IReadOnlyList<PromptCard> MonsterSet { get; } public IReadOnlyList<PromptCard> SpellSet { get; } public IReadOnlyList<EffectOption> Effects { get; }
        public bool ToBattle { get; } public bool ToEnd { get; } public bool CanShuffle { get; }
        public IdleCommandPrompt(byte player,IReadOnlyList<PromptCard> summon,IReadOnlyList<PromptCard> special,IReadOnlyList<PromptCard> reposition,IReadOnlyList<PromptCard> monsterSet,IReadOnlyList<PromptCard> spellSet,IReadOnlyList<EffectOption> effects,bool battle,bool end,bool shuffle):base(11)
        {Player=player;Summon=summon;SpecialSummon=special;Reposition=reposition;MonsterSet=monsterSet;SpellSet=spellSet;Effects=effects;ToBattle=battle;ToEnd=end;CanShuffle=shuffle;}
    }
    public sealed class BattleCommandPrompt : DuelPrompt
    {
        public byte Player { get; } public IReadOnlyList<EffectOption> Effects { get; } public IReadOnlyList<AttackOption> Attackers { get; } public bool ToMain2 { get; } public bool ToEnd { get; }
        public BattleCommandPrompt(byte player,IReadOnlyList<EffectOption> effects,IReadOnlyList<AttackOption> attackers,bool main2,bool end):base(10){Player=player;Effects=effects;Attackers=attackers;ToMain2=main2;ToEnd=end;}
    }
    public sealed class EffectYesNoPrompt : DuelPrompt
    { public byte Player{get;} public uint Code{get;} public LocInfoDto Location{get;} public ulong Description{get;} public EffectYesNoPrompt(byte player,uint code,LocInfoDto location,ulong description):base(12){Player=player;Code=code;Location=location;Description=description;} }
    public sealed class YesNoPrompt : DuelPrompt
    { public byte Player{get;} public ulong Description{get;} public YesNoPrompt(byte player,ulong description):base(13){Player=player;Description=description;} }
    public readonly struct CardSelectionOption
    { public uint Code{get;} public LocInfoDto Location{get;} public CardSelectionOption(uint code,LocInfoDto location){Code=code;Location=location;} }
    public sealed class CardSelectionPrompt : DuelPrompt
    { public byte Player{get;} public bool Cancelable{get;} public uint Min{get;} public uint Max{get;} public IReadOnlyList<CardSelectionOption> Cards{get;}
      public CardSelectionPrompt(byte player,bool cancelable,uint min,uint max,IReadOnlyList<CardSelectionOption> cards):base(15){Player=player;Cancelable=cancelable;Min=min;Max=max;Cards=cards;} }
    public readonly struct ChainOption
    { public uint Code{get;} public LocInfoDto Location{get;} public ulong Description{get;} public byte Mode{get;}
      public ChainOption(uint code,LocInfoDto location,ulong description,byte mode){Code=code;Location=location;Description=description;Mode=mode;} }
    public sealed class ChainPrompt : DuelPrompt
    { public byte Player{get;} public byte SpecialCount{get;} public bool Forced{get;} public uint Timing{get;} public uint OpponentTiming{get;} public IReadOnlyList<ChainOption> Options{get;}
      public ChainPrompt(byte player,byte special,bool forced,uint timing,uint other,IReadOnlyList<ChainOption> options):base(16){Player=player;SpecialCount=special;Forced=forced;Timing=timing;OpponentTiming=other;Options=options;} }
    public sealed class PlacePrompt : DuelPrompt
    { public byte Player{get;} public byte Count{get;} public uint UnavailableMask{get;} public PlacePrompt(byte player,byte count,uint mask):base(18){Player=player;Count=count;UnavailableMask=mask;} }
    public sealed class PositionPrompt : DuelPrompt
    { public byte Player{get;} public uint Code{get;} public byte Positions{get;} public PositionPrompt(byte player,uint code,byte positions):base(19){Player=player;Code=code;Positions=positions;} }
    public readonly struct TributeOption
    { public PromptCard Card{get;} public byte ReleaseValue{get;} public TributeOption(PromptCard card,byte value){Card=card;ReleaseValue=value;} }
    public sealed class TributePrompt : DuelPrompt
    { public byte Player{get;} public bool Cancelable{get;} public uint Min{get;} public uint Max{get;} public IReadOnlyList<TributeOption> Cards{get;}
      public TributePrompt(byte player,bool cancelable,uint min,uint max,IReadOnlyList<TributeOption> cards):base(20){Player=player;Cancelable=cancelable;Min=min;Max=max;Cards=cards;} }
    public sealed class OptionPrompt : DuelPrompt
    { public byte Player { get; } public IReadOnlyList<ulong> Options { get; }
      public OptionPrompt(byte player,IReadOnlyList<ulong> options):base(14){Player=player;Options=options;} }
    public sealed class SelectUnselectPrompt : DuelPrompt
    { public byte Player { get; } public bool Finishable { get; } public bool Cancelable { get; } public uint Min { get; } public uint Max { get; }
      public IReadOnlyList<CardSelectionOption> Selectable { get; } public IReadOnlyList<CardSelectionOption> Selected { get; }
      public SelectUnselectPrompt(byte p,bool finish,bool cancel,uint min,uint max,IReadOnlyList<CardSelectionOption> selectable,IReadOnlyList<CardSelectionOption> selected):base(26)
      {Player=p;Finishable=finish;Cancelable=cancel;Min=min;Max=max;Selectable=selectable;Selected=selected;} }
    public readonly struct SumSelectionOption
    { public uint Code { get; } public LocInfoDto Location { get; } public uint Value { get; }
      public SumSelectionOption(uint code,LocInfoDto location,uint value){Code=code;Location=location;Value=value;} }
    public sealed class SumSelectionPrompt : DuelPrompt
    { public byte Player { get; } public byte Mode { get; } public uint Target { get; } public uint Min { get; } public uint Max { get; }
      public IReadOnlyList<SumSelectionOption> Required { get; } public IReadOnlyList<SumSelectionOption> Choices { get; }
      public SumSelectionPrompt(byte p,byte mode,uint target,uint min,uint max,IReadOnlyList<SumSelectionOption> required,IReadOnlyList<SumSelectionOption> choices):base(23)
      {Player=p;Mode=mode;Target=target;Min=min;Max=max;Required=required;Choices=choices;} }
    // The frame was safely skipped; callers must not guess a response to an unsupported prompt.
    public sealed class UnsupportedPrompt : DuelPrompt
    { public UnsupportedPrompt(byte messageType):base(messageType){} }
}
