package main

import (
	"encoding/json"
	"flag"
	"fmt"
	"log"
	"time"

	"github.com/gorilla/websocket"

	"duelverse/server/proto"
)

func main() {
	url := flag.String("url", "ws://127.0.0.1:8080/ws", "gateway WebSocket URL")
	playerID := flag.String("player", "", "unique player ID")
	displayName := flag.String("name", "", "display name")
	roomID := flag.String("room", "", "optional room ID")
	watchDuel := flag.Bool("watch-duel", false, "wait for the first authority-filtered duel snapshot")
	holdAfterSnapshot := flag.Duration("hold-after-snapshot", 0, "keep the connection open after the first filtered snapshot")
	flag.Parse()

	if *playerID == "" {
		log.Fatal("-player is required")
	}
	if *displayName == "" {
		*displayName = *playerID
	}

	connection, _, err := websocket.DefaultDialer.Dial(*url, nil)
	if err != nil {
		log.Fatal(err)
	}
	defer func() {
		_ = connection.WriteControl(
			websocket.CloseMessage,
			websocket.FormatCloseMessage(websocket.CloseNormalClosure, "matched"),
			time.Now().Add(time.Second),
		)
		_ = connection.Close()
	}()

	command := proto.ClientCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     "join-" + *playerID,
		Type:          proto.CommandJoinRoom,
		RoomID:        *roomID,
		Sequence:      1,
		Join: &proto.JoinRoomRequest{
			PlayerID:    *playerID,
			DisplayName: *displayName,
			DeckID:      "astral_dragon",
		},
	}
	if err := connection.WriteJSON(command); err != nil {
		log.Fatal(err)
	}

	_ = connection.SetReadDeadline(time.Now().Add(30 * time.Second))
	for {
		var batch proto.ServerEventBatch
		if err := connection.ReadJSON(&batch); err != nil {
			log.Fatal(err)
		}
		for _, event := range batch.Events {
			switch event.Type {
			case proto.EventMatchmakingWaiting:
				fmt.Printf("T51_WAITING player=%s room=%s\n", *playerID, batch.RoomID)
			case proto.EventRoomMatched:
				if event.Room == nil {
					log.Fatal("room_matched payload missing")
				}
				fmt.Printf(
					"T51_MATCH_OK player=%s seat=%d room=%s peers=%d\n",
					*playerID,
					event.Room.Seat,
					event.Room.RoomID,
					len(event.Room.Players),
				)
				if !*watchDuel {
					return
				}
			case proto.EventDuelSnapshot:
				if event.DuelSnapshot == nil {
					log.Fatal("duel_snapshot payload missing")
				}
				var state viewerState
				if err := json.Unmarshal(event.DuelSnapshot.State, &state); err != nil {
					log.Fatalf("decode duel state: %v", err)
				}
				hidden := 0
				for _, card := range state.Cards {
					opponentHand := card.Controller != byte(event.DuelSnapshot.ViewerSeat) &&
						card.Location == 2 && card.Code != 0
					opponentSet := card.Controller != byte(event.DuelSnapshot.ViewerSeat) &&
						(card.Location == 4 || card.Location == 8 || card.Location == 64) &&
						(card.Position&0xA) != 0 && card.Code != 0
					if opponentHand || opponentSet {
						hidden++
					}
				}
				if hidden != 0 {
					log.Fatalf("received %d hidden opponent card codes", hidden)
				}
				prompt := "no"
				if len(event.DuelSnapshot.Prompt) != 0 {
					prompt = "yes"
				}
				fmt.Printf(
					"T52_FOG_OK player=%s seat=%d sequence=%d prompt=%s stateHash=%s\n",
					event.DuelSnapshot.PlayerID,
					event.DuelSnapshot.ViewerSeat,
					batch.Sequence,
					prompt,
					event.DuelSnapshot.StateHash,
				)
				if *holdAfterSnapshot > 0 {
					time.Sleep(*holdAfterSnapshot)
				}
				return
			case proto.EventProtocolError:
				log.Fatalf("gateway error: %+v", event.ProtocolError)
			case proto.EventDuelWorkerFailed:
				log.Fatalf("duel worker failed: %+v", event.DuelWorkerFailed)
			}
		}
	}
}

type viewerState struct {
	Cards []viewerCard `json:"cards"`
}

type viewerCard struct {
	Code       uint32 `json:"code"`
	Controller byte   `json:"controller"`
	Location   uint32 `json:"location"`
	Position   uint32 `json:"position"`
}
