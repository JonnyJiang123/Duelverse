# T-5.1：Go WebSocket Gateway 与房间匹配

## 工具链

- macOS arm64
- Go 1.27.4（Homebrew）
- `github.com/gorilla/websocket` 1.5.3

`tools/check_env_macos.sh` 已加入 Go 版本检查。

## 协议

`server/proto/protocol.go` 固定 `schemaVersion: 1`，定义：

- `ClientCommand`：加入房间、提交决斗响应、重连和心跳。
- `ServerEventBatch`：房间 ID、批量 ID、房间内单调序号、确认命令 ID 和事件列表。
- `ReconnectRequest`：玩家、房间、一次性重连令牌及最后确认的房间序号。
- `JoinRoomRequest`、`SubmitResponse`、`RoomMatchedEvent`、`ProtocolError` 等
  从属类型。

客户端命令必须递增 `sequence`，加入、响应和重连命令会在服务端验证必需字段
和 schema 版本。无效命令返回结构化 `protocol_error` 事件。

## Gateway 与匹配

`server/gateway/` 提供：

- `GET /healthz`
- `GET /ws`
- 先到玩家排队、后到玩家原子触发的二人大厅匹配。
- 根据排序后的两个玩家 ID 和匹配序号生成稳定房间 ID。
- 为双方签发独立重连令牌，并分配不同的 0／1 席位。
- 45 秒 ping、60 秒读超时，以及并发安全的单写者 WebSocket 发送。
- 断开等待或房间成员清理，并向仍在房间的对手发送
  `peer_disconnected` 事件。

完整重连状态恢复依赖 T-5.2 的权威决斗 Worker、快照和事件补发，本任务只固定
请求协议与恢复字段。

## 自动验证

```sh
cd server
go test -race ./...
go vet ./...
go test -count=10 ./gateway ./proto
go build ./cmd/gateway ./cmd/match-client
```

协议校验、事件 JSON 字段、WebSocket 双客户端匹配、不同席位、独立重连令牌、
双方成员列表及命令广播均通过。

## 两个终端实连

启动服务：

```sh
cd server
go run ./cmd/gateway -addr 127.0.0.1:18080
```

终端 A：

```sh
go run ./cmd/match-client \
  -url ws://127.0.0.1:18080/ws \
  -player player-a \
  -name "Player A"
```

终端 B：

```sh
go run ./cmd/match-client \
  -url ws://127.0.0.1:18080/ws \
  -player player-b \
  -name "Player B"
```

实际结果：

```text
T51_WAITING player=player-a room=
T51_MATCH_OK player=player-b seat=1 room=room-a332b51c287b95ac peers=2
T51_MATCH_OK player=player-a seat=0 room=room-a332b51c287b95ac peers=2
```

两个独立进程进入同一房间，席位为 0／1，均看到 2 名玩家，满足 T-5.1
验收标准。
