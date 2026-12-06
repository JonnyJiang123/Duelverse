# Duelverse server

The Phase 5 server is a Go module. Its first increment provides the versioned
WebSocket protocol and an in-memory room matcher.

The wire protocol is JSON. Every object carries `schemaVersion: 1`; client
commands also carry a monotonically increasing `commandId` and `sequence`.
Server event batches carry a room-scoped `sequence`, allowing reconnect clients
to request frames after their last acknowledged room sequence.

Run the gateway:

```sh
cd server
go run ./cmd/gateway -addr 127.0.0.1:8080
```

Connect two independent terminal clients:

```sh
cd server
go run ./cmd/match-client -player player-a -name "Player A"
go run ./cmd/match-client -player player-b -name "Player B"
```

The first client waits and the second joins the same room. Both print the
assigned room ID and seat. Protocol and integration tests run with:

```sh
cd server
go test ./...
```

Build and attach the authoritative OCGCore worker:

```sh
../tools/build_duel_worker_macos.sh
go run ./cmd/gateway \
  -addr 127.0.0.1:8080 \
  -duel-worker ../tools/duel-worker/publish/Duelverse.DuelWorker
```

Clients can append `-watch-duel` to wait for the first viewer-filtered
authoritative snapshot. The worker process receives the room's two deck IDs and
deterministic seeds, emits one filtered snapshot per viewer, and is retained
while at least one room member remains connected.
