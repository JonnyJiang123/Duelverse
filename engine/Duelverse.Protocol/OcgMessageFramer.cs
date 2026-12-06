#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace Duelverse.Protocol
{
    public readonly struct RawOcgFrame
    {
        public byte MessageType { get; }
        public byte[] Payload { get; }
        public RawOcgFrame(byte messageType, byte[] payload) { MessageType = messageType; Payload = payload; }
    }

    public static class OcgMessageFramer
    {
        // knownType belongs to the decoder: the framing layer itself does not know
        // which message types the caller has implemented.
        public static List<RawOcgFrame> ParseFrames(byte[] buffer, Func<byte, bool> knownType, Action<string>? warning = null)
        {
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (knownType == null) throw new ArgumentNullException(nameof(knownType));
            var result = new List<RawOcgFrame>();
            using var stream = new MemoryStream(buffer, false);
            using var reader = new BinaryReader(stream);
            while (stream.Position < stream.Length)
            {
                if (stream.Length - stream.Position < sizeof(uint)) throw new InvalidDataException("Incomplete message length.");
                uint size = reader.ReadUInt32();
                if (size == 0 || size > stream.Length - stream.Position) throw new InvalidDataException("Invalid message frame size.");
                byte type = reader.ReadByte();
                int length = checked((int)(size - 1));
                if (!knownType(type))
                {
                    string message = $"Unknown OCG message type {type}; skipped {size} bytes.";
                    if (warning != null) warning(message); else Console.Error.WriteLine("Warning: " + message);
                    stream.Position += length;
                    continue;
                }
                result.Add(new RawOcgFrame(type, reader.ReadBytes(length)));
            }
            return result;
        }
    }
}
