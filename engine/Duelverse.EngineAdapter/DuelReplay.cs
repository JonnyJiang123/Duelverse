#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Duelverse.Core;

namespace Duelverse.EngineAdapter
{
    public sealed class DuelReplaySnapshot
    {
        public uint[] LifePoints { get; }
        public uint[] DeckCounts { get; }
        public DuelCardState[] Cards { get; }
        public int TurnNumber { get; }
        public byte TurnPlayer { get; }
        public ushort Phase { get; }

        public DuelReplaySnapshot(uint[] lifePoints,uint[] deckCounts,DuelCardState[] cards,int turnNumber,byte turnPlayer,ushort phase)
        {
            LifePoints=(uint[])(lifePoints ?? throw new ArgumentNullException(nameof(lifePoints))).Clone();
            DeckCounts=(uint[])(deckCounts ?? throw new ArgumentNullException(nameof(deckCounts))).Clone();
            Cards=(DuelCardState[])(cards ?? throw new ArgumentNullException(nameof(cards))).Clone();
            TurnNumber=turnNumber;TurnPlayer=turnPlayer;Phase=phase;
        }

        public static DuelReplaySnapshot From(AuthoritativeDuelState state)
        {
            if(state==null)throw new ArgumentNullException(nameof(state));
            return new DuelReplaySnapshot(state.LifePoints.ToArray(),state.DeckCounts.ToArray(),state.Cards.ToArray(),
                state.TurnNumber,state.TurnPlayer,state.Phase);
        }

        public static bool Equal(DuelReplaySnapshot? left,DuelReplaySnapshot? right)
        {
            if(ReferenceEquals(left,right))return true;
            if(left==null || right==null || left.TurnNumber!=right.TurnNumber || left.TurnPlayer!=right.TurnPlayer ||
                left.Phase!=right.Phase || !left.LifePoints.SequenceEqual(right.LifePoints) ||
                !left.DeckCounts.SequenceEqual(right.DeckCounts) || left.Cards.Length!=right.Cards.Length)return false;
            for(int i=0;i<left.Cards.Length;i++)
            {
                var a=left.Cards[i];var b=right.Cards[i];
                if(a.CardCode!=b.CardCode || a.Controller!=b.Controller || a.Owner!=b.Owner || a.Location!=b.Location ||
                    a.Sequence!=b.Sequence || a.Position!=b.Position || a.IsPublic!=b.IsPublic || a.Attack!=b.Attack || a.Defense!=b.Defense)
                    return false;
            }
            return true;
        }
    }

    public sealed class DuelReplayStep
    {
        public byte PromptType { get; }
        public DuelReplaySnapshot BeforeState { get; }
        public byte[] Response { get; }
        public DuelReplayStep(byte promptType,DuelReplaySnapshot beforeState,byte[] response)
        {
            PromptType=promptType;BeforeState=beforeState ?? throw new ArgumentNullException(nameof(beforeState));
            Response=(byte[])(response ?? throw new ArgumentNullException(nameof(response))).Clone();
        }
    }

    public sealed class DuelReplay
    {
        public const int CurrentSchemaVersion=1;
        public int SchemaVersion { get; }
        public string DuelId { get; }
        public string CreatedAtUtc { get; }
        public byte Winner { get; }
        public DuelStartConfig Start { get; }
        public DuelReplaySnapshot InitialState { get; }
        public IReadOnlyList<DuelReplayStep> Steps { get; }
        public DuelReplaySnapshot FinalState { get; }
        public DuelReplay(int schemaVersion,string duelId,string createdAtUtc,byte winner,DuelStartConfig start,
            DuelReplaySnapshot initialState,IEnumerable<DuelReplayStep> steps,DuelReplaySnapshot finalState)
        {
            SchemaVersion=schemaVersion;DuelId=duelId ?? "";CreatedAtUtc=createdAtUtc ?? "";Winner=winner;
            Start=start ?? throw new ArgumentNullException(nameof(start));
            InitialState=initialState ?? throw new ArgumentNullException(nameof(initialState));
            Steps=(steps ?? throw new ArgumentNullException(nameof(steps))).ToArray();
            FinalState=finalState ?? throw new ArgumentNullException(nameof(finalState));
        }
    }

    /// <summary>Versioned binary replay container; deck order and engine RNG are preserved exactly.</summary>
    public static class DuelReplayCodec
    {
        private static readonly byte[] Magic=Encoding.ASCII.GetBytes("DUELDVR\0");

        public static void Save(string path,DuelReplay replay)
        {
            if(replay==null)throw new ArgumentNullException(nameof(replay));
            if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("A replay path is required.",nameof(path));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
            using var stream=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);
            using var writer=new BinaryWriter(stream,Encoding.UTF8,false);
            writer.Write(Magic);writer.Write(DuelReplay.CurrentSchemaVersion);WriteString(writer,replay.DuelId);
            WriteString(writer,replay.CreatedAtUtc);writer.Write(replay.Winner);
            WriteConfig(writer,replay.Start);WriteSnapshot(writer,replay.InitialState);
            writer.Write(replay.Steps.Count);
            foreach(var step in replay.Steps)
            {
                writer.Write(step.PromptType);WriteSnapshot(writer,step.BeforeState);
                writer.Write(step.Response.Length);writer.Write(step.Response);
            }
            WriteSnapshot(writer,replay.FinalState);
            writer.Flush();stream.Flush(true);
        }

