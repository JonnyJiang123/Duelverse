#nullable enable
using System.Text.Json.Serialization;
using Duelverse.Protocol;

namespace Duelverse.DuelWorker;

public sealed class WorkerCommand
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
    [JsonPropertyName("commandId")] public string CommandId { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("roomId")] public string RoomId { get; set; } = "";
    [JsonPropertyName("start")] public StartDuelCommand? Start { get; set; }
    [JsonPropertyName("response")] public SubmitResponseCommand? Response { get; set; }
}

public sealed class StartDuelCommand
{
    [JsonPropertyName("players")] public List<WorkerPlayer> Players { get; set; } = new();
    [JsonPropertyName("deckIds")] public string[] DeckIds { get; set; } = Array.Empty<string>();
    [JsonPropertyName("decks")] public WorkerDeck[]? Decks { get; set; }
    [JsonPropertyName("seeds")] public ulong[] Seeds { get; set; } = Array.Empty<ulong>();
    [JsonPropertyName("flags")] public ulong Flags { get; set; }
    [JsonPropertyName("testSetCard")] public TestSetCard? TestSetCard { get; set; }
}

public sealed class WorkerDeck
{
    [JsonPropertyName("main")] public uint[] Main { get; set; } = Array.Empty<uint>();
    [JsonPropertyName("extra")] public uint[] Extra { get; set; } = Array.Empty<uint>();
}

public sealed class WorkerPlayer
{
    [JsonPropertyName("playerId")] public string PlayerId { get; set; } = "";
    [JsonPropertyName("seat")] public int Seat { get; set; }
}

public sealed class TestSetCard
{
    [JsonPropertyName("team")] public byte Team { get; set; }
    [JsonPropertyName("code")] public uint Code { get; set; }
    [JsonPropertyName("location")] public uint Location { get; set; }
    [JsonPropertyName("sequence")] public uint Sequence { get; set; }
    [JsonPropertyName("position")] public uint Position { get; set; }
}

public sealed class SubmitResponseCommand
{
    [JsonPropertyName("seat")] public int Seat { get; set; }
    [JsonPropertyName("promptSequence")] public ulong PromptSequence { get; set; }
    [JsonPropertyName("response")] public WorkerResponse Response { get; set; } = new();
}

public sealed class WorkerResponse
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("value")] public int Value { get; set; }
    [JsonPropertyName("operation")] public ushort Operation { get; set; }
    [JsonPropertyName("index")] public ushort Index { get; set; }
    [JsonPropertyName("indices")] public uint[]? Indices { get; set; }
    [JsonPropertyName("places")] public PlaceResponse[]? Places { get; set; }
    [JsonPropertyName("bytesBase64")] public string? BytesBase64 { get; set; }
}

public sealed class PlaceResponse
{
    [JsonPropertyName("controller")] public byte Controller { get; set; }
    [JsonPropertyName("location")] public byte Location { get; set; }
    [JsonPropertyName("sequence")] public byte Sequence { get; set; }
}

public sealed class WorkerEventBatch
{
    [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; } = 1;
    [JsonPropertyName("batchId")] public string BatchId { get; set; } = "";
    [JsonPropertyName("roomId")] public string RoomId { get; set; } = "";
    [JsonPropertyName("sequence")] public ulong Sequence { get; set; }
    [JsonPropertyName("ackCommandId")] public string? AckCommandId { get; set; }
    [JsonPropertyName("events")] public List<WorkerEvent> Events { get; set; } = new();
}

public sealed class WorkerEvent
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("duelSnapshot")] public DuelSnapshotEvent? DuelSnapshot { get; set; }
    [JsonPropertyName("workerError")] public WorkerErrorEvent? WorkerError { get; set; }
}

