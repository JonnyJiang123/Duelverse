package gateway

import (
	"encoding/json"
	"errors"
	"fmt"
	"log"
	"net/http"
	"sync"
	"sync/atomic"
	"time"

	"github.com/gorilla/websocket"

	"duelverse/server/proto"
)

const (
	writeTimeout = 10 * time.Second
	// Mobile clients can legitimately idle for the full 120s reconnect grace
	// while the peer backgrounds or switches networks. Keep pings frequent
	// enough for NAT and allow two missed pongs before closing the socket.
	pongTimeout  = 150 * time.Second
	pingInterval = 30 * time.Second
)

type Server struct {
	matcher    *roomMatcher
	workers    *workerSupervisor
	upgrader   websocket.Upgrader
	batchIndex atomic.Uint64
}

type Options struct {
	Worker         WorkerOptions
	ReconnectGrace time.Duration
}

type client struct {
	connection   *websocket.Conn
	writeMu      sync.Mutex
	member       *roomMember
	lastSequence uint64
}

func NewServer() *Server {
	return NewServerWithOptions(Options{})
}

func NewServerWithOptions(options Options) *Server {
	server := &Server{
		matcher: newRoomMatcher(),
		upgrader: websocket.Upgrader{
			ReadBufferSize:  4096,
			WriteBufferSize: 4096,
		},
	}
	server.workers = newWorkerSupervisor(
		options.Worker,
		server.handleWorkerBatch,
		server.handleWorkerFailure,
	)
	server.matcher.onMatched = server.startWorker
	server.matcher.onRoomEmpty = server.workers.stopRoom
	if options.ReconnectGrace > 0 {
		server.matcher.reconnectGrace = options.ReconnectGrace
	}
	return server
}

func (s *Server) Routes() http.Handler {
	mux := http.NewServeMux()
	mux.HandleFunc("GET /healthz", func(writer http.ResponseWriter, _ *http.Request) {
		writer.Header().Set("Content-Type", "application/json")
		_ = json.NewEncoder(writer).Encode(map[string]any{
			"schemaVersion": proto.SchemaVersion,
			"status":        "ok",
		})
	})
	mux.HandleFunc("GET /ws", s.handleWebSocket)
	return mux
}

func (s *Server) handleWebSocket(writer http.ResponseWriter, request *http.Request) {
	connection, err := s.upgrader.Upgrade(writer, request, nil)
	if err != nil {
		log.Printf("websocket upgrade failed: %v", err)
		return
	}
	connection.SetReadLimit(proto.MaxMessageBytes)
	client := &client{
		connection: connection,
	}
	client.member = &roomMember{seat: -1, send: client.send}
	done := make(chan struct{})
	keepAliveStopped := make(chan struct{})
	go func() {
		defer close(keepAliveStopped)
		client.keepAlive(done)
	}()
	defer func() {
		close(done)
		<-keepAliveStopped
		s.close(client)
	}()

	_ = connection.SetReadDeadline(time.Now().Add(pongTimeout))
	connection.SetPongHandler(func(string) error {
		return connection.SetReadDeadline(time.Now().Add(pongTimeout))
	})

	s.readLoop(client)
}

func (s *Server) readLoop(current *client) {
	for {
		command, err := readCommand(current.connection)
		if err != nil {
			return
		}
		if err := current.validateSequence(command.Sequence); err != nil {
			s.sendError(current, command.CommandID, "invalid_sequence", err.Error(), false)
			continue
		}
		if err := command.Validate(); err != nil {
			s.sendError(current, command.CommandID, "invalid_command", err.Error(), false)
			continue
		}
		s.handleCommand(current, command)
	}
}

func (s *Server) handleCommand(current *client, command proto.ClientCommand) {
	switch command.Type {
	case proto.CommandJoinRoom:
		current.member.playerID = command.Join.PlayerID
		current.member.displayName = command.Join.DisplayName
		current.member.deckID = command.Join.DeckID
		current.member.deck = command.Join.Deck
		if err := s.matcher.join(current.member, command.RoomID); err != nil {
			code := "join_failed"
			if errors.Is(err, errRoomFull) {
				code = "room_full"
			} else if errors.Is(err, errAlreadyJoined) {
				code = "already_joined"
			}
			s.sendError(current, command.CommandID, code, err.Error(), false)
		}
	case proto.CommandSubmitResponse:
		if roomID, ok := s.matcher.roomForMember(current.member); ok && s.workers.hasRoom(roomID) {
			workerSequence, found := s.matcher.workerSequenceForServer(
				roomID,
				command.Response.PromptSequence,
			)
			if !found {
				s.sendError(current, command.CommandID, "stale_prompt", "prompt sequence is unknown or expired", true)
				return
			}
			log.Printf("submit room=%s seat=%d promptSeq=%d workerSeq=%d", roomID, current.member.seat, command.Response.PromptSequence, workerSequence)
			if err := s.workers.submit(
				roomID,
				current.member.seat,
				workerSequence,
				command.CommandID,
				command.Response.Response,
			); err != nil {
				s.sendError(current, command.CommandID, "worker_unavailable", err.Error(), true)
			}
			return
		}
		if err := s.matcher.accept(current.member, command); err != nil {
			s.sendError(current, command.CommandID, "not_in_room", err.Error(), true)
		}
	case proto.CommandClientPing:
		s.send(current, proto.ServerEventBatch{
			SchemaVersion: proto.SchemaVersion,
			BatchID:       fmt.Sprintf("pong-%d", s.batchIndex.Add(1)),
			AckCommandID:  command.CommandID,
			Events: []proto.ServerEvent{{
				Type: proto.EventServerPong,
				Pong: &proto.PongEvent{ClientSequence: command.Sequence},
			}},
		})
	case proto.CommandReconnect:
		batches, err := s.matcher.reconnect(current.member, *command.Reconnect)
		if err != nil {
			// A client can race its own dead socket: the gateway may not yet
			// have processed the disconnect when the reconnect arrives. Keep
			// this retryable so the client backs off and tries again instead
			// of tearing down the duel.
			s.sendError(current, command.CommandID, "reconnect_failed", err.Error(), true)
			return
		}
		for _, batch := range batches {
			s.send(current, batch)
		}
		if err := s.workers.resync(command.RoomID); err != nil {
			log.Printf("worker resync failed for room %s: %v", command.RoomID, err)
		}
	}
}