        public static DuelReplay Load(string path)
        {
            if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("A replay path is required.",nameof(path));
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            using var reader=new BinaryReader(stream,Encoding.UTF8,false);
            if(!reader.ReadBytes(Magic.Length).SequenceEqual(Magic))throw new InvalidDataException("Replay magic is invalid.");
            int version=reader.ReadInt32();
            if(version!=DuelReplay.CurrentSchemaVersion)throw new InvalidDataException("Unsupported replay schema: "+version);
            string id=ReadString(reader),created=ReadString(reader);byte winner=reader.ReadByte();
            var start=ReadConfig(reader);var initial=ReadSnapshot(reader);
            int count=ReadCount(reader,100000,"response");
            var steps=new List<DuelReplayStep>(count);
            for(int i=0;i<count;i++)
            {
                byte prompt=reader.ReadByte();var state=ReadSnapshot(reader);
                int length=ReadCount(reader,4096,"response byte");
                steps.Add(new DuelReplayStep(prompt,state,reader.ReadBytes(length)));
            }
            var final=ReadSnapshot(reader);
            if(stream.Position!=stream.Length)throw new InvalidDataException("Replay contains trailing data.");
            return new DuelReplay(version,id,created,winner,start,initial,steps,final);
        }

        private static void WriteConfig(BinaryWriter writer,DuelStartConfig config)
        {
            WriteArray(writer,config.Seeds);WriteArray(writer,config.Main0);WriteArray(writer,config.Main1);
            WriteArray(writer,config.Extra0);WriteArray(writer,config.Extra1);writer.Write(config.Flags);
        }
        private static DuelStartConfig ReadConfig(BinaryReader reader)
            =>new DuelStartConfig(ReadArray<ulong>(reader,4),ReadArray<uint>(reader,2000),ReadArray<uint>(reader,2000),
                ReadArray<uint>(reader,1000),ReadArray<uint>(reader,1000),reader.ReadUInt64());
        private static void WriteSnapshot(BinaryWriter writer,DuelReplaySnapshot state)
        {
            WriteArray(writer,state.LifePoints);WriteArray(writer,state.DeckCounts);
            writer.Write(state.TurnNumber);writer.Write(state.TurnPlayer);writer.Write(state.Phase);writer.Write(state.Cards.Length);
            foreach(var card in state.Cards)
            {
                writer.Write(card.CardCode);writer.Write(card.Controller);writer.Write(card.Owner);writer.Write(card.Location);
                writer.Write(card.Sequence);writer.Write(card.Position);writer.Write(card.IsPublic);writer.Write(card.Attack);writer.Write(card.Defense);
            }
        }
        private static DuelReplaySnapshot ReadSnapshot(BinaryReader reader)
        {
            uint[] life=ReadArray<uint>(reader,2),decks=ReadArray<uint>(reader,2);
            int turn=reader.ReadInt32();byte player=reader.ReadByte();ushort phase=reader.ReadUInt16();
            int count=ReadCount(reader,10000,"card");
            var cards=new DuelCardState[count];
            for(int i=0;i<count;i++)
                cards[i]=new DuelCardState(reader.ReadUInt32(),reader.ReadByte(),reader.ReadByte(),reader.ReadUInt32(),
                    reader.ReadUInt32(),reader.ReadUInt32(),reader.ReadBoolean(),reader.ReadInt32(),reader.ReadInt32());
            return new DuelReplaySnapshot(life,decks,cards,turn,player,phase);
        }
        private static void WriteArray<T>(BinaryWriter writer,T[] values) where T : unmanaged
        {
            byte[] bytes=new byte[values.Length*System.Runtime.InteropServices.Marshal.SizeOf<T>()];
            Buffer.BlockCopy(values,0,bytes,0,bytes.Length);writer.Write(values.Length);writer.Write(bytes);
        }
        private static T[] ReadArray<T>(BinaryReader reader,int maxLength) where T : unmanaged
        {
            int count=ReadCount(reader,maxLength,"array item");int size=System.Runtime.InteropServices.Marshal.SizeOf<T>();
            byte[] bytes=reader.ReadBytes(checked(count*size));var result=new T[count];
            Buffer.BlockCopy(bytes,0,result,0,bytes.Length);return result;
        }
        private static string ReadString(BinaryReader reader)
        {
            int length=ReadCount(reader,4096,"string byte");return Encoding.UTF8.GetString(reader.ReadBytes(length));
        }
        private static void WriteString(BinaryWriter writer,string value)
        {
            byte[] bytes=Encoding.UTF8.GetBytes(value);writer.Write(bytes.Length);writer.Write(bytes);
        }
        private static int ReadCount(BinaryReader reader,int max,string label)
        {
            int count=reader.ReadInt32();if(count<0 || count>max)throw new InvalidDataException("Invalid "+label+" count: "+count);return count;
        }
    }
}
