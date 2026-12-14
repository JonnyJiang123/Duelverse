package gateway

import (
	"crypto/rand"
	"crypto/sha256"
	"encoding/hex"
	"errors"
	"fmt"
	"log"
	"sort"
	"strings"
	"sync"
	"time"

	"duelverse/server/proto"
)

var (
	errAlreadyJoined = errors.New("client already joined a room")
	errRoomFull      = errors.New("room is full")
	errNotInRoom     = errors.New("client is not in a room")
	errReconnect     = errors.New("reconnect token is invalid or the player is already connected")
)

type roomMember struct {
	playerID    string
	displayName string
	deckID      string
	deck        *proto.DeckPayload
	seat        int
	token       string
	connected   bool
	send        func(proto.ServerEventBatch) error
}

type room struct {
	id                 string
	nextSequence       uint64
	lastWorkerSequence uint64
	lastMappedSequence uint64
	serverToWorker     map[uint64]uint64
	history            [2][]proto.ServerEventBatch
	abandonTimer       *time.Timer
	members            [2]*roomMember
}

type roomMatcher struct {
	mu             sync.Mutex
	waiting        []*roomMember
	rooms          map[string]*room
	matchSequence  uint64
	nextMemberSeat int
	onMatched      func(string, []proto.RoomPlayer)
	onRoomEmpty    func(string)
	reconnectGrace time.Duration
}

func newRoomMatcher() *roomMatcher {
	return newRoomMatcherWithGrace(120 * time.Second)
}

func newRoomMatcherWithGrace(reconnectGrace time.Duration) *roomMatcher {
	return &roomMatcher{
		rooms:          make(map[string]*room),
		reconnectGrace: reconnectGrace,
	}
}

func (m *roomMatcher) join(
	member *roomMember,
	requestedRoomID string,
) error {
	m.mu.Lock()
	if m.memberIsQueued(member) {
		m.mu.Unlock()
		return errAlreadyJoined
	}

	if requestedRoomID != "" {
		target := m.rooms[requestedRoomID]
		if target == nil {
			target = newRoom(requestedRoomID)
			m.rooms[requestedRoomID] = target
		}
		seat := 0
		if target.members[0] != nil {
			seat = 1
		}
		if target.members[seat] != nil {
			m.mu.Unlock()
			return errRoomFull
		}
		target.members[seat] = member
		member.seat = seat
		member.token = newReconnectToken()
		member.connected = true
		target.cancelAbandon()
		if target.members[0] != nil && target.members[1] != nil {
			batch := target.roomMatchedBatch(member)
			m.mu.Unlock()
			m.broadcastMatched(target.id, batch)
			return nil
		}
		m.mu.Unlock()
		return member.send(waitingBatch(requestedRoomID, member.playerID, 0))
	}

	if len(m.waiting) == 0 {
		member.seat = -1
		member.token = newReconnectToken()
		member.connected = true
		m.waiting = append(m.waiting, member)
		m.mu.Unlock()
		return member.send(waitingBatch("", member.playerID, 0))
	}

	peer := m.waiting[0]
	m.waiting = m.waiting[1:]
	m.matchSequence++
	roomID := deterministicRoomID(peer.playerID, member.playerID, m.matchSequence)
	target := newRoom(roomID)
	peer.seat = 0
	member.seat = 1
	member.token = newReconnectToken()
	peer.connected = true
	member.connected = true
	target.members[0] = peer
	target.members[1] = member
	m.rooms[roomID] = target
	batch := target.roomMatchedBatch(member)
	m.mu.Unlock()

	m.broadcastMatched(roomID, batch)
	return nil
}

