package proto

import (
	"encoding/json"
	"strings"
	"testing"
)

func TestClientCommandValidation(t *testing.T) {
	valid := ClientCommand{
		SchemaVersion: SchemaVersion,
		CommandID:     "cmd-1",
		Type:          CommandJoinRoom,
		Sequence:      1,
		Join: &JoinRoomRequest{
			PlayerID:    "player-a",
			DisplayName: "Player A",
			DeckID:      "astral_dragon",
		},
	}
	if err := valid.Validate(); err != nil {
		t.Fatalf("valid command rejected: %v", err)
	}

	tests := []struct {
		name    string
		mutate  func(*ClientCommand)
		wantErr string
	}{
		{
			name:    "schema version",
			mutate:  func(c *ClientCommand) { c.SchemaVersion = 2 },
			wantErr: "schemaVersion",
		},
		{
			name:    "command id",
			mutate:  func(c *ClientCommand) { c.CommandID = " " },
			wantErr: "commandId",
		},
		{
			name:    "join payload",
			mutate:  func(c *ClientCommand) { c.Join = nil },
			wantErr: "join is required",
		},
		{
			name:    "zero sequence",
			mutate:  func(c *ClientCommand) { c.Sequence = 0 },
			wantErr: "sequence",
		},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			copy := valid
			test.mutate(&copy)
			err := copy.Validate()
			if err == nil || !strings.Contains(err.Error(), test.wantErr) {
				t.Fatalf("Validate() error = %v, want containing %q", err, test.wantErr)
			}
		})
	}
}

func TestEventBatchJSONUsesCamelCase(t *testing.T) {
	batch := ServerEventBatch{
		SchemaVersion: SchemaVersion,
		BatchID:       "batch-1",
		RoomID:        "room-1",
		Sequence:      1,
		AckCommandID:  "cmd-1",
		Events: []ServerEvent{
			{
				Type: EventRoomMatched,
				Room: &RoomMatchedEvent{
					RoomID:         "room-1",
					PlayerID:       "player-a",
					Seat:           0,
					ReconnectToken: "token",
				},
			},
		},
	}
	data, err := json.Marshal(batch)
	if err != nil {
		t.Fatal(err)
	}
	encoded := string(data)
	for _, key := range []string{
		`"schemaVersion":1`,
		`"batchId":"batch-1"`,
		`"roomId":"room-1"`,
		`"ackCommandId":"cmd-1"`,
	} {
		if !strings.Contains(encoded, key) {
			t.Fatalf("encoded batch %s does not contain %s", encoded, key)
		}
	}
}
