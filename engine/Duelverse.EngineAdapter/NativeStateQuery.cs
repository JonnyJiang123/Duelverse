using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Duelverse.Core;
using Duelverse.EngineAdapter.Native;

namespace Duelverse.EngineAdapter
{
    internal static class NativeStateQuery
    {
        // CODE | POSITION | ATTACK | DEFENSE | OWNER | IS_PUBLIC
        internal const uint QueryFlags = 0x140303;
        internal const uint IsPublicFlag = 0x100000;
        private static readonly uint[] Locations = { 2, 4, 8, 16, 32, 64 };
        internal static AuthoritativeDuelState Read(IntPtr duel, int turn, byte player, ushort phase)
        {
            var field=Copy(OcgNative.OCG_DuelQueryField(duel, out uint length), length);
            var life=new uint[2]; var decks=new uint[2];
            using (var reader=new BinaryReader(new MemoryStream(field, false)))
            {
                reader.ReadUInt32();
                for (int team=0;team<2;team++)
                {
                    life[team]=(uint)Math.Max(0, reader.ReadInt32());
                    for(int slot=0;slot<15;slot++) if(reader.ReadByte()!=0) { reader.ReadByte(); reader.ReadUInt32(); }
                    decks[team]=reader.ReadUInt32();
                    for(int i=0;i<5;i++) reader.ReadUInt32();
                }
            }
            var cards=new List<DuelCardState>();
            for(byte team=0;team<2;team++) foreach(uint location in Locations)
            {
                // QUERY_IS_PUBLIC must be requested so that temporary public
                // hand/face-up cards are surfaced to the opponent viewer.
                var query=new OcgQueryInfo { flags=QueryFlags, con=team, loc=location };
                var bytes=Copy(OcgNative.OCG_DuelQueryLocation(duel,out uint size,ref query),size);
                using var reader=new BinaryReader(new MemoryStream(bytes,false));
                if(reader.ReadUInt32()!=bytes.Length-4) throw new InvalidDataException("Invalid location query length.");
                uint sequence=0;
                while(reader.BaseStream.Position<reader.BaseStream.Length)
                {
                    uint code=0,position=0; byte owner=team; int attack=0,defense=0; bool isPublic=false,exists=false;
                    while(true)
                    {
                        ushort sizeField=reader.ReadUInt16();
                        if(sizeField==0) break;
                        if(sizeField<4 || sizeField>reader.BaseStream.Length-reader.BaseStream.Position) throw new InvalidDataException("Invalid card query field.");
                        long end=reader.BaseStream.Position+sizeField; uint flag=reader.ReadUInt32();
                        if(flag==0x80000000) { exists=true; break; }
                        if(flag==1) code=reader.ReadUInt32();
                        else if(flag==2) position=reader.ReadUInt32();
                        else if(flag==0x100) attack=reader.ReadInt32();
                        else if(flag==0x200) defense=reader.ReadInt32();
                        else if(flag==0x40000) owner=reader.ReadByte();
                        else if(flag==0x100000) isPublic=reader.ReadByte()!=0;
                        if(reader.BaseStream.Position>end) throw new InvalidDataException("Invalid card query value.");
                        reader.BaseStream.Position=end;
                    }
                    if(exists) cards.Add(new DuelCardState(code,team,owner,location,sequence,position,isPublic,attack,defense));
                    sequence++;
                }
            }
            return new AuthoritativeDuelState(life,decks,cards,turn,player,phase);
        }
        private static byte[] Copy(IntPtr ptr,uint length)
        {
            if(length>int.MaxValue || (length!=0 && ptr==IntPtr.Zero)) throw new InvalidDataException("Invalid native query buffer.");
            var result=new byte[(int)length]; if(length!=0) Marshal.Copy(ptr,result,0,result.Length); return result;
        }
    }
}
