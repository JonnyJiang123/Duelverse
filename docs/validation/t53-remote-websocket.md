# T-5.3：RemoteWebSocketAdapter 与断线重连

## 客户端实现

`engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs` 是纯 C# 的
`IDuelEngineAdapter` 实现，不引用任何 UnityEngine 类型。它使用
`System.Net.WebSockets.ClientWebSocket`，可在 macOS 与 Windows 的 Unity
Standalone 运行时使用。

适配器负责：

- 发送 `join_room`，保存 Gateway 分配的 room ID、seat 与一次性重连令牌。
- 自动读取、校验并按 room sequence 应用 `duel_snapshot`。
- 将 Wire 状态的真实卡牌字段转换为 `AuthoritativeDuelState`。
- 将 Worker 发送的 OCG v11 提示帧交给现有 `OcgPromptDecoder`。
- 将 `DuelResponseDto` 原始响应字节编码为 WebSocket command。
- 断线后指数退避重连；重新发送 `reconnect`、最后确认序号和令牌。
- 在公开权威 `MSG_WIN` 后只发出一次 `WinEvent`。

大厅增加“在线对战（本机测试）”入口。远端地址、玩家 ID 与显示名可由
`--remote-url`、`--remote-player`、`--remote-name` 或
`DUELVERSE_REMOTE_URL`、`DUELVERSE_REMOTE_PLAYER` 环境变量配置。未配置玩家
ID 时使用持久化随机 ID。

## Gateway 重连

- 玩家连接断开后保留原 room seat、deck 与重连令牌。
- 90 秒内可恢复；双方都离线时 worker 进入该宽限期，而不是立即销毁。
- 每个 viewer seat 缓存最近 256 个脱敏事件批次。
- 重连请求携带 `lastRoomSequence`；Gateway 先补发大于该序号的缓存帧，再发送
  最新权威快照。
- 旧令牌、错误玩家、已在线席位与未知房间均拒绝恢复。
- 重连后 `workerPromptSequence` 仍使用原始 Worker 序号，客户端看到的是
  Gateway room sequence，两者由房间映射表转换。
- Gateway 收到中断信号时停止 HTTP 服务并回收所有 worker。

提示帧由 `LocalOcgCoreAdapter.LastPromptFrame` 提供，因此远端客户端复用已有
OCG v11 PromptDecoder，不需要复制协议解包逻辑。

## 双远端整局

显式 .NET 集成测试启动两个独立 WebSocket 适配器、两副不同牌组和两个
HeuristicDuelBot。客户端 A 在盘面建立后释放连接，再以保存的 room／token／
sequence 建立新适配器；B 保持在线，A 恢复原席位后继续完成整局。

```sh
DUELVERSE_GATEWAY_URL=ws://127.0.0.1:18090/ws \
dotnet test engine/Duelverse.Tests/Duelverse.Tests.csproj \
  --filter FullyQualifiedName~TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect
```

结果：

```text
REMOTE_RECONNECT_PASS decisions=372 sequence=374
Passed: 1, Failed: 0
```

## Unity PlayMode

真实 Unity 6000.3.30f1 运行时使用同一个 `RemoteWebSocketAdapter` 启动两条
WebSocket 连接，客户端 A 重连后双方完成整局：

```sh
DUELVERSE_GATEWAY_URL=ws://127.0.0.1:18090/ws \
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath "$PWD/client/UnityProject" \
  -duelArenaCheck -remoteWebSocketCheck \
  -logFile /tmp/duelverse-t53-remote-playmode.log
```

结果：

```text
T53_REMOTE_PLAYMODE_START
T53_REMOTE_PLAYMODE_PASS decisions=261 sequence=264
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

Unity 首次重新导入后没有 C# 编译错误或警告。Gateway 由 SIGINT 关闭后子进程
检查为空，说明重连宽限期中的 worker 也会在服务退出时清理。

Windows 使用同一纯 C# 网络与状态转换代码；Windows x64 产物和真实双机联调归属
T-5.5 的跨平台发布验证。
