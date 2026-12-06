using System;
using System.Collections.Generic;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.Presentation
{
    public enum PresentationEventKind { Summon, AttackDeclared, ChainActivated, AttackNegated, AttackCommitImpact, MonsterDestroyed, DamageApplied }

    public sealed class PresentationEvent
    {
        public PresentationEventKind Kind { get; }
        public uint CardCode { get; }
        public LocInfoDto Source { get; }
        public LocInfoDto Target { get; }
        public uint Amount { get; }
        public uint CauseCardCode { get; }
        public PresentationEvent(PresentationEventKind kind, uint cardCode, LocInfoDto source, LocInfoDto target = default, uint amount = 0, uint causeCardCode = 0)
        { Kind = kind; CardCode = cardCode; Source = source; Target = target; Amount = amount; CauseCardCode = causeCardCode; }
    }

    /// <summary>Translates engine events for presentation; never changes authoritative state.</summary>
    public sealed class SemanticEventAggregator
    {
        private readonly Dictionary<(byte, byte, uint), uint> knownCards = new Dictionary<(byte, byte, uint), uint>();
        private PresentationEvent pendingAttack;
        private CardLocationEvent pendingSummon;
        private uint pendingChainCode;
        private static (byte, byte, uint) Key(LocInfoDto loc) => (loc.Controller, loc.Location, loc.Sequence);
        private uint CodeAt(LocInfoDto loc) => knownCards.TryGetValue(Key(loc), out var code) ? code : 0;

        public void Reset(AuthoritativeDuelState snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            knownCards.Clear(); pendingAttack = null; pendingSummon = null; pendingChainCode = 0;
            foreach (var card in snapshot.Cards)
                if (card.CardCode != 0 && card.Location <= byte.MaxValue)
                    knownCards[((byte)card.Controller, (byte)card.Location, card.Sequence)] = card.CardCode;
        }

        public IReadOnlyList<PresentationEvent> Process(IEnumerable<DuelEvent> events)
        {
            if (events == null) throw new ArgumentNullException(nameof(events));
            var result = new List<PresentationEvent>();
            foreach (var item in events)
            {
                if (item is CardLocationEvent summon && (summon.MessageType == 60 || summon.MessageType == 62))
                {
                    pendingSummon = summon;
                }
                else if (item is EmptyEvent completed && pendingSummon != null &&
                    ((completed.MessageType == 61 && pendingSummon.MessageType == 60) || (completed.MessageType == 63 && pendingSummon.MessageType == 62)))
                {
                    if (pendingSummon.Code != 0) knownCards[Key(pendingSummon.Location)] = pendingSummon.Code;
                    result.Add(new PresentationEvent(PresentationEventKind.Summon, pendingSummon.Code, pendingSummon.Location));
                    pendingSummon = null;
                }
                else if (item is MoveEvent move)
                {
                    uint known = move.Code != 0 ? move.Code : CodeAt(move.Previous);
                    knownCards.Remove(Key(move.Previous));
                    if (known != 0 && move.Current.Location != 0) knownCards[Key(move.Current)] = known;
                    if ((move.Reason & 1) != 0 && move.Previous.Location == 4)
                        result.Add(new PresentationEvent(PresentationEventKind.MonsterDestroyed, known, move.Previous, move.Current));
                }
                else if (item is AttackEvent attack)
                {
                    pendingAttack = new PresentationEvent(PresentationEventKind.AttackDeclared, CodeAt(attack.Attacker), attack.Attacker, attack.Target);
                    result.Add(pendingAttack);
                }
                else if (item is ChainingEvent chain)
                {
                    pendingChainCode = chain.Code;
                    result.Add(new PresentationEvent(PresentationEventKind.ChainActivated, chain.Code, chain.Location));
                }
                else if (item is EmptyEvent empty && empty.MessageType == 112 && pendingAttack != null)
                {
                    result.Add(new PresentationEvent(PresentationEventKind.AttackNegated, pendingAttack.CardCode, pendingAttack.Source, pendingAttack.Target, causeCardCode: pendingChainCode));
                    pendingAttack = null;
                    pendingChainCode = 0;
                }
                else if (item is EmptyEvent start && start.MessageType == 113 && pendingAttack != null)
                {
                    result.Add(new PresentationEvent(PresentationEventKind.AttackCommitImpact, pendingAttack.CardCode, pendingAttack.Source, pendingAttack.Target));
                    pendingAttack = null;
                    pendingChainCode = 0;
                }
                else if (item is DamageEvent damage)
                    result.Add(new PresentationEvent(PresentationEventKind.DamageApplied, 0, new LocInfoDto(damage.Player, 0, 0, 0), amount: damage.Amount));
            }
            return result.AsReadOnly();
        }
    }
}
