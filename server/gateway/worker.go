package gateway

import (
	"bufio"
	"crypto/sha256"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log"
	"os"
	"os/exec"
	"sync"
	"sync/atomic"
	"time"

	"duelverse/server/proto"
)

type WorkerOptions struct {
	Binary        string
	ContentRoot   string
	SharedScripts string
	TestMode      bool
	TestSetCard   *WorkerTestSetCard
}

type WorkerTestSetCard struct {
	Team     uint8  `json:"team"`
	Code     uint32 `json:"code"`
	Location uint32 `json:"location"`
	Sequence uint32 `json:"sequence"`
	Position uint32 `json:"position"`
}

type workerSupervisor struct {
	mu      sync.Mutex
	options WorkerOptions
	rooms   map[string]*workerProcess
	onBatch func(proto.ServerEventBatch)
	onFail  func(string, string, string)
}

type workerProcess struct {
	roomID   string
	command  *exec.Cmd
	stdin    io.WriteCloser
	writeMu  sync.Mutex
	done     chan struct{}
	stopping atomic.Bool
}

type workerStartCommand struct {
	SchemaVersion int              `json:"schemaVersion"`
	CommandID     string           `json:"commandId"`
	Type          string           `json:"type"`
	RoomID        string           `json:"roomId"`
	Start         *workerStartDuel `json:"start,omitempty"`
}

type workerStartDuel struct {
	Players     []workerStartPlayer `json:"players"`
	DeckIDs     []string            `json:"deckIds"`
	Seeds       []uint64            `json:"seeds"`
	Flags       uint64              `json:"flags"`
	TestSetCard *WorkerTestSetCard  `json:"testSetCard,omitempty"`
}

type workerStartPlayer struct {
	PlayerID string `json:"playerId"`
	Seat     int    `json:"seat"`
}

type workerSubmitCommand struct {
	SchemaVersion int                  `json:"schemaVersion"`
	CommandID     string               `json:"commandId"`
	Type          string               `json:"type"`
	RoomID        string               `json:"roomId"`
	Response      *workerSubmitPayload `json:"response"`
}

type workerSubmitPayload struct {
	Seat           int             `json:"seat"`
	PromptSequence uint64          `json:"promptSequence"`
	Response       json.RawMessage `json:"response"`
}

func newWorkerSupervisor(
	options WorkerOptions,
	onBatch func(proto.ServerEventBatch),
	onFail func(string, string, string),
) *workerSupervisor {
	return &workerSupervisor{
		options: options,
		rooms:   make(map[string]*workerProcess),
		onBatch: onBatch,
		onFail:  onFail,
	}
}

func (s *workerSupervisor) startRoom(roomID string, players []proto.RoomPlayer) error {
	if s.options.Binary == "" {
		return nil
	}
	if len(players) != 2 {
		return errors.New("a duel worker requires two players")
	}

	args := make([]string, 0, 5)
	if s.options.ContentRoot != "" {
		args = append(args, "--content-root", s.options.ContentRoot)
	}
	if s.options.SharedScripts != "" {
		args = append(args, "--shared-scripts", s.options.SharedScripts)
	}
	if s.options.TestMode {
		args = append(args, "--test-mode")
	}
	command := exec.Command(s.options.Binary, args...)
	command.Stderr = os.Stderr
	stdin, err := command.StdinPipe()
	if err != nil {
		return err
	}
	stdout, err := command.StdoutPipe()
	if err != nil {
		_ = stdin.Close()
		return err
	}
	if err := command.Start(); err != nil {
		_ = stdin.Close()
		return err
	}

	process := &workerProcess{roomID: roomID, command: command, stdin: stdin, done: make(chan struct{})}
	s.mu.Lock()
	if previous := s.rooms[roomID]; previous != nil {
		s.mu.Unlock()
		_ = stdin.Close()
		_ = command.Process.Kill()
		return fmt.Errorf("duel worker already exists for room %s", roomID)
	}
	s.rooms[roomID] = process
	s.mu.Unlock()
	go s.readOutput(process, stdout)

	ordered := append([]proto.RoomPlayer(nil), players...)
	if ordered[0].Seat > ordered[1].Seat {
		ordered[0], ordered[1] = ordered[1], ordered[0]
	}
	start := workerStartCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     "worker-start-" + roomID,
		Type:          "start",
		RoomID:        roomID,
		Start: &workerStartDuel{
			Players: []workerStartPlayer{
				{PlayerID: ordered[0].PlayerID, Seat: ordered[0].Seat},
				{PlayerID: ordered[1].PlayerID, Seat: ordered[1].Seat},
			},
			DeckIDs: []string{ordered[0].DeckID, ordered[1].DeckID},
			Seeds:   deterministicSeeds(roomID),
		},
	}
	if s.options.TestMode {
		start.Start.TestSetCard = s.options.TestSetCard
	}
	if err := process.send(start); err != nil {
		s.stopRoom(roomID)
		return err
	}
	return nil
}

