using System;
using System.IO;

namespace Duelverse.Protocol
{
    public readonly struct LocInfoDto
    {
        public byte Controller { get; }
        public byte Location { get; }
        public uint Sequence { get; }
        public uint Position { get; }

        public LocInfoDto(byte controller, byte location, uint sequence, uint position)
        {
            Controller = controller; Location = location; Sequence = sequence; Position = position;
        }
    }

    public static class OcgBinaryReader
    {
        public static LocInfoDto ReadLocInfo(BinaryReader reader)
        {
            if (reader == null) throw new ArgumentNullException(nameof(reader));
            return new LocInfoDto(reader.ReadByte(), reader.ReadByte(), reader.ReadUInt32(), reader.ReadUInt32());
        }
    }
}