func (m *roomMatcher) leave(member *roomMember) {
	m.mu.Lock()
	waiting := m.waiting[:0]
	for _, queued := range m.waiting {
		if queued != member {
			waiting = append(waiting, queued)
		}
	}
	m.waiting = waiting

	roomID, room := m.findRoom(member)
	if room == nil {
		m.mu.Unlock()
		return
	}
	if !member.connected {
		m.mu.Unlock()
		return
	}
	member.connected = false
	member.send = nil

	var peer *roomMember
	var peerSend func(proto.ServerEventBatch) error
	var disconnectBatch proto.ServerEventBatch
	for _, current := range room.members {
		if current == member {
			continue
		}
		if current != nil && current.connected {
			peer = current
		}
	}
	if peer != nil {
		peerSend = peer.send
		room.nextSequence++
		disconnectBatch = proto.ServerEventBatch{
			SchemaVersion: proto.SchemaVersion,
			BatchID:       fmt.Sprintf("disconnect-%s-%d", roomID, room.nextSequence),
			RoomID:        roomID,
			Sequence:      room.nextSequence,
			Events: []proto.ServerEvent{{
				Type: proto.EventPeerDisconnected,
				PeerDisconnected: &proto.PeerDisconnectedEvent{
					PlayerID: member.playerID,
				},
			}},
		}
	}
	if peer == nil {
		room.scheduleAbandon(m, roomID)
	}
	m.mu.Unlock()

	if peerSend != nil {
		_ = peerSend(disconnectBatch)
	}
}

func (m *roomMatcher) reconnect(
	member *roomMember,
	request proto.ReconnectRequest,
) ([]proto.ServerEventBatch, error) {
	m.mu.Lock()
	target := m.rooms[request.RoomID]
	if target == nil {
		m.mu.Unlock()
		return nil, errReconnect
	}
	var previous *roomMember
	for _, candidate := range target.members {
		if candidate != nil &&
			candidate.playerID == request.PlayerID &&
			candidate.token == request.ReconnectToken {
			// Mobile Wi-Fi -> 5G switches often leave a half-open TCP
			// connection in the gateway. Allow the authenticated token to
			// take over the seat so the new socket does not wait for the old
			// connection's pong timeout.
			previous = candidate
			break
		}
	}
	if previous == nil {
		m.mu.Unlock()
		return nil, errReconnect
	}

	member.playerID = previous.playerID
	member.displayName = previous.displayName
	member.deckID = previous.deckID
	member.deck = previous.deck
	member.seat = previous.seat
	member.token = previous.token
	member.connected = true
	target.members[previous.seat] = member
	target.cancelAbandon()
	log.Printf("reconnect room=%s player=%s seat=%d lastSeq=%d", target.id, member.playerID, member.seat, request.LastRoomSequence)

	missed := make([]proto.ServerEventBatch, 0)
	for _, batch := range target.history[member.seat] {
		if batch.Sequence > request.LastRoomSequence {
			missed = append(missed, batch)
		}
	}
	history := target.history[member.seat]
	// Replay the latest authoritative snapshot, not merely the latest batch:
	// the newest batch can be a peer-disconnected notification, which would
	// leave a reconnecting client without the prompt it must answer.
	var latestSnapshot *proto.ServerEventBatch
	for index := range history {
		if batchHasSnapshot(history[index]) {
			latestSnapshot = &history[index]
		}
	}
	if latestSnapshot != nil &&
		(len(missed) == 0 || missed[len(missed)-1].Sequence != latestSnapshot.Sequence) {
		missed = append(missed, *latestSnapshot)
	} else if latestSnapshot == nil && len(history) != 0 {
		latest := history[len(history)-1]
		if len(missed) == 0 || missed[len(missed)-1].Sequence != latest.Sequence {
			missed = append(missed, latest)
		}
	}
	log.Printf("reconnect room=%s player=%s replayed=%d snapshot=%v history=%d",
		target.id, member.playerID, len(missed), latestSnapshot != nil, len(history))
	m.mu.Unlock()
	return missed, nil
}

func (m *roomMatcher) accept(member *roomMember, command proto.ClientCommand) error {
	m.mu.Lock()
	roomID, target := m.findRoom(member)
	if target == nil {
		m.mu.Unlock()
		return errNotInRoom
	}
	if command.RoomID != "" && command.RoomID != roomID {
		m.mu.Unlock()
		return errNotInRoom
	}
	target.nextSequence++
	batch := target.commandAcceptedBatch(command.CommandID)
	peers := target.memberSenders()
	m.mu.Unlock()

	for _, send := range peers {
		if err := send(batch); err != nil {
			return err
		}
	}
	return nil
}

func (m *roomMatcher) memberIsQueued(member *roomMember) bool {
	for _, queued := range m.waiting {
		if queued == member {
			return true
		}
	}
	for _, target := range m.rooms {
		for _, current := range target.members {
			if current == member {
				return true
			}
		}
	}
	return false
}