func (s *workerSupervisor) submit(
	roomID string,
	seat int,
	workerPromptSequence uint64,
	commandID string,
	response json.RawMessage,
) error {
	s.mu.Lock()
	process := s.rooms[roomID]
	s.mu.Unlock()
	if process == nil {
		return errors.New("duel worker is not running")
	}
	return process.send(workerSubmitCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     commandID,
		Type:          "submit_response",
		RoomID:        roomID,
		Response: &workerSubmitPayload{
			Seat:           seat,
			PromptSequence: workerPromptSequence,
			Response:       response,
		},
	})
}

func (s *workerSupervisor) hasRoom(roomID string) bool {
	s.mu.Lock()
	defer s.mu.Unlock()
	return s.rooms[roomID] != nil
}

func (s *workerSupervisor) stopRoom(roomID string) {
	s.mu.Lock()
	process := s.rooms[roomID]
	delete(s.rooms, roomID)
	s.mu.Unlock()
	if process == nil {
		return
	}
	s.stopProcess(process)
}

func (s *workerSupervisor) stopAll() {
	s.mu.Lock()
	processes := make([]*workerProcess, 0, len(s.rooms))
	for roomID, process := range s.rooms {
		delete(s.rooms, roomID)
		processes = append(processes, process)
	}
	s.mu.Unlock()
	for _, process := range processes {
		s.stopProcess(process)
	}
	for _, process := range processes {
		select {
		case <-process.done:
		case <-time.After(3 * time.Second):
			if process.command.Process != nil {
				_ = process.command.Process.Kill()
			}
		}
	}
}

func (s *workerSupervisor) stopProcess(process *workerProcess) {
	process.stopping.Store(true)
	_ = process.send(workerStartCommand{
		SchemaVersion: proto.SchemaVersion,
		CommandID:     "worker-stop-" + process.roomID,
		Type:          "stop",
		RoomID:        process.roomID,
	})
	_ = process.stdin.Close()
	go func() {
		timer := time.NewTimer(3 * time.Second)
		defer timer.Stop()
		<-timer.C
		if process.command.Process != nil {
			_ = process.command.Process.Kill()
		}
	}()
}

func (s *workerSupervisor) readOutput(process *workerProcess, output io.Reader) {
	scanner := bufio.NewScanner(output)
	scanner.Buffer(make([]byte, 64*1024), 2*1024*1024)
	for scanner.Scan() {
		var batch proto.ServerEventBatch
		if err := json.Unmarshal(scanner.Bytes(), &batch); err != nil {
			s.onFail(process.roomID, "worker_protocol_error", err.Error())
			continue
		}
		if batch.SchemaVersion != proto.SchemaVersion || len(batch.Events) == 0 {
			s.onFail(process.roomID, "worker_protocol_error", "invalid worker event batch")
			continue
		}
		s.onBatch(batch)
	}
	err := scanner.Err()
	_ = process.command.Wait()
	close(process.done)
	s.mu.Lock()
	if s.rooms[process.roomID] == process {
		delete(s.rooms, process.roomID)
	}
	s.mu.Unlock()
	if !process.stopping.Load() {
		message := "worker exited unexpectedly"
		if err != nil {
			message = err.Error()
		}
		s.onFail(process.roomID, "worker_exited", message)
	}
}

func (p *workerProcess) send(value any) error {
	payload, err := json.Marshal(value)
	if err != nil {
		return err
	}
	p.writeMu.Lock()
	defer p.writeMu.Unlock()
	if _, err := p.stdin.Write(append(payload, '\n')); err != nil {
		return err
	}
	return nil
}

func deterministicSeeds(roomID string) []uint64 {
	sum := sha256.Sum256([]byte(roomID))
	seeds := []uint64{
		binary.BigEndian.Uint64(sum[0:8]),
		binary.BigEndian.Uint64(sum[8:16]),
		binary.BigEndian.Uint64(sum[16:24]),
		binary.BigEndian.Uint64(sum[24:32]),
	}
	for index := range seeds {
		if seeds[index] == 0 {
			seeds[index] = uint64(index + 1)
		}
	}
	return seeds
}

func logWorkerStart(roomID string, process *exec.Cmd) {
	log.Printf("started duel worker %s for room %s", process.Path, roomID)
}
