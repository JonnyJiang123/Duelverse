package gateway_test

import (
	"encoding/json"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/gorilla/websocket"

	"duelverse/server/gateway"
	"duelverse/server/proto"
)

func TestTwoClientsJoinSameRoom(t *testing.T) {
	httpServer := httptest.NewServer(gateway.NewServer().Routes())
	defer httpServer.Close()

	websocketURL := "ws" + strings.TrimPrefix(httpServer.URL, "http") + "/ws"
	first := dial(t, websocketURL)
	defer first.Close()
	second := dial(t, websocketURL)
	defer second.Close()

	writeJoin(t, first, "player-a", "A", 1)
	waiting := readBatch(t, first)
	if waiting.Events[0].Type != proto.EventMatchmakingWaiting {
		t.Fatalf("first event type = %s, want %s", waiting.Events[0].Type, proto.EventMatchmakingWaiting)
	}

	writeJoin(t, second, "player-b", "B", 1)
	firstMatched := readBatch(t, first)
	secondMatched := readBatch(t, second)
	firstRoom := firstMatched.Events[0].Room
	secondRoom := secondMatched.Events[0].Room

	if firstRoom == nil || secondRoom == nil {
		t.Fatal("room_matched payload missing")
	}
	if firstRoom.RoomID == "" || firstRoom.RoomID != secondRoom.RoomID {
		t.Fatalf("room ids differ: %q and %q", firstRoom.RoomID, secondRoom.RoomID)
	}
	if firstRoom.Seat == secondRoom.Seat {
		t.Fatalf("expected distinct seats, both got %d", firstRoom.Seat)
	}
	if firstRoom.ReconnectToken == "" || secondRoom.ReconnectToken == "" {
		t.Fatal("reconnect tokens must be issued")
	}
	if firstRoom.ReconnectToken == secondRoom.ReconnectToken {
		t.Fatal("reconnect tokens must differ")
	}
	if len(firstRoom.Players) != 2 || len(secondRoom.Players) != 2 {
		t.Fatalf("expected two players, got %d and %d", len(firstRoom.Players), len(secondRoom.Players))
	}

	writeCommand(t, first, proto.ClientCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     "response-1",
		Type:          proto.CommandSubmitResponse,
		RoomID:        firstRoom.RoomID,
		Sequence:      2,
		Response: &proto.SubmitResponse{
			PromptSequence: 1,
			Response:       json.RawMessage(`{"kind":"pass"}`),
		},
	})
	for _, connection := range []*websocket.Conn{first, second} {
		accepted := readBatch(t, connection)
		if accepted.RoomID != firstRoom.RoomID || accepted.Events[0].Type != proto.EventCommandAccepted {
			t.Fatalf("unexpected accepted batch: %+v", accepted)
		}
	}
}

func dial(t *testing.T, url string) *websocket.Conn {
	t.Helper()
	connection, response, err := websocket.DefaultDialer.Dial(url, nil)
	if err != nil {
		if response != nil {
			t.Fatalf("dial websocket: %v (status %s)", err, response.Status)
		}
		t.Fatalf("dial websocket: %v", err)
	}
	return connection
}

func writeJoin(
	t *testing.T,
	connection *websocket.Conn,
	playerID string,
	displayName string,
	sequence uint64,
) {
	t.Helper()
	writeCommand(t, connection, proto.ClientCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     "join-" + playerID,
		Type:          proto.CommandJoinRoom,
		Sequence:      sequence,
		Join: &proto.JoinRoomRequest{
			PlayerID:    playerID,
			DisplayName: displayName,
			DeckID:      "astral_dragon",
		},
	})
}

func writeCommand(t *testing.T, connection *websocket.Conn, command proto.ClientCommand) {
	t.Helper()
	if err := connection.WriteJSON(command); err != nil {
		t.Fatalf("write command: %v", err)
	}
}

func readBatch(t *testing.T, connection *websocket.Conn) proto.ServerEventBatch {
	t.Helper()
	_ = connection.SetReadDeadline(time.Now().Add(3 * time.Second))
	var batch proto.ServerEventBatch
	if err := connection.ReadJSON(&batch); err != nil {
		t.Fatalf("read batch: %v", err)
	}
	if batch.SchemaVersion != proto.SchemaVersion || len(batch.Events) == 0 {
		t.Fatalf("invalid batch: %+v", batch)
	}
	return batch
}
