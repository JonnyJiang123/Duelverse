package proto

import (
	"encoding/json"
	"errors"
	"fmt"
	"strings"
)

const (
	SchemaVersion   = 1
	MaxMessageBytes = 1 << 20
)

type ClientCommandType string

const (
	CommandJoinRoom       ClientCommandType = "join_room"
	CommandSubmitResponse ClientCommandType = "submit_response"
	CommandReconnect      ClientCommandType = "reconnect"
	CommandClientPing     ClientCommandType = "client_ping"
)

type ServerEventType string

const (
	EventMatchmakingWaiting ServerEventType = "matchmaking_waiting"
	EventRoomMatched        ServerEventType = "room_matched"
	EventCommandAccepted    ServerEventType = "command_accepted"
	EventPeerDisconnected   ServerEventType = "peer_disconnected"
	EventDuelSnapshot       ServerEventType = "duel_snapshot"
	EventWorkerError        ServerEventType = "worker_error"
	EventDuelWorkerFailed   ServerEventType = "duel_worker_failed"
	EventServerPong         ServerEventType = "server_pong"
	EventProtocolError      ServerEventType = "protocol_error"
)

type ClientCommand struct {
	SchemaVersion int               `json:"schemaVersion"`
	CommandID     string            `json:"commandId"`
	Type          ClientCommandType `json:"type"`
	RoomID        string            `json:"roomId,omitempty"`
	Sequence      uint64            `json:"sequence"`
	Join          *JoinRoomRequest  `json:"join,omitempty"`
	Reconnect     *ReconnectRequest `json:"reconnect,omitempty"`
	Response      *SubmitResponse   `json:"response,omitempty"`
}

type JoinRoomRequest struct {
	PlayerID    string `json:"playerId"`
	DisplayName string `json:"displayName"`
	DeckID      string `json:"deckId"`
	Deck        *DeckPayload `json:"deck,omitempty"`
}

type DeckPayload struct {
	Main  []uint32 `json:"main"`
	Extra []uint32 `json:"extra"`
}

type ReconnectRequest struct {
	PlayerID         string `json:"playerId"`
	RoomID           string `json:"roomId"`
	ReconnectToken   string `json:"reconnectToken"`
	LastRoomSequence uint64 `json:"lastRoomSequence"`
}

type SubmitResponse struct {
	PromptSequence uint64          `json:"promptSequence"`
	Response       json.RawMessage `json:"response"`
}

type ServerEventBatch struct {
	SchemaVersion int           `json:"schemaVersion"`
	BatchID       string        `json:"batchId"`
	RoomID        string        `json:"roomId,omitempty"`
	Sequence      uint64        `json:"sequence"`
	AckCommandID  string        `json:"ackCommandId,omitempty"`
	Events        []ServerEvent `json:"events"`
}

type ServerEvent struct {
	Type             ServerEventType          `json:"type"`
	Matchmaking      *MatchmakingWaitingEvent `json:"matchmaking,omitempty"`
	Room             *RoomMatchedEvent        `json:"room,omitempty"`
	Accepted         *CommandAcceptedEvent    `json:"accepted,omitempty"`
	PeerDisconnected *PeerDisconnectedEvent   `json:"peerDisconnected,omitempty"`
	DuelSnapshot     *DuelSnapshotEvent       `json:"duelSnapshot,omitempty"`
	WorkerError      *WorkerCommandError      `json:"workerError,omitempty"`
	DuelWorkerFailed *DuelWorkerFailedEvent   `json:"duelWorkerFailed,omitempty"`
	Pong             *PongEvent               `json:"pong,omitempty"`
	ProtocolError    *ProtocolError           `json:"protocolError,omitempty"`
}

type MatchmakingWaitingEvent struct {
	PlayerID string `json:"playerId"`
	RoomID   string `json:"roomId,omitempty"`
}

type RoomMatchedEvent struct {
	RoomID         string       `json:"roomId"`
	PlayerID       string       `json:"playerId"`
	Seat           int          `json:"seat"`
	ReconnectToken string       `json:"reconnectToken"`
	Players        []RoomPlayer `json:"players"`
}

