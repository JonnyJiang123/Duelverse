using System;
using System.IO;

namespace Duelverse.Protocol
{
    public static class OcgEventDecoder
    {
        public static bool IsKnown(byte type) => type switch
        { 2 or 4 or 5 or 30 or 31 or 32 or 33 or 39 or 40 or 41 or 50 or 53 or 54 or 60 or 61 or 62 or 63 or 65 or 70 or 71 or 72 or 73 or 74 or 75 or 76 or 83 or 90 or 91 or 92 or 93 or 94 or 96 or 97 or 100 or 110 or 111 or 112 or 113 or 114 or 160 => true, _ => false };

        public static DuelEvent Decode(RawOcgFrame frame)
        {
            if (!IsKnown(frame.MessageType)) throw new ArgumentException("Unsupported message type; filter with IsKnown while framing.", nameof(frame));
            using var stream = new MemoryStream(frame.Payload, false);
            using var r = new BinaryReader(stream);
            DuelEvent result = frame.MessageType switch
            {
                2 => new HintEvent(r.ReadByte(), r.ReadByte(), r.ReadUInt64()),
                4 => new StartEvent(r.ReadByte(),r.ReadUInt32(),r.ReadUInt32(),r.ReadUInt16(),r.ReadUInt16(),r.ReadUInt16(),r.ReadUInt16()),
                5 => new WinEvent(r.ReadByte(),r.ReadByte()),
                30 or 31 => ReadConfirmCards(r,frame.MessageType),
                32 => new ShuffleDeckEvent(r.ReadByte()),
                33 or 39 => ReadShuffle(r,frame.MessageType),
                40 => new TurnEvent(r.ReadByte()),
                41 => new PhaseEvent(r.ReadUInt16()),
                50 => new MoveEvent(r.ReadUInt32(),OcgBinaryReader.ReadLocInfo(r),OcgBinaryReader.ReadLocInfo(r),r.ReadUInt32()),
                53 => new PositionChangeEvent(r.ReadUInt32(),r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte()),
                54 or 60 or 62 => new CardLocationEvent(frame.MessageType,r.ReadUInt32(),OcgBinaryReader.ReadLocInfo(r)),
                70 => new ChainingEvent(r.ReadUInt32(),OcgBinaryReader.ReadLocInfo(r),r.ReadByte(),r.ReadByte(),r.ReadUInt32(),r.ReadUInt64(),r.ReadUInt32()),
                72 => new ChainSolvingEvent(r.ReadByte()),
                71 or 73 or 75 or 76 => new ChainStateEvent(frame.MessageType,r.ReadByte()),
                61 or 63 or 65 or 74 or 112 or 113 or 114 => new EmptyEvent(frame.MessageType),
                83 => ReadTargets(r,frame.MessageType),
                90 => ReadDraw(r),
                91 => new DamageEvent(r.ReadByte(),r.ReadUInt32()),
                92 or 94 or 100 => new LifeChangeEvent(frame.MessageType,r.ReadByte(),r.ReadUInt32()),
                93 or 96 or 97 => new LocationPairEvent(frame.MessageType,OcgBinaryReader.ReadLocInfo(r),OcgBinaryReader.ReadLocInfo(r)),
                110 => new AttackEvent(OcgBinaryReader.ReadLocInfo(r),OcgBinaryReader.ReadLocInfo(r)),
                111 => new BattleEvent(ReadBattleCard(r),ReadBattleCard(r)),
                160 => new CardHintEvent(OcgBinaryReader.ReadLocInfo(r),r.ReadByte(),r.ReadUInt64()),
                _ => throw new InvalidOperationException()
            };
            if (stream.Position != stream.Length) throw new InvalidDataException($"Unexpected trailing data for message {frame.MessageType}.");
            return result;
        }
        private static ConfirmCardsEvent ReadConfirmCards(BinaryReader r,byte type)
        {
            byte player=r.ReadByte();uint count=r.ReadUInt32();if(count>(r.BaseStream.Length-r.BaseStream.Position)/10)throw new InvalidDataException("Confirm card list exceeds payload.");
            var cards=new PromptCard[(int)count];for(int i=0;i<cards.Length;i++)cards[i]=new PromptCard(r.ReadUInt32(),r.ReadByte(),r.ReadByte(),r.ReadUInt32());
            return new ConfirmCardsEvent(type,player,Array.AsReadOnly(cards));
        }
        private static ShuffleCardsEvent ReadShuffle(BinaryReader r,byte type)
        {
            byte player=r.ReadByte();uint count=r.ReadUInt32();if(count>(r.BaseStream.Length-r.BaseStream.Position)/4)throw new InvalidDataException("Shuffled card list exceeds payload.");
            var cards=new uint[(int)count];for(int i=0;i<cards.Length;i++)cards[i]=r.ReadUInt32();
            return new ShuffleCardsEvent(type,player,Array.AsReadOnly(cards));
        }
        private static BattleCard ReadBattleCard(BinaryReader r) => new BattleCard(OcgBinaryReader.ReadLocInfo(r),r.ReadInt32(),r.ReadInt32(),r.ReadByte()!=0);
        private static TargetLocationsEvent ReadTargets(BinaryReader r,byte type)
        {
            uint count=r.ReadUInt32(); if(count>(r.BaseStream.Length-r.BaseStream.Position)/10)throw new InvalidDataException("Target list exceeds payload.");
            var locations=new LocInfoDto[(int)count];for(int i=0;i<locations.Length;i++)locations[i]=OcgBinaryReader.ReadLocInfo(r);
            return new TargetLocationsEvent(type,Array.AsReadOnly(locations));
        }
        private static DrawEvent ReadDraw(BinaryReader reader)
        {
            byte player=reader.ReadByte(); uint count=reader.ReadUInt32();
            if (count > (reader.BaseStream.Length-reader.BaseStream.Position)/8) throw new InvalidDataException("Draw count exceeds payload.");
            var cards=new DrawnCard[(int)count];
            for(int i=0;i<cards.Length;i++) cards[i]=new DrawnCard(reader.ReadUInt32(),reader.ReadUInt32());
            return new DrawEvent(player,Array.AsReadOnly(cards));
        }
    }
}
