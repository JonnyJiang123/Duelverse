#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    public sealed class RemoteDuelConnection
    {
        public string Url { get; }
        public string PlayerId { get; }
        public string DisplayName { get; }
        public string DeckId { get; }
        public uint[] DeckMain { get; }
        public uint[] DeckExtra { get; }
        public string? RoomId { get; set; }
        public string? ReconnectToken { get; set; }
        public ulong LastRoomSequence { get; set; }

        public RemoteDuelConnection(string url,string playerId,string displayName,string deckId,
            uint[]? deckMain=null,uint[]? deckExtra=null)
        {
            if(string.IsNullOrWhiteSpace(url))throw new ArgumentException("A WebSocket URL is required.",nameof(url));
            if(string.IsNullOrWhiteSpace(playerId))throw new ArgumentException("A player ID is required.",nameof(playerId));
            if(string.IsNullOrWhiteSpace(displayName))throw new ArgumentException("A display name is required.",nameof(displayName));
            if(string.IsNullOrWhiteSpace(deckId))throw new ArgumentException("A deck ID is required.",nameof(deckId));
            Url=url;PlayerId=playerId;DisplayName=displayName;DeckId=deckId;
            DeckMain=(uint[])(deckMain?.Clone()??Array.Empty<uint>());
            DeckExtra=(uint[])(deckExtra?.Clone()??Array.Empty<uint>());
        }
        public RemoteDuelConnection ReconnectCopy()=>new RemoteDuelConnection(Url,PlayerId,DisplayName,DeckId,DeckMain,DeckExtra)
            {RoomId=RoomId,ReconnectToken=ReconnectToken,LastRoomSequence=LastRoomSequence};
    }

    [DataContract]
    internal sealed class ClientCommandWire
    {
        [DataMember(Name="schemaVersion")] public int SchemaVersion { get; set; }=1;
        [DataMember(Name="commandId")] public string CommandId { get; set; }="";
        [DataMember(Name="type")] public string Type { get; set; }="";
        [DataMember(Name="roomId",EmitDefaultValue=false)] public string RoomId { get; set; }="";
        [DataMember(Name="sequence")] public ulong Sequence { get; set; }
        [DataMember(Name="join",EmitDefaultValue=false)] public JoinRoomWire? Join { get; set; }
        [DataMember(Name="reconnect",EmitDefaultValue=false)] public ReconnectWire? Reconnect { get; set; }
        [DataMember(Name="response",EmitDefaultValue=false)] public SubmitResponseWire? Response { get; set; }
    }

    [DataContract] internal sealed class JoinRoomWire
    {
        [DataMember(Name="playerId")] public string PlayerId { get; set; }="";
        [DataMember(Name="displayName")] public string DisplayName { get; set; }="";
        [DataMember(Name="deckId")] public string DeckId { get; set; }="";
        [DataMember(Name="deck",EmitDefaultValue=false)] public DeckWire? Deck { get; set; }
    }

    [DataContract] internal sealed class DeckWire
    {
        [DataMember(Name="main")] public uint[] Main { get; set; }=Array.Empty<uint>();
        [DataMember(Name="extra")] public uint[] Extra { get; set; }=Array.Empty<uint>();
    }

    [DataContract] internal sealed class ReconnectWire
    {
        [DataMember(Name="playerId")] public string PlayerId { get; set; }="";
        [DataMember(Name="roomId")] public string RoomId { get; set; }="";
        [DataMember(Name="reconnectToken")] public string ReconnectToken { get; set; }="";
        [DataMember(Name="lastRoomSequence")] public ulong LastRoomSequence { get; set; }
    }

    [DataContract] internal sealed class SubmitResponseWire
    {
        [DataMember(Name="promptSequence")] public ulong PromptSequence { get; set; }
        [DataMember(Name="response")] public ResponseBytesWire Response { get; set; }=new ResponseBytesWire();
    }

    [DataContract] internal sealed class ResponseBytesWire
    {
        [DataMember(Name="kind")] public string Kind { get; set; }="bytes";
        [DataMember(Name="bytesBase64")] public string BytesBase64 { get; set; }="";
    }

    [DataContract] internal sealed class ServerEventBatchWire
    {
        [DataMember(Name="schemaVersion")] public int SchemaVersion { get; set; }
        [DataMember(Name="batchId")] public string BatchId { get; set; }="";
        [DataMember(Name="roomId")] public string RoomId { get; set; }="";
        [DataMember(Name="sequence")] public ulong Sequence { get; set; }
        [DataMember(Name="events")] public List<ServerEventWire> Events { get; set; }=new List<ServerEventWire>();
    }

    [DataContract] internal sealed class ServerEventWire
    {
        [DataMember(Name="type")] public string Type { get; set; }="";
        [DataMember(Name="room")] public RoomMatchedWire? Room { get; set; }
        [DataMember(Name="duelSnapshot")] public DuelSnapshotWire? DuelSnapshot { get; set; }
        [DataMember(Name="peerDisconnected")] public PeerDisconnectedWire? PeerDisconnected { get; set; }
        [DataMember(Name="protocolError")] public ProtocolErrorWire? ProtocolError { get; set; }
        [DataMember(Name="duelWorkerFailed")] public WorkerErrorWire? DuelWorkerFailed { get; set; }
    }

    [DataContract] internal sealed class RoomMatchedWire
    {
        [DataMember(Name="roomId")] public string RoomId { get; set; }="";
        [DataMember(Name="playerId")] public string PlayerId { get; set; }="";
        [DataMember(Name="seat")] public int Seat { get; set; }
        [DataMember(Name="reconnectToken")] public string ReconnectToken { get; set; }="";
    }

    [DataContract] internal sealed class DuelSnapshotWire
    {
        [DataMember(Name="playerId")] public string PlayerId { get; set; }="";
        [DataMember(Name="viewerSeat")] public int ViewerSeat { get; set; }
        [DataMember(Name="state")] public ViewerStateWire State { get; set; }=new ViewerStateWire();
        [DataMember(Name="stateHash")] public string StateHash { get; set; }="";
        [DataMember(Name="prompt")] public PromptFrameWire? Prompt { get; set; }
        [DataMember(Name="winner")] public int? Winner { get; set; }
        [DataMember(Name="winReason")] public byte? WinReason { get; set; }
        [DataMember(Name="ended")] public bool Ended { get; set; }
        [DataMember(Name="visualEvents")] public VisualEventWire[] VisualEvents { get; set; }=Array.Empty<VisualEventWire>();
    }

    [DataContract] internal sealed class CardLocationWire
    {
        [DataMember(Name="controller")] public byte Controller { get; set; }
        [DataMember(Name="location")] public uint Location { get; set; }
        [DataMember(Name="sequence")] public uint Sequence { get; set; }
        [DataMember(Name="position")] public uint Position { get; set; }
        public LocInfoDto ToLoc() => new LocInfoDto(Controller,checked((byte)Location),Sequence,Position);
    }

    [DataContract] internal sealed class VisualEventWire
    {
        [DataMember(Name="type")] public string Type { get; set; }="";
        [DataMember(Name="code")] public uint Code { get; set; }
        [DataMember(Name="player")] public byte Player { get; set; }
        [DataMember(Name="location")] public CardLocationWire Location { get; set; }=new CardLocationWire();
        [DataMember(Name="previous")] public CardLocationWire Previous { get; set; }=new CardLocationWire();
        [DataMember(Name="current")] public CardLocationWire Current { get; set; }=new CardLocationWire();
        [DataMember(Name="reason")] public uint Reason { get; set; }
        [DataMember(Name="previousPosition")] public byte PreviousPosition { get; set; }
        [DataMember(Name="currentPosition")] public byte CurrentPosition { get; set; }
        [DataMember(Name="amount")] public uint Amount { get; set; }
        [DataMember(Name="chainCount")] public uint ChainCount { get; set; }
        [DataMember(Name="triggerController")] public byte TriggerController { get; set; }
        [DataMember(Name="triggerLocation")] public byte TriggerLocation { get; set; }
        [DataMember(Name="triggerSequence")] public uint TriggerSequence { get; set; }
        [DataMember(Name="description")] public ulong Description { get; set; }
        [DataMember(Name="messageType")] public byte MessageType { get; set; }
    }

    [DataContract] internal sealed class ViewerStateWire
    {
        [DataMember(Name="lifePoints")] public uint[] LifePoints { get; set; }=Array.Empty<uint>();
        [DataMember(Name="deckCounts")] public uint[] DeckCounts { get; set; }=Array.Empty<uint>();
        [DataMember(Name="cards")] public ViewerCardWire[] Cards { get; set; }=Array.Empty<ViewerCardWire>();
        [DataMember(Name="turnNumber")] public int TurnNumber { get; set; }
        [DataMember(Name="turnPlayer")] public byte TurnPlayer { get; set; }
        [DataMember(Name="phase")] public ushort Phase { get; set; }
    }

    [DataContract] internal sealed class ViewerCardWire
    {
        [DataMember(Name="code")] public uint Code { get; set; }
        [DataMember(Name="controller")] public byte Controller { get; set; }
        [DataMember(Name="owner")] public byte Owner { get; set; }
        [DataMember(Name="location")] public uint Location { get; set; }
        [DataMember(Name="sequence")] public uint Sequence { get; set; }
        [DataMember(Name="position")] public uint Position { get; set; }
        [DataMember(Name="isPublic")] public bool IsPublic { get; set; }
        [DataMember(Name="attack")] public int Attack { get; set; }
        [DataMember(Name="defense")] public int Defense { get; set; }
    }

    [DataContract] internal sealed class PeerDisconnectedWire
    {
        [DataMember(Name="playerId")] public string PlayerId { get; set; }="";
    }

    [DataContract] internal sealed class ProtocolErrorWire
    {
        [DataMember(Name="code")] public string Code { get; set; }="";
        [DataMember(Name="message")] public string Message { get; set; }="";
        [DataMember(Name="retryable")] public bool Retryable { get; set; }
    }

    [DataContract] internal sealed class WorkerErrorWire
    {
        [DataMember(Name="code")] public string Code { get; set; }="";
        [DataMember(Name="message")] public string Message { get; set; }="";
    }

    [DataContract] internal sealed class PromptFrameWire
    {
        [DataMember(Name="messageType")] public byte MessageType { get; set; }
        [DataMember(Name="payloadBase64")] public string PayloadBase64 { get; set; }="";
        public RawOcgFrame ToFrame()=>new RawOcgFrame(MessageType,Convert.FromBase64String(PayloadBase64));
    }

    internal static class RemoteDuelWireConversion
    {
        public static DuelEvent? ToEvent(VisualEventWire? wire)
        {
            if(wire==null)return null;
            return wire.Type switch
            {
                "draw" => new DrawEvent(wire.Player,new[]{new DrawnCard(wire.Code,0)}),
                "move" => new MoveEvent(wire.Code,wire.Previous.ToLoc(),wire.Current.ToLoc(),wire.Reason),
                "position" => new PositionChangeEvent(wire.Code,wire.Location.Controller,
                    checked((byte)wire.Location.Location),checked((byte)wire.Location.Sequence),
                    wire.PreviousPosition,wire.CurrentPosition),
                "card_location" => new CardLocationEvent(wire.MessageType,wire.Code,wire.Location.ToLoc()),
                "shuffle_deck" => new ShuffleDeckEvent(wire.Player),
                "shuffle_cards" => new ShuffleCardsEvent(wire.MessageType,wire.Player,Array.Empty<uint>()),
                "attack" => new AttackEvent(wire.Location.ToLoc(),wire.Current.ToLoc()),
                "chain" => new ChainingEvent(wire.Code,wire.Location.ToLoc(),wire.TriggerController,
                    wire.TriggerLocation,wire.TriggerSequence,wire.Description,wire.ChainCount),
                "empty" => new EmptyEvent(wire.MessageType),
                "damage" => new DamageEvent(wire.Player,wire.Amount),
                "win" => new WinEvent(wire.Player,checked((byte)wire.Amount)),
                _ => null
            };
        }

        public static AuthoritativeDuelState ToState(ViewerStateWire wire)
        {
            if(wire.LifePoints.Length!=2 || wire.DeckCounts.Length!=2)
                throw new InvalidOperationException("Remote state must contain exactly two teams.");
            return new AuthoritativeDuelState(wire.LifePoints,wire.DeckCounts,
                wire.Cards.Select(card=>new DuelCardState(card.Code,card.Controller,card.Owner,card.Location,
                    card.Sequence,card.Position,card.IsPublic,card.Attack,card.Defense)),
                wire.TurnNumber,wire.TurnPlayer,wire.Phase);
        }
    }
}
