# T-3.9：演出倍速、跳过与大厅循环

`PresentationDirector` 提供 `1x`、`2x` 和 `极速` 三档倍速，`Space` 或界面按钮会清除当前演出队列、停止协程与轨道租约、恢复 `Time.timeScale = 1`，再让视觉盘面对齐最新的 `AuthoritativeDuelState`。所有操作只作用于表现层，不提交引擎响应，也不写入权威规则状态。

Unity 6000.3.30f1 / Metal PlayMode 压测连续播放召唤演出，并在每局第 `0.25–0.55` 秒之间随机半途跳过，共 50 次。每次跳过都逐项比较权威快照与视觉快照中的回合、LP、卡号、控制者、位置、序列和攻守状态，结果为 50/50 一致；每次均确认演出协程已停止、时间缩放恢复为 1，最后无残留 `Presentation Cinemachine Camera` 或 `VFX_*` 对象。`1x → 2x → 极速 → 1x` 模式切换也全部通过。成功标记为：

```text
PRESENTATION_SKIP_STRESS_PASSED 50 mid-presentation skips, speed modes and cleanup
```

大厅循环在真实原生引擎和实际 `Lobby.unity` / `DuelArena.unity` 场景切换中完成 3 局，累计处理 196 个玩家决策；每局通过结算面板的“再来一局”，第三局通过“返回大厅”，最终验证 `DuelSessionManager.Adapter == null`。回到大厅时卸载 1682 个对象，托管内存由约 269.8 MB 降至 261.9 MB，说明场景与演出资源已释放。整轮无 Console Error/Warning：

```text
Validated lobby → three complete local duels → replay → return to lobby; decisions=196
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

复验命令：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath client/UnityProject \
  -duelArenaCheck -lobbyLoopCheck \
  -executeMethod DuelArenaPlayModeCheck.BeginLobbyLoop \
  -logFile /tmp/duelverse-t39-lobby-final2.log
```

实机随机牌序还发现风／地属性怪兽没有专属光／暗攻击模板。`PresentationResolver` 现在会按卡牌绑定、精确属性、通用属性、光属性、暗属性、无演出安全回退的顺序解析；缺少单独命中或消散模板时，攻击状态机也会安全完成，不会让演出状态阻塞视觉快照同步。