public sealed class DuelSnapshotEvent
{
    [JsonPropertyName("playerId")] public string PlayerId { get; set; } = "";
    [JsonPropertyName("viewerSeat")] public int ViewerSeat { get; set; }
    [JsonPropertyName("state")] public ViewerState State { get; set; } = new();
    [JsonPropertyName("stateHash")] public string StateHash { get; set; } = "";
    [JsonPropertyName("prompt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PromptFrame? Prompt { get; set; }
    [JsonPropertyName("winner")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Winner { get; set; }
    [JsonPropertyName("winReason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public byte? WinReason { get; set; }
    [JsonPropertyName("ended")] public bool Ended { get; set; }
    [JsonPropertyName("visualEvents")] public List<VisualEvent> VisualEvents { get; set; } = new();
}

public sealed class VisualEvent
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("code")] public uint Code { get; set; }
    [JsonPropertyName("player")] public byte Player { get; set; }
    [JsonPropertyName("location")] public VisualLocation Location { get; set; } = new();
    [JsonPropertyName("previous")] public VisualLocation Previous { get; set; } = new();
    [JsonPropertyName("current")] public VisualLocation Current { get; set; } = new();
    [JsonPropertyName("reason")] public uint Reason { get; set; }
    [JsonPropertyName("previousPosition")] public byte PreviousPosition { get; set; }
    [JsonPropertyName("currentPosition")] public byte CurrentPosition { get; set; }
    [JsonPropertyName("amount")] public uint Amount { get; set; }
    [JsonPropertyName("chainCount")] public uint ChainCount { get; set; }
    [JsonPropertyName("triggerController")] public byte TriggerController { get; set; }
    [JsonPropertyName("triggerLocation")] public byte TriggerLocation { get; set; }
    [JsonPropertyName("triggerSequence")] public uint TriggerSequence { get; set; }
    [JsonPropertyName("description")] public ulong Description { get; set; }
    [JsonPropertyName("messageType")] public byte MessageType { get; set; }
}

public sealed class VisualLocation
{
    [JsonPropertyName("controller")] public byte Controller { get; set; }
    [JsonPropertyName("location")] public uint Location { get; set; }
    [JsonPropertyName("sequence")] public uint Sequence { get; set; }
    [JsonPropertyName("position")] public uint Position { get; set; }
    public static VisualLocation From(LocInfoDto value) => new()
    {
        Controller = value.Controller, Location = value.Location, Sequence = value.Sequence, Position = value.Position
    };
}

public sealed class PromptFrame
{
    [JsonPropertyName("messageType")] public byte MessageType { get; set; }
    [JsonPropertyName("payloadBase64")] public string PayloadBase64 { get; set; } = "";
}

public sealed class ViewerState
{
    [JsonPropertyName("lifePoints")] public uint[] LifePoints { get; set; } = Array.Empty<uint>();
    [JsonPropertyName("deckCounts")] public uint[] DeckCounts { get; set; } = Array.Empty<uint>();
    [JsonPropertyName("cards")] public ViewerCard[] Cards { get; set; } = Array.Empty<ViewerCard>();
    [JsonPropertyName("turnNumber")] public int TurnNumber { get; set; }
    [JsonPropertyName("turnPlayer")] public byte TurnPlayer { get; set; }
    [JsonPropertyName("phase")] public ushort Phase { get; set; }
}

public sealed class ViewerCard
{
    [JsonPropertyName("code")] public uint Code { get; set; }
    [JsonPropertyName("controller")] public byte Controller { get; set; }
    [JsonPropertyName("owner")] public byte Owner { get; set; }
    [JsonPropertyName("location")] public uint Location { get; set; }
    [JsonPropertyName("sequence")] public uint Sequence { get; set; }
    [JsonPropertyName("position")] public uint Position { get; set; }
    [JsonPropertyName("isPublic")] public bool IsPublic { get; set; }
    [JsonPropertyName("attack")] public int Attack { get; set; }
    [JsonPropertyName("defense")] public int Defense { get; set; }
}

public sealed class WorkerErrorEvent
{
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}
