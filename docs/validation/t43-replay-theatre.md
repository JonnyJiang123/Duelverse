# T-4.3：决斗录制与回放剧场

每个正式本地对局由 `DuelReplayRecorder` 透明包装原生适配器，记录完整 `DuelStartConfig`、每个提示前的权威状态快照、提示类型和原始响应字节。结算后自动保存到：

```text
Application.persistentDataPath/Replays/<duel-id>.dvr
```

`.dvr` 使用带版本号与 magic header 的二进制格式，保存双方牌组顺序、四组 RNG Seed、额外卡组、引擎 Flags、可见卡牌状态、回合、阶段、LP、牌组数量与全部响应。`ReplayPlaybackAdapter` 使用同一配置和响应流重建原生对局；每个提示点、初始状态和最终状态都必须与录制快照一致，否则回放会显式失败。

大厅“决斗回放剧场”会列出最近六份回放，并支持播放、暂停／继续、`0.5x / 1x / 2x / 4x` 倍速、自由摄影机开关和重新载入。状态面板显示回合、双方 LP、牌组数量、手牌数量和公开场面。

Unity 6000.3.30f1 / Metal 实机完成一局本地对决，自动写入 341 个响应。随后从结算页返回大厅，在回放剧场中消费全部 341 个响应，最终回合、LP、牌组数量和可见卡牌与录制快照完全相同；暂停、恢复、8x 和自由摄影机开关均通过。成功标记为：

```text
DUEL_REPLAY_SAVED ... .dvr responses=341
REPLAY_THEATRE_PLAYMODE_PASSED auto-save, deterministic replay, pause, speed and free camera
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

纯 C# 追加测试还比较了原对局与回放的逐次抽卡卡号，以及每次提示前的完整权威快照；`dotnet test engine/Duelverse.sln --no-restore` 通过 130/130。

复验命令：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath client/UnityProject \
  -duelArenaCheck -replayTheatreCheck \
  -executeMethod DuelArenaPlayModeCheck.BeginReplayTheatre \
  -logFile /tmp/duelverse-t43-replay3.log
```