func (m *roomMatcher) findRoom(member *roomMember) (string, *room) {
	for id, target := range m.rooms {
		for _, current := range target.members {
			if current == member {
				return id, target
			}
		}
	}
	return "", nil
}

func (m *roomMatcher) broadcastMatched(roomID string, template proto.ServerEventBatch) {
	m.mu.Lock()
	target := m.rooms[roomID]
	if target == nil {
		m.mu.Unlock()
		return
	}
	type recipientView struct {
		member roomMember
		send   func(proto.ServerEventBatch) error
	}
	recipients := make([]recipientView, 0, 2)
	for _, member := range target.members {
		if member != nil && member.connected && member.send != nil {
			recipients = append(recipients, recipientView{
				member: *member,
				send:   member.send,
			})
		}
	}
	m.mu.Unlock()

	for _, recipient := range recipients {
		batch := template
		batch.Events = append([]proto.ServerEvent(nil), template.Events...)
		if len(batch.Events) == 1 && batch.Events[0].Room != nil {
			memberView := *batch.Events[0].Room
			memberView.PlayerID = recipient.member.playerID
			memberView.Seat = recipient.member.seat
			memberView.ReconnectToken = recipient.member.token
			batch.Events[0].Room = &memberView
		}
		_ = recipient.send(batch)
	}
	if m.onMatched != nil {
		m.onMatched(roomID, template.Events[0].Room.Players)
	}
}

func (r *room) roomMatchedBatch(initiator *roomMember) proto.ServerEventBatch {
	r.nextSequence++
	players := r.players()
	return proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       fmt.Sprintf("matched-%s-%d", r.id, r.nextSequence),
		RoomID:        r.id,
		Sequence:      r.nextSequence,
		Events: []proto.ServerEvent{{
			Type: proto.EventRoomMatched,
			Room: &proto.RoomMatchedEvent{
				RoomID:         r.id,
				PlayerID:       initiator.playerID,
				Seat:           initiator.seat,
				ReconnectToken: initiator.token,
				Players:        players,
			},
		}},
	}
}

func (m *roomMatcher) mapWorkerSequence(roomID string, workerSequence uint64) (uint64, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()
	target := m.rooms[roomID]
	if target == nil {
		return 0, false
	}
	if target.lastWorkerSequence == workerSequence && target.lastMappedSequence != 0 {
		return target.lastMappedSequence, true
	}
	target.nextSequence++
	target.lastWorkerSequence = workerSequence
	target.lastMappedSequence = target.nextSequence
	target.serverToWorker[target.nextSequence] = workerSequence
	return target.nextSequence, true
}

func (m *roomMatcher) workerSequenceForServer(roomID string, serverSequence uint64) (uint64, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()
	target := m.rooms[roomID]
	if target == nil {
		return 0, false
	}
	workerSequence, ok := target.serverToWorker[serverSequence]
	return workerSequence, ok
}

func (m *roomMatcher) sendToViewer(roomID, playerID string, viewerSeat int, batch proto.ServerEventBatch) bool {
	m.mu.Lock()
	target := m.rooms[roomID]
	if target == nil {
		m.mu.Unlock()
		return false
	}
	var recipientFound bool
	var recipientConnected bool
	var recipientSend func(proto.ServerEventBatch) error
	for _, member := range target.members {
		if member != nil && member.playerID == playerID && member.seat == viewerSeat {
			recipientFound = true
			recipientConnected = member.connected
			recipientSend = member.send
			break
		}
	}
	if recipientFound {
		target.history[viewerSeat] = append(target.history[viewerSeat], batch)
		if len(target.history[viewerSeat]) > 256 {
			target.history[viewerSeat] = target.history[viewerSeat][len(target.history[viewerSeat])-256:]
		}
	}
	m.mu.Unlock()
	if !recipientFound || !recipientConnected || recipientSend == nil {
		return false
	}
	return recipientSend(batch) == nil
}

func (m *roomMatcher) roomForMember(member *roomMember) (string, bool) {
	m.mu.Lock()
	defer m.mu.Unlock()
	roomID, target := m.findRoom(member)
	return roomID, target != nil
}

