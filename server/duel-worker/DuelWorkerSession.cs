#nullable enable
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;

namespace Duelverse.DuelWorker;

public sealed class DuelWorkerSession : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IReadOnlyList<CardPack> packs;
    private readonly ICardRepository repository;
    private readonly Action<string> diagnostic;
    private readonly bool testMode;
    private LocalOcgCoreAdapter? adapter;
    private DuelPrompt? prompt;
    private bool ended;
    private WinEvent? lastWin;
    private ulong sequence;
    private IReadOnlyList<WorkerPlayer> players = Array.Empty<WorkerPlayer>();
    private readonly List<DuelEvent> lastEvents = new();
    private int lastResponderSeat;

    public DuelWorkerSession(string contentRoot, string sharedScripts, Action<string> diagnostic, bool testMode = false)
    {
        packs = new CardPackLoader().Scan(contentRoot);
        if (packs.Count == 0) throw new InvalidDataException("No card packs found.");
        repository = new CompositeCardRepository(
            packs.Select(pack => new PackCardRepository(pack, sharedScripts)));
        this.diagnostic = diagnostic ?? throw new ArgumentNullException(nameof(diagnostic));
        this.testMode = testMode;
    }

    public IReadOnlyList<WorkerEventBatch> Start(WorkerCommand command)
    {
        if (command.Start == null) throw new InvalidDataException("start payload is required.");
        var start = command.Start;
        ValidateStart(start);
        DisposeAdapter();

        var decks = ResolveDecks(start);
        ended = false;
        lastWin = null;
        prompt = null;
        sequence = 0;
        players = start.Players
            .Select(player => new WorkerPlayer { PlayerId = player.PlayerId, Seat = player.Seat })
            .ToArray();
        adapter = new LocalOcgCoreAdapter(
            repository,
            diagnostic,
            (type, text) => diagnostic($"{type}: {text}"));
        adapter.OnEventsProduced += OnEvents;
        adapter.OnPromptRequested += value => prompt = value;
        adapter.InitializeDuel(new DuelStartConfig(
            start.Seeds,
            decks[0].Main.ToArray(),
            decks[1].Main.ToArray(),
            decks[0].Extra.ToArray(),
            decks[1].Extra.ToArray(),
            start.Flags == 0 ? OcgNative.DUEL_MODE_MR5 : start.Flags));

        if (start.TestSetCard != null) InjectTestCard(start.TestSetCard);
        lastEvents.Clear();
        adapter.StepUntilAwaitingOrEnd();
        return EmitSnapshots(command.RoomId, start.Players);
    }

    public IReadOnlyList<WorkerEventBatch> Submit(WorkerCommand command)
    {
        if (adapter == null) throw new InvalidOperationException("Duel has not started.");
        if (command.Response == null) throw new InvalidDataException("response payload is required.");
        if (prompt == null) throw new InvalidOperationException("No prompt is awaiting a response.");
        if (ended) throw new InvalidOperationException("Duel has ended.");
        int promptPlayer = PromptPlayer(prompt);
        if (command.Response.Seat != promptPlayer)
            throw new InvalidDataException($"Prompt belongs to seat {promptPlayer}.");
        if (command.Response.PromptSequence != sequence)
            throw new InvalidDataException($"Prompt sequence is {sequence}.");

        lastResponderSeat = promptPlayer;
        adapter.SubmitResponse(ToDuelResponse(command.Response.Response));
        prompt = null;
        lastEvents.Clear();
        adapter.StepUntilAwaitingOrEnd();
        return EmitSnapshots(command.RoomId, players);
    }

    private void OnEvents(IReadOnlyList<DuelEvent> events)
    {
        lastEvents.AddRange(events);
        lastWin = events.OfType<WinEvent>().LastOrDefault() ?? lastWin;
        if (lastWin != null) ended = true;
    }

    private IReadOnlyList<WorkerEventBatch> EmitSnapshots(string roomID, IReadOnlyList<WorkerPlayer> players)
    {
        if (adapter == null) throw new InvalidOperationException("Duel has not started.");
        sequence++;
        PromptFrame? messagePrompt = null;
        if (prompt != null && adapter.LastPromptFrame.HasValue)
        {
            var frame = adapter.LastPromptFrame.Value;
            messagePrompt = new PromptFrame
            {
                MessageType = frame.MessageType,
                PayloadBase64 = Convert.ToBase64String(frame.Payload)
            };
        }
        var promptPlayer = prompt == null ? -1 : PromptPlayer(prompt);
        var batches = new List<WorkerEventBatch>();
        foreach (var player in players.OrderBy(item => item.Seat))
        {
            var state = ToViewerState(adapter.QueryAuthoritativeSnapshot(player.Seat));
            var stateJSON = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
            var hash = Convert.ToHexString(SHA256.HashData(stateJSON)).ToLowerInvariant();
            batches.Add(new WorkerEventBatch
            {
                BatchId = $"{roomID}-snapshot-{sequence}-{player.Seat}",
                RoomId = roomID,
                Sequence = sequence,
                Events =
                {
                    new WorkerEvent
                    {
                        Type = "duel_snapshot",
                        DuelSnapshot = new DuelSnapshotEvent
                        {
                            PlayerId = player.PlayerId,
                            ViewerSeat = player.Seat,
                            State = state,
                            StateHash = hash,
                            Prompt = promptPlayer == player.Seat ? messagePrompt : null,
                            Winner = ended ? lastWin?.Player : null,
                            WinReason = ended ? lastWin?.Reason : null,
                            Ended = ended,
                            VisualEvents = BuildVisualEvents(player.Seat)
                        }
                    }
                }
            });
        }
        return batches;
    }

    private CardDeck FindDeck(string deckID)
    {
        for (int index = packs.Count - 1; index >= 0; index--)
        {
            var deck = packs[index].Decks.FirstOrDefault(
                candidate => string.Equals(candidate.Name, deckID, StringComparison.Ordinal));
            if (deck != null) return deck;
        }
        throw new InvalidDataException($"Unknown deck ID: {deckID}");
    }

    private (uint[] Main,uint[] Extra)[] ResolveDecks(StartDuelCommand start)
    {
        if (start.Decks == null || start.Decks.Length != 2 || start.Decks.Any(deck => deck == null))
            return start.DeckIds.Select(FindDeck).Select(deck => (deck.Main.ToArray(), deck.Extra.ToArray())).ToArray();
        return start.Decks.Select(ValidateDeck).ToArray();
    }

    private (uint[] Main,uint[] Extra) ValidateDeck(WorkerDeck deck)
    {
        if (deck == null || deck.Main.Length < 5 || deck.Main.Length > 60)
            throw new InvalidDataException("A custom main deck must contain between 5 and 60 cards.");
        if (deck.Extra.Length > 15) throw new InvalidDataException("A custom extra deck cannot exceed 15 cards.");
        foreach (uint code in deck.Main.Concat(deck.Extra))
            if (!repository.TryGetCardData(code, out _)) throw new InvalidDataException($"Custom deck references unknown card {code}.");
        return (deck.Main.ToArray(), deck.Extra.ToArray());
    }

    private List<VisualEvent> BuildVisualEvents(int viewer)
    {
        var visible = new HashSet<(byte,uint,uint)>();
        if (adapter != null)
            foreach (var card in adapter.QueryAuthoritativeSnapshot(viewer).Cards)
                if (card.CardCode != 0) visible.Add((card.Controller, card.Location, card.Sequence));
        var result = new List<VisualEvent>();
        foreach (var item in lastEvents)
        {
            switch (item)
            {
                case DrawEvent draw:
                    foreach (var card in draw.Cards)
                        result.Add(new VisualEvent { Type = "draw", Player = draw.Player,
                            Code = draw.Player == viewer ? card.Code : 0 });
                    break;
                case MoveEvent move:
                    bool currentVisible = move.Current.Controller == viewer || IsPublicLocation(move.Current.Location);
                    result.Add(new VisualEvent { Type = "move", Code = currentVisible ? move.Code : 0,
                        Previous = VisualLocation.From(move.Previous), Current = VisualLocation.From(move.Current),
                        Reason = move.Reason });
                    break;
                case PositionChangeEvent position:
                    result.Add(new VisualEvent { Type = "position",
                        Code = visible.Contains((position.Controller, position.Location, position.Sequence)) ? position.Code : 0,
                        Location = new VisualLocation { Controller = position.Controller, Location = position.Location, Sequence = position.Sequence },
                        PreviousPosition = position.Previous, CurrentPosition = position.Current });
                    break;
                case CardLocationEvent location:
                    result.Add(new VisualEvent { Type = "card_location", MessageType = location.MessageType,
                        Code = location.Location.Controller == viewer || IsPublicLocation(location.Location.Location) ? location.Code : 0,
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
        => location == 4 || location == 8 || location == 16 || location == 32 || location == 64;

    private void InjectTestCard(TestSetCard card)
    {
        if (!testMode) throw new InvalidOperationException("Test card injection is disabled.");
        var handleField = typeof(LocalOcgCoreAdapter).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(nameof(LocalOcgCoreAdapter), "handle");
        var handle = (OcgDuelHandle)(handleField.GetValue(adapter)
            ?? throw new InvalidOperationException("Native duel handle is unavailable."));
        var pointerField = typeof(OcgDuelHandle).GetField("duel", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(nameof(OcgDuelHandle), "duel");
        var pointer = (IntPtr)(pointerField.GetValue(handle)
            ?? throw new InvalidOperationException("Native duel pointer is unavailable."));
        var info = new OcgNewCardInfo
        {
            team = card.Team,
            duelist = 0,
            code = card.Code,
            con = card.Team,
            loc = card.Location,
            seq = card.Sequence,
            pos = card.Position
        };
        OcgNative.OCG_DuelNewCard(pointer, ref info);
    }

    private static void ValidateStart(StartDuelCommand start)
    {
        if (start.Players.Count != 2 || start.Players.Select(player => player.Seat).OrderBy(seat => seat).SequenceEqual(new[] { 0, 1 }) == false)
            throw new InvalidDataException("Exactly one player for seat 0 and seat 1 is required.");
        if (start.Players.Any(player => string.IsNullOrWhiteSpace(player.PlayerId)))
            throw new InvalidDataException("Every player requires a playerId.");
        if (start.DeckIds.Length != 2 || start.DeckIds.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException("Exactly two deck IDs are required.");
        if (start.Seeds.Length != 4 || (start.Seeds[0] | start.Seeds[1] | start.Seeds[2] | start.Seeds[3]) == 0)
            throw new InvalidDataException("Exactly four nonzero seeds are required.");
    }

    private int PromptPlayer(DuelPrompt value) => value switch
    {
        IdleCommandPrompt item => item.Player,
        BattleCommandPrompt item => item.Player,
        ChainPrompt item => item.Player,
        EffectYesNoPrompt item => item.Player,
        YesNoPrompt item => item.Player,
        OptionPrompt item => item.Player,
        PositionPrompt item => item.Player,
        PlacePrompt item => item.Player,
        CardSelectionPrompt item => item.Player,
        TributePrompt item => item.Player,
        SelectUnselectPrompt item => item.Player,
        SumSelectionPrompt item => item.Player,
        RetryPrompt => lastResponderSeat,
        _ => throw new InvalidOperationException($"Unsupported prompt {value.GetType().Name}.")
    };

    private static DuelResponseDto ToDuelResponse(WorkerResponse response)
    {
        if (!string.IsNullOrWhiteSpace(response.BytesBase64))
            return DuelResponseDto.FromBytes(Convert.FromBase64String(response.BytesBase64));
        return response.Kind switch
        {
            "integer" => DuelResponseDto.Integer(response.Value),
            "command" => DuelResponseDto.Command(response.Operation, response.Index),
            "select" => DuelResponseDto.SelectCards(response.Indices ?? Array.Empty<uint>()),
            "unselect" => DuelResponseDto.SelectUnselect(checked((uint)response.Value)),
            "place" => DuelResponseDto.Places((response.Places ?? Array.Empty<PlaceResponse>())
                .Select(place => new PlaceSelection(place.Controller, place.Location, place.Sequence))
                .ToArray()),
            _ => throw new InvalidDataException($"Unsupported response kind: {response.Kind}")
        };
    }

    private void DisposeAdapter()
    {
        adapter?.Dispose();
        adapter = null;
        prompt = null;
        ended = false;
        lastWin = null;
        players = Array.Empty<WorkerPlayer>();
    }

    public void Dispose() => DisposeAdapter();

    private static ViewerState ToViewerState(AuthoritativeDuelState state) => new()
    {
        LifePoints = state.LifePoints.ToArray(),
        DeckCounts = state.DeckCounts.ToArray(),
        Cards = state.Cards.Select(ToViewerCard).ToArray(),
        TurnNumber = state.TurnNumber,
        TurnPlayer = state.TurnPlayer,
        Phase = state.Phase
    };

    private static ViewerCard ToViewerCard(DuelCardState card) => new()
    {
        Code = card.CardCode,
        Controller = card.Controller,
        Owner = card.Owner,
        Location = card.Location,
        Sequence = card.Sequence,
        Position = card.Position,
        IsPublic = card.IsPublic,
        Attack = card.Attack,
        Defense = card.Defense
    };
}