func (s *Server) startWorker(roomID string, players []proto.RoomPlayer) {
	if err := s.workers.startRoom(roomID, players); err != nil {
		s.matcher.sendRoomError(roomID, "worker_start_failed", err.Error())
	}
}

func (s *Server) handleWorkerBatch(batch proto.ServerEventBatch) {
	for _, event := range batch.Events {
		if event.WorkerError != nil {
			s.matcher.sendRoomError(batch.RoomID, event.WorkerError.Code, event.WorkerError.Message)
			continue
		}
		if event.DuelSnapshot == nil {
			continue
		}
		snapshot := event.DuelSnapshot
		serverSequence, ok := s.matcher.mapWorkerSequence(batch.RoomID, batch.Sequence)
		if !ok {
			return
		}
		log.Printf("worker snapshot room=%s player=%s seat=%d prompt=%v workerSeq=%d serverSeq=%d",
			batch.RoomID, snapshot.PlayerID, snapshot.ViewerSeat, snapshot.Prompt != nil, batch.Sequence, serverSequence)
		viewerBatch := batch
		viewerBatch.Sequence = serverSequence
		viewerBatch.Events = []proto.ServerEvent{event}
		_ = s.matcher.sendToViewer(
			batch.RoomID,
			snapshot.PlayerID,
			snapshot.ViewerSeat,
			viewerBatch,
		)
	}
}

func (s *Server) handleWorkerFailure(roomID, code, message string) {
	s.matcher.sendRoomError(roomID, code, message)
}

func (s *Server) close(current *client) {
	s.matcher.leave(current.member)
	_ = current.connection.WriteControl(
		websocket.CloseMessage,
		websocket.FormatCloseMessage(websocket.CloseNormalClosure, "bye"),
		time.Now().Add(time.Second),
	)
	_ = current.connection.Close()
}

func (s *Server) sendError(
	current *client,
	commandID string,
	code string,
	message string,
	retryable bool,
) {
	s.send(current, proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       fmt.Sprintf("error-%d", s.batchIndex.Add(1)),
		AckCommandID:  commandID,
		Events: []proto.ServerEvent{{
			Type: proto.EventProtocolError,
			ProtocolError: &proto.ProtocolError{
				Code:      code,
				Message:   message,
				Retryable: retryable,
			},
		}},
	})
}

func (s *Server) send(current *client, batch proto.ServerEventBatch) {
	if err := current.send(batch); err != nil {
		log.Printf("websocket write failed: %v", err)
	}
}

func (s *Server) Close() {
	s.workers.stopAll()
}

func (current *client) send(batch proto.ServerEventBatch) error {
	current.writeMu.Lock()
	defer current.writeMu.Unlock()
	_ = current.connection.SetWriteDeadline(time.Now().Add(writeTimeout))
	return current.connection.WriteJSON(batch)
}

func (current *client) keepAlive(done <-chan struct{}) {
	ticker := time.NewTicker(pingInterval)
	defer ticker.Stop()
	for {
		select {
		case <-done:
			return
		case <-ticker.C:
			current.writeMu.Lock()
			_ = current.connection.SetWriteDeadline(time.Now().Add(writeTimeout))
			err := current.connection.WriteControl(
				websocket.PingMessage,
				[]byte("duelverse"),
				time.Now().Add(writeTimeout),
			)
			current.writeMu.Unlock()
			if err != nil {
				log.Printf("websocket ping failed: %v", err)
				return
			}
		}
	}
}

func (current *client) validateSequence(sequence uint64) error {
	if sequence <= current.lastSequence {
		return fmt.Errorf("sequence %d must be greater than %d", sequence, current.lastSequence)
	}
	current.lastSequence = sequence
	return nil
}

func readCommand(connection *websocket.Conn) (proto.ClientCommand, error) {
	var command proto.ClientCommand
	messageType, payload, err := connection.ReadMessage()
	if err != nil {
		return command, err
	}
	if messageType != websocket.TextMessage {
		return command, fmt.Errorf("expected text message, got type %d", messageType)
	}
	if err := json.Unmarshal(payload, &command); err != nil {
		return command, fmt.Errorf("decode client command: %w", err)
	}
	return command, nil
}