func (m *roomMatcher) sendRoomError(roomID, code, message string) {
	m.mu.Lock()
	target := m.rooms[roomID]
	if target == nil {
		m.mu.Unlock()
		return
	}
	target.nextSequence++
	batch := proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       fmt.Sprintf("worker-failed-%s-%d", roomID, target.nextSequence),
		RoomID:        roomID,
		Sequence:      target.nextSequence,
		Events: []proto.ServerEvent{{
			Type: proto.EventDuelWorkerFailed,
			DuelWorkerFailed: &proto.DuelWorkerFailedEvent{
				Code:    code,
				Message: message,
			},
		}},
	}
	senders := target.memberSenders()
	m.mu.Unlock()
	for _, send := range senders {
		_ = send(batch)
	}
}

func (r *room) commandAcceptedBatch(commandID string) proto.ServerEventBatch {
	return proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       fmt.Sprintf("accepted-%s-%d", r.id, r.nextSequence),
		RoomID:        r.id,
		Sequence:      r.nextSequence,
		AckCommandID:  commandID,
		Events: []proto.ServerEvent{{
			Type: proto.EventCommandAccepted,
			Accepted: &proto.CommandAcceptedEvent{
				CommandID: commandID,
			},
		}},
	}
}

func (r *room) players() []proto.RoomPlayer {
	players := make([]proto.RoomPlayer, 0, 2)
	for _, member := range r.members {
		if member == nil {
			continue
		}
		players = append(players, proto.RoomPlayer{
			PlayerID:    member.playerID,
			DisplayName: member.displayName,
			DeckID:      member.deckID,
			Deck:        member.deck,
			Seat:        member.seat,
		})
	}
	return players
}

func (r *room) memberSenders() []func(proto.ServerEventBatch) error {
	senders := make([]func(proto.ServerEventBatch) error, 0, 2)
	for _, member := range r.members {
		if member != nil && member.connected && member.send != nil {
			senders = append(senders, member.send)
		}
	}
	return senders
}

func batchHasSnapshot(batch proto.ServerEventBatch) bool {
	for _, event := range batch.Events {
		if event.DuelSnapshot != nil {
			return true
		}
	}
	return false
}

func waitingBatch(roomID, playerID string, sequence uint64) proto.ServerEventBatch {
	return proto.ServerEventBatch{
		SchemaVersion: proto.SchemaVersion,
		BatchID:       "waiting-" + playerID,
		RoomID:        roomID,
		Sequence:      sequence,
		Events: []proto.ServerEvent{{
			Type: proto.EventMatchmakingWaiting,
			Matchmaking: &proto.MatchmakingWaitingEvent{
				PlayerID: playerID,
				RoomID:   roomID,
			},
		}},
	}
}

func deterministicRoomID(firstPlayer, secondPlayer string, sequence uint64) string {
	players := []string{firstPlayer, secondPlayer}
	sort.Strings(players)
	sum := sha256.Sum256([]byte(strings.Join(players, "\x00") + fmt.Sprintf("\x00%d", sequence)))
	return "room-" + hex.EncodeToString(sum[:8])
}

func newRoom(id string) *room {
	return &room{
		id:             id,
		serverToWorker: make(map[uint64]uint64),
	}
}

func (r *room) cancelAbandon() {
	if r.abandonTimer != nil {
		r.abandonTimer.Stop()
		r.abandonTimer = nil
	}
}

func (r *room) scheduleAbandon(matcher *roomMatcher, roomID string) {
	if r.abandonTimer != nil {
		return
	}
	r.abandonTimer = time.AfterFunc(matcher.reconnectGrace, func() {
		matcher.mu.Lock()
		target := matcher.rooms[roomID]
		if target != r || r.hasConnectedMember() {
			matcher.mu.Unlock()
			return
		}
		delete(matcher.rooms, roomID)
		onRoomEmpty := matcher.onRoomEmpty
		matcher.mu.Unlock()
		if onRoomEmpty != nil {
			onRoomEmpty(roomID)
		}
	})
}

func (r *room) hasConnectedMember() bool {
	for _, member := range r.members {
		if member != nil && member.connected {
			return true
		}
	}
	return false
}

func newReconnectToken() string {
	buffer := make([]byte, 24)
	if _, err := rand.Read(buffer); err != nil {
		panic("crypto/rand unavailable: " + err.Error())
	}
	return hex.EncodeToString(buffer)
}
