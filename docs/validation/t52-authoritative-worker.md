# T-5.2：独立权威 Duel Worker 与信息迷雾

## 进程边界

`server/duel-worker/` 是独立的 .NET 8 进程，直接通过现有
`LocalOcgCoreAdapter` 调用 `libocgcore`。Gateway 与 Worker 使用 JSON Lines
通信；Worker 的 stdout 只包含协议消息，诊断信息写 stderr。

每个房间由 Go Gateway 启动一个 worker。Worker 收到两名玩家、两套牌组与
由房间 ID 派生的四个非零 seed 后运行真实 OCGCore。房间只剩一名在线玩家时
worker 继续存活；两名玩家都离开后进入重连宽限期，到期或 Gateway 关闭时发送
`stop` 并回收子进程。

发布命令：

```sh
./tools/build_duel_worker_macos.sh
```

输出：

```text
tools/duel-worker/publish/Duelverse.DuelWorker
tools/duel-worker/publish/libocgcore.dylib
tools/duel-worker/publish/Content/...
```

可执行文件与原生库均验证为 macOS arm64，自包含发布目录约 73 MB。发布目录
被 `.gitignore` 忽略。

## 数据流与脱敏

Worker 不向 Gateway 转发原始 OCGCore 字节流或完整事件 DTO，因为原始
`DrawEvent` / `MoveEvent` 等可能携带未公开卡号。每次推进后 Worker：

1. 对 seat 0 和 seat 1 分别调用
   `LocalOcgCoreAdapter.QueryAuthoritativeSnapshot(viewerTeam)`。
2. 只序列化 `AuthoritativeDuelState.ForViewer` 已脱敏的快照。
3. 只在提示所属玩家的包内加入 `DuelPrompt`；对手包不包含该提示。
4. 计算脱敏快照的 SHA-256，Gateway 用 room sequence 转发给对应 playerId。
5. 通过 viewer seat 再校验一次路由，若玩家 ID 与席位不匹配则丢弃数据。

对手手牌、里侧场上卡与双方牌组身份不会出现在接收方的状态包中。客户端提交
的响应必须匹配当前提示所属席位和 room sequence，旧提示或越席响应会被拒绝。

为自动验证真实盖卡，worker 提供仅由 `--test-mode` 和环境变量
`DUELVERSE_WORKER_TEST_MODE=1` 同时启用的测试注入卡。生产模式调用该能力会
失败。

## 抓包验证

启动带测试注入的 Gateway：

```sh
cd server
go run ./cmd/gateway \
  -addr 127.0.0.1:18084 \
  -duel-worker ../tools/duel-worker/publish/Duelverse.DuelWorker \
  -duel-worker-test-mode
```

两个客户端均加 `-watch-duel` 连接。seat 1 的牌组会收到测试注入的
`90000022` 里侧卡，seat 0 不应看到该卡号或对手五张手牌。

本次实连结果：

```text
T51_MATCH_OK player=player-a seat=0 room=room-a332b51c287b95ac peers=2
T52_FOG_OK player=player-a seat=0 sequence=2 prompt=yes stateHash=58de74277a8427c4344701542052f8480a1d691b342e782345ad78fa0904b4f6
T51_MATCH_OK player=player-b seat=1 room=room-a332b51c287b95ac peers=2
T52_FOG_OK player=player-b seat=1 sequence=2 prompt=no stateHash=c58685687dca956f61e80c1d7a14ebe4fee162a99ee073cbda78d8369a3096b8
```

seat 0 包中对手五张手牌和一张盖卡全部为 `code=0`；seat 1 作为控制者仍能看到
自己的真实卡号。初始提示只出现在 seat 0 包中。

## 断线保护

两名测试客户端连接后，先终止 seat 0；进程检查仍显示
`Duelverse.DuelWorker` 正在运行。seat 0 离开后 Gateway 向 seat 1 发送
`peer_disconnected`，权威对局保持在同一个 worker 中。最后终止 seat 1 后，
房间进入重连宽限期；Gateway 关闭或宽限到期后 worker 进程退出，未残留子进程。

## 回归

```text
dotnet test engine/Duelverse.Tests/Duelverse.Tests.csproj --no-restore
  Passed: 133, Failed: 0

cd server
go test -race ./...
go vet ./...
  All packages passed
```

新增 `DuelWorkerSessionTests.ViewerPacketsNeverContainOpponentHandOrFaceDownCards`
会序列化完整的 seat 0 worker 包并断言其中不含
`"code":90000022` 或对手手牌
`"code":90000024`。
