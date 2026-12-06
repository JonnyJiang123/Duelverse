using System;
using System.Collections.Generic;
using System.IO;
namespace Duelverse.Protocol
{
    public static class OcgPromptDecoder
    {
        public static bool IsKnown(byte type) => type switch {1 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 18 or 19 or 20 or 23 or 26 => true,_=>false};
        public static DuelPrompt Decode(RawOcgFrame frame)
        {
            if(!IsKnown(frame.MessageType))throw new ArgumentException("Unsupported prompt type.",nameof(frame));
            using var stream=new MemoryStream(frame.Payload,false);using var r=new BinaryReader(stream);
            DuelPrompt result=frame.MessageType switch
            {
                1=>new RetryPrompt(), 10=>Battle(r), 11=>Idle(r),
                12=>new EffectYesNoPrompt(r.ReadByte(),r.ReadUInt32(),OcgBinaryReader.ReadLocInfo(r),r.ReadUInt64()),
                13=>new YesNoPrompt(r.ReadByte(),r.ReadUInt64()), 14=>Options(r), 15=>Cards(r), 16=>Chain(r),
                18=>new PlacePrompt(r.ReadByte(),r.ReadByte(),r.ReadUInt32()),
                19=>new PositionPrompt(r.ReadByte(),r.ReadUInt32(),r.ReadByte()), 20=>Tribute(r), 23=>Sum(r), 26=>SelectUnselect(r),
                _=>throw new InvalidOperationException()
            };
            if(stream.Position!=stream.Length)throw new InvalidDataException($"Unexpected trailing prompt data: {frame.MessageType}.");
            return result;
        }
        private static OptionPrompt Options(BinaryReader r)
        { byte p=r.ReadByte(),count=r.ReadByte();var options=new ulong[count];for(int i=0;i<count;i++)options[i]=r.ReadUInt64();return new OptionPrompt(p,Array.AsReadOnly(options)); }
        private static IReadOnlyList<CardSelectionOption> SelectionList(BinaryReader r)=>List(r,14,x=>new CardSelectionOption(x.ReadUInt32(),OcgBinaryReader.ReadLocInfo(x)));
        private static SelectUnselectPrompt SelectUnselect(BinaryReader r)
        { byte p=r.ReadByte();bool finish=Flag(r),cancel=Flag(r);uint min=r.ReadUInt32(),max=r.ReadUInt32();return new SelectUnselectPrompt(p,finish,cancel,min,max,SelectionList(r),SelectionList(r)); }
        private static IReadOnlyList<SumSelectionOption> SumList(BinaryReader r)=>List(r,18,x=>new SumSelectionOption(x.ReadUInt32(),OcgBinaryReader.ReadLocInfo(x),x.ReadUInt32()));
        private static SumSelectionPrompt Sum(BinaryReader r)
        { byte p=r.ReadByte(),mode=r.ReadByte();uint target=r.ReadUInt32(),min=r.ReadUInt32(),max=r.ReadUInt32();return new SumSelectionPrompt(p,mode,target,min,max,SumList(r),SumList(r)); }
        private static bool Flag(BinaryReader r)=>r.ReadByte()!=0;
        private static PromptCard Card(BinaryReader r,bool shortSequence=false)
        { uint code=r.ReadUInt32();byte controller=r.ReadByte(),location=r.ReadByte();uint sequence=shortSequence?r.ReadByte():r.ReadUInt32();return new PromptCard(code,controller,location,sequence); }
        private static IReadOnlyList<T> List<T>(BinaryReader r,int size,Func<BinaryReader,T> read)
        {
            uint count=r.ReadUInt32();if(count>(r.BaseStream.Length-r.BaseStream.Position)/size)throw new InvalidDataException("Prompt list exceeds payload.");
            var values=new T[(int)count];for(int i=0;i<values.Length;i++)values[i]=read(r);return Array.AsReadOnly(values);
        }
        private static IReadOnlyList<PromptCard> CardList(BinaryReader r,bool shortSequence=false)=>List(r,shortSequence?7:10,x=>Card(x,shortSequence));
        private static IReadOnlyList<EffectOption> Effects(BinaryReader r)=>List(r,19,x=>new EffectOption(Card(x),x.ReadUInt64(),x.ReadByte()));
        private static IdleCommandPrompt Idle(BinaryReader r)
        {
            byte p=r.ReadByte();var summon=CardList(r);var special=CardList(r);var position=CardList(r,true);var monsters=CardList(r);var spells=CardList(r);var effects=Effects(r);
            return new IdleCommandPrompt(p,summon,special,position,monsters,spells,effects,Flag(r),Flag(r),Flag(r));
        }
        private static BattleCommandPrompt Battle(BinaryReader r)
        {
            byte p=r.ReadByte();var effects=Effects(r);var attackers=List(r,8,x=>new AttackOption(Card(x,true),Flag(x)));
            return new BattleCommandPrompt(p,effects,attackers,Flag(r),Flag(r));
        }
        private static CardSelectionPrompt Cards(BinaryReader r)
        {
            byte p=r.ReadByte();bool cancel=Flag(r);uint min=r.ReadUInt32(),max=r.ReadUInt32();
            var cards=List(r,14,x=>new CardSelectionOption(x.ReadUInt32(),OcgBinaryReader.ReadLocInfo(x)));
            return new CardSelectionPrompt(p,cancel,min,max,cards);
        }
        private static ChainPrompt Chain(BinaryReader r)
        {
            byte p=r.ReadByte(),special=r.ReadByte();bool forced=Flag(r);uint timing=r.ReadUInt32(),other=r.ReadUInt32();
            var cards=List(r,23,x=>new ChainOption(x.ReadUInt32(),OcgBinaryReader.ReadLocInfo(x),x.ReadUInt64(),x.ReadByte()));
            return new ChainPrompt(p,special,forced,timing,other,cards);
        }
        private static TributePrompt Tribute(BinaryReader r)
        {
            byte p=r.ReadByte();bool cancel=Flag(r);uint min=r.ReadUInt32(),max=r.ReadUInt32();
            var cards=List(r,11,x=>new TributeOption(Card(x),x.ReadByte()));
            return new TributePrompt(p,cancel,min,max,cards);
        }
    }
}