type RoomPlayer struct {
	PlayerID    string `json:"playerId"`
	DisplayName string `json:"displayName"`
	DeckID      string `json:"deckId"`
	Seat        int    `json:"seat"`
	Deck        *DeckPayload `json:"deck,omitempty"`
}

type CommandAcceptedEvent struct {
	CommandID string `json:"commandId"`
}

type PeerDisconnectedEvent struct {
	PlayerID string `json:"playerId"`
}

type DuelSnapshotEvent struct {
	PlayerID   string          `json:"playerId"`
	ViewerSeat int             `json:"viewerSeat"`
	State      json.RawMessage `json:"state"`
	VisualEvents json.RawMessage `json:"visualEvents,omitempty"`
	StateHash  string          `json:"stateHash"`
	Prompt     json.RawMessage `json:"prompt,omitempty"`
	Winner     *int            `json:"winner,omitempty"`
	WinReason  *uint8          `json:"winReason,omitempty"`
	Ended      bool            `json:"ended"`
}

type DuelWorkerFailedEvent struct {
	Code    string `json:"code"`
	Message string `json:"message"`
}

type WorkerCommandError struct {
	Code    string `json:"code"`
	Message string `json:"message"`
}

type PongEvent struct {
	ClientSequence uint64 `json:"clientSequence"`
}

type ProtocolError struct {
	Code      string `json:"code"`
	Message   string `json:"message"`
	Retryable bool   `json:"retryable"`
}

func (command ClientCommand) Validate() error {
	if command.SchemaVersion != SchemaVersion {
		return fmt.Errorf("schemaVersion must be %d", SchemaVersion)
	}
	if strings.TrimSpace(command.CommandID) == "" {
		return errors.New("commandId is required")
	}
	if command.Sequence == 0 {
		return errors.New("sequence must be greater than zero")
	}

	switch command.Type {
	case CommandJoinRoom:
		if command.Join == nil {
			return errors.New("join is required for join_room")
		}
		if err := command.Join.validate(); err != nil {
			return err
		}
	case CommandSubmitResponse:
		if strings.TrimSpace(command.RoomID) == "" {
			return errors.New("roomId is required for submit_response")
		}
		if command.Response == nil || command.Response.PromptSequence == 0 {
			return errors.New("response and response.promptSequence are required")
		}
		if len(command.Response.Response) == 0 || !json.Valid(command.Response.Response) {
			return errors.New("response.response must be valid JSON")
		}
	case CommandReconnect:
		if command.Reconnect == nil {
			return errors.New("reconnect is required for reconnect")
		}
		if strings.TrimSpace(command.Reconnect.PlayerID) == "" ||
			strings.TrimSpace(command.Reconnect.RoomID) == "" ||
			strings.TrimSpace(command.Reconnect.ReconnectToken) == "" {
			return errors.New("reconnect playerId, roomId and reconnectToken are required")
		}
		if command.RoomID != "" && command.RoomID != command.Reconnect.RoomID {
			return errors.New("roomId must match reconnect.roomId")
		}
	case CommandClientPing:
	default:
		return fmt.Errorf("unsupported command type %q", command.Type)
	}
	return nil
}

func (request JoinRoomRequest) validate() error {
	if strings.TrimSpace(request.PlayerID) == "" {
		return errors.New("join.playerId is required")
	}
	if len(request.PlayerID) > 128 {
		return errors.New("join.playerId is too long")
	}
	if strings.TrimSpace(request.DisplayName) == "" {
		return errors.New("join.displayName is required")
	}
	if len(request.DisplayName) > 64 {
		return errors.New("join.displayName is too long")
	}
	if strings.TrimSpace(request.DeckID) == "" {
		return errors.New("join.deckId is required")
	}
	if len(request.DeckID) > 128 {
		return errors.New("join.deckId is too long")
	}
	return nil
}
