package gateway

import (
	"testing"
	"time"

	"duelverse/server/proto"
)

func TestReconnectRestoresSeatAndMissedViewerFrames(t *testing.T) {
	matcher := newRoomMatcherWithGrace(time.Hour)
	var firstFrames []proto.ServerEventBatch
	var secondFrames []proto.ServerEventBatch
	first := &roomMember{
		playerID:    "player-a",
		displayName: "Player A",
		deckID:      "astral_dragon",
		send:        func(batch proto.ServerEventBatch) error { firstFrames = append(firstFrames, batch); return nil },
	}
	second := &roomMember{
		playerID:    "player-b",
		displayName: "Player B",
		deckID:      "shadow_mage",
		send:        func(batch proto.ServerEventBatch) error { secondFrames = append(secondFrames, batch); return nil },
	}
	if err := matcher.join(first, ""); err != nil {
		t.Fatal(err)
	}
	if err := matcher.join(second, ""); err != nil {
		t.Fatal(err)
	}

	snapshot := proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       "snapshot-1",
		RoomID:        "room-test",
		Sequence:      7,
		Events: []proto.ServerEvent{{
			Type: proto.EventDuelSnapshot,
			DuelSnapshot: &proto.DuelSnapshotEvent{
				PlayerID:   "player-a",
				ViewerSeat: 0,
				State:      []byte(`{"lifePoints":[8000,8000],"deckCounts":[15,15],"cards":[]}`),
				StateHash:  "hash",
			},
		}},
	}
	roomID := secondFrames[0].Events[0].Room.RoomID
	snapshot.RoomID = roomID
	if !matcher.sendToViewer(roomID, "player-a", 0, snapshot) {
		t.Fatal("connected viewer did not receive snapshot")
	}
	matcher.leave(first)
	if first.connected {
		t.Fatal("disconnected member remained connected")
	}

	replacement := &roomMember{
		send: func(batch proto.ServerEventBatch) error {
			firstFrames = append(firstFrames, batch)
			return nil
		},
	}
	missed, err := matcher.reconnect(replacement, proto.ReconnectRequest{
		PlayerID:         "player-a",
		RoomID:           roomID,
		ReconnectToken:   first.token,
		LastRoomSequence: 6,
	})
	if err != nil {
		t.Fatal(err)
	}
	if replacement.seat != 0 || replacement.playerID != "player-a" || !replacement.connected {
		t.Fatalf("reconnect did not restore member: %+v", replacement)
	}
	if len(missed) != 1 || missed[0].BatchID != "snapshot-1" {
		t.Fatalf("missed frames = %+v", missed)
	}
}
