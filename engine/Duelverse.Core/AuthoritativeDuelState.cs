using System;
using System.Collections.Generic;
using System.Linq;

namespace Duelverse.Core
{
    public sealed class DuelCardState
    {
        public uint CardCode { get; }
        public byte Controller { get; }
        public byte Owner { get; }
        public uint Location { get; }
        public uint Sequence { get; }
        public uint Position { get; }
        public bool IsPublic { get; }
        public int Attack { get; }
        public int Defense { get; }
        public DuelCardState(uint code, byte controller, byte owner, uint location, uint sequence, uint position, bool isPublic, int attack=0, int defense=0)
        { CardCode=code; Controller=controller; Owner=owner; Location=location; Sequence=sequence; Position=position; IsPublic=isPublic; Attack=attack; Defense=defense; }
        internal DuelCardState Masked() => new DuelCardState(0, Controller, Owner, Location, Sequence, Position, false);
    }

    // Immutable, detached snapshot; deck identities and order are never included.
    public sealed class AuthoritativeDuelState
    {
        public IReadOnlyList<uint> LifePoints { get; }
        public IReadOnlyList<uint> DeckCounts { get; }
        public IReadOnlyList<DuelCardState> Cards { get; }
        public int TurnNumber { get; }
        public byte TurnPlayer { get; }
        public ushort Phase { get; }
        public AuthoritativeDuelState(uint[] life, uint[] deckCounts, IEnumerable<DuelCardState> cards, int turnNumber, byte turnPlayer, ushort phase)
        {
            if (life.Length != 2 || deckCounts.Length != 2) throw new ArgumentException("Exactly two teams are required.");
            LifePoints=Array.AsReadOnly((uint[])life.Clone()); DeckCounts=Array.AsReadOnly((uint[])deckCounts.Clone());
            Cards=Array.AsReadOnly(cards.ToArray()); TurnNumber=turnNumber; TurnPlayer=turnPlayer; Phase=phase;
        }
        public AuthoritativeDuelState ForViewer(int viewerTeam)
        {
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            var filtered=Cards.Select(c => ShouldHide(c, viewerTeam) ? c.Masked() : c);
            return new AuthoritativeDuelState(LifePoints.ToArray(), DeckCounts.ToArray(), filtered, TurnNumber, TurnPlayer, Phase);
        }
        private static bool ShouldHide(DuelCardState card, int viewer)
        {
            bool faceDown=(card.Position & 0xA) != 0;
            if (card.Location == 0x20 && faceDown) return card.Owner != viewer;
            if (card.Controller == viewer) return false;
            if (card.Location == 0x02) return !card.IsPublic;
            if (card.Location == 0x04 || card.Location == 0x08 || card.Location == 0x40) return faceDown && !card.IsPublic;
            return false;
        }
    }
}
