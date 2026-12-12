#nullable enable
using System.Collections.Generic;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.DuelWorker;

public sealed partial class DuelWorkerSession
{
    // Pure sanitizer: the only trusted source of visibility is the per-viewer
    // authoritative snapshot (which already masks by Position/location). Any
    // event referencing a card that is not in that visible set must be masked.
    public static List<VisualEvent> SanitizeVisualEvents(
        IReadOnlyList<DuelEvent> events, int viewer, IReadOnlySet<(byte,uint,uint)> visible)
    {
        var result = new List<VisualEvent>();
        foreach (var item in events)
        {
            switch (item)
            {
                case DrawEvent draw:
                    foreach (var card in draw.Cards)
                        result.Add(new VisualEvent { Type = "draw", Player = draw.Player,
                            Code = draw.Player == viewer ? card.Code : 0 });
                    break;
                case MoveEvent move:
                    bool moveHidden = move.Current.Controller != viewer && (move.Current.Position & 0xA) != 0;
                    bool currentVisible = !moveHidden && (move.Current.Controller == viewer
                        || (IsPublicLocation(move.Current.Location) && visible.Contains((move.Current.Controller, move.Current.Location, move.Current.Sequence))));
                    result.Add(new VisualEvent { Type = "move", Code = currentVisible ? move.Code : 0,
                        Previous = VisualLocation.From(move.Previous), Current = VisualLocation.From(move.Current),
                        Reason = move.Reason });
                    break;
                case PositionChangeEvent position:
                    result.Add(new VisualEvent { Type = "position",
                        Code = visible.Contains((position.Controller, position.Location, position.Sequence)) &&
                            (position.Current & 0xA) == 0 ? position.Code : 0,
                        Location = new VisualLocation { Controller = position.Controller, Location = position.Location, Sequence = position.Sequence },
                        PreviousPosition = position.Previous, CurrentPosition = position.Current });
                    break;
                case CardLocationEvent location:
                    bool locationHidden = location.Location.Controller != viewer && (location.Location.Position & 0xA) != 0;
                    bool targetVisible = !locationHidden && (location.Location.Controller == viewer
                        || (IsPublicLocation(location.Location.Location)
                            && visible.Contains((location.Location.Controller, location.Location.Location, location.Location.Sequence))));
                    result.Add(new VisualEvent { Type = "card_location", MessageType = location.MessageType,
                        Code = targetVisible ? location.Code : 0,
                        Location = VisualLocation.From(location.Location) });
                    break;
                case ShuffleDeckEvent shuffle:
                    result.Add(new VisualEvent { Type = "shuffle_deck", Player = shuffle.Player });
                    break;
                case ShuffleCardsEvent shuffleCards:
                    result.Add(new VisualEvent { Type = "shuffle_cards", MessageType = shuffleCards.MessageType, Player = shuffleCards.Player });
                    break;
                case AttackEvent attack:
                    result.Add(new VisualEvent { Type = "attack", Location = VisualLocation.From(attack.Attacker),
                        Current = VisualLocation.From(attack.Target) });
                    break;
                case ChainingEvent chain:
                    result.Add(new VisualEvent { Type = "chain", Code = chain.Code, Location = VisualLocation.From(chain.Location),
                        TriggerController = chain.TriggerController, TriggerLocation = chain.TriggerLocation,
                        TriggerSequence = chain.TriggerSequence, Description = chain.Description, ChainCount = chain.ChainCount });
                    break;
                case EmptyEvent empty:
                    result.Add(new VisualEvent { Type = "empty", MessageType = empty.MessageType });
                    break;
                case DamageEvent damage:
                    result.Add(new VisualEvent { Type = "damage", Player = damage.Player, Amount = damage.Amount });
                    break;
                case WinEvent win:
                    result.Add(new VisualEvent { Type = "win", Player = win.Player, Amount = win.Reason });
                    break;
            }
        }
        return result;
    }

    private static bool IsPublicLocation(uint location)
        => location == 4 || location == 8 || location == 16 || location == 32;

    public static IReadOnlySet<(byte,uint,uint)> BuildVisibleSet(AuthoritativeDuelState state)
    {
        var visible = new HashSet<(byte,uint,uint)>();
        foreach (var card in state.Cards)
            if (card.CardCode != 0 && card.IsPublic)
                visible.Add((card.Controller, card.Location, card.Sequence));
        return visible;
    }
}
