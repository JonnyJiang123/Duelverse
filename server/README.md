# Duelverse server

The Phase 5 server is a Go module. Its first increment provides the versioned
WebSocket protocol and an in-memory room matcher, serving **Android mobile clients**,
desktop development clients, and the authoritative C++ OCGCore worker.

The wire protocol is JSON. Every object carries `schemaVersion: 1`; client
commands also carry a monotonically increasing `commandId` and `sequence`.
Server event batches carry a room-scoped `sequence`, allowing mobile clients that
background or roam between Wi-Fi and 5G to request missed frames cleanly upon
reconnect.

## Local development & Android USB/LAN testing

Run the gateway bound to all interfaces (for LAN mobile testing) or loopback (for `adb reverse`):

```sh
cd server
# Option A: USB debugging with Android phone via adb reverse
go run ./cmd/gateway -addr 127.0.0.1:8080

# Option B: Same Wi-Fi LAN testing with multiple phones
go run ./cmd/gateway -addr 0.0.0.0:8080
```

Forward port `8080` over USB so the Android device can connect to `ws://127.0.0.1:8080/ws`
without changing firewall settings:

```sh
adb reverse tcp:8080 tcp:8080
```

Connect two independent terminal clients for smoke testing:

```sh
cd server
go run ./cmd/match-client -player player-a -name "Player A"
go run ./cmd/match-client -player player-b -name "Player B"
```

The first client waits and the second joins the same room. Both print the
assigned room ID and seat. Protocol and integration tests run with:

```sh
cd server
go test -race ./...
go vet ./...
```

Build and attach the authoritative OCGCore worker:

```sh
../tools/build_duel_worker_macos.sh
go run ./cmd/gateway \
  -addr 127.0.0.1:8080 \
  -duel-worker ../tools/duel-worker/publish/osx-arm64/Duelverse.DuelWorker \
  -content-root ../content/packs \
  -shared-scripts ../content/shared/ignis
```

Clients can append `-watch-duel` to wait for the first viewer-filtered
authoritative snapshot. The worker process receives the room's two deck IDs and
deterministic seeds, emits one filtered snapshot per viewer, and is retained
while at least one room member remains connected.

## Mobile backgrounding & reconnect grace note

- The current matcher (`server/gateway/rooms.go`) configures a **120-second**
  reconnect grace timer (`newRoomMatcher()`), matching the mobile migration
  target: for app switching, incoming phone calls, and Wi-Fi-to-5G handoffs,
  `RemoteWebSocketAdapter` pauses aggressive pings while OS-suspended and
  performs immediate backoff-free `RECONNECT` on `OnApplicationPause(false)`.
