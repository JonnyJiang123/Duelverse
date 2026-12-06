using System;

namespace Duelverse.EngineAdapter.Native
{
    public interface ICardRepository
    {
        bool TryGetCardData(uint code, out CardRecord record);
        bool TryLoadScriptBytes(string name, out byte[] bytes);
    }

    public sealed class CardRecord
    {
        public uint Code, Alias, Type, Level, Attribute, LScale, RScale, LinkMarker;
        public ulong Race;
        public int Attack, Defense;
        public ushort[] SetCodes = Array.Empty<ushort>();
    }
}
