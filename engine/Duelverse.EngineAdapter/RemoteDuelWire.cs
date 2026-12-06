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
        public string? RoomId { get; set; }
        public string? ReconnectToken { get; set; }
        public ulong LastRoomSequence { get; set; }

        public RemoteDuelConnection(string url,string playerId,string displayName,string deckId)
        {
            if(string.IsNullOrWhiteSpace(url))throw new ArgumentException("A WebSocket URL is required.",nameof(url));
            if(string.IsNullOrWhiteSpace(playerId))throw new ArgumentException("A player ID is required.",nameof(playerId));
            if(string.IsNullOrWhiteSpace(displayName))throw new ArgumentException("A display name is required.",nameof(displayName));
            if(string.IsNullOrWhiteSpace(deckId))throw new ArgumentException("A deck ID is required.",nameof(deckId));
            Url=url;PlayerId=playerId;DisplayName=displayName;DeckId=deckId;
        }
        public RemoteDuelConnection ReconnectCopy()=>new RemoteDuelConnection(Url,PlayerId,DisplayName,DeckId)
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
