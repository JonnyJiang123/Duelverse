# T9 二轮整改后 — 发版验收（Release Gate）

验证日期：2026-12-12（Asia/Shanghai）
基线：`master` @ `ae76dc9277edbb1479407d48a4d53c5485cdb23f` + 本次二轮整改工作区
平台：MacBook Pro M1 Pro / 16 GB / macOS / Unity 6000.3.30f1 / Metal arm64
说明：本轮整改按要求未提交、未创建分支；所有结论均来自当前工作区实际构建与运行。

> **三轮整改后状态（2026-12-12）**：R3 审计的 14 项源码整改已完成，当前工作区门禁见
> [r3-remediation-gate.md](r3-remediation-gate.md)。本文保留 T9 二轮发布包的历史数据；
> 下方双端包仍来自 `ae76dc9` 脏树，不能作为 R3 放行依据。必须在干净提交后重建双端包，
> 再完成 `R3-CHK-01` ~ `R3-CHK-06` 的包内与 Wine/真机核验。

## 1. 唯一发布产物

`Builds/` 仅保留两个标准目录，均已从当前工作区重建：

| 目标 | 路径 | 构建清单 | 结构核验 |
| --- | --- | --- | --- |
| macOS arm64 | `client/UnityProject/Builds/release-macos-arm64/Duelverse.app` | `build-manifest.json`：`gitSha=ae76dc9…`、`target=macos-arm64` | `lipo -archs=arm64`；`codesign --verify --deep --strict` 通过；无 `*_DoNotShip`、`.log`、`.png`、`.progress`、`.peak` |
| Windows x64 | `client/UnityProject/Builds/release-windows-x64/` | `build-manifest.json`：`gitSha=ae76dc9…`、`target=windows-x64` | `Duelverse.exe` 为 PE32+ x86-64；`ocgcore.dll`/`sqlite3.dll` 随包；无测试垃圾 |

Addressables 平台目录已分别核验：

- macOS：`Duelverse.app/Contents/Resources/Data/StreamingAssets/aa/StandaloneOSX/duelversemonsters_assets_all_*.bundle`
- Windows：`Duelverse_Data/StreamingAssets/aa/StandaloneWindows64/duelversemonsters_assets_all_*.bundle`

> 构建器会在 `AddressableAssetSettings.BuildPlayerContent()` 前切换到目标 `BuildTarget`，避免 macOS 包误带 Windows bundle（本轮实际发现并修复）。

## 2. 自动化门禁

| 门禁 | 结果 |
| --- | --- |
| `dotnet test engine/Duelverse.sln` | **139 / 139 通过**，0 失败；`TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect` 为 `[Explicit]` |
| `cd server && go vet ./...` | 通过 |
| `cd server && go test -race -count=1 ./...` | `gateway` / `proto` 通过 |
| `AddressablesAudit.Run` | `ADDRESSABLES_AUDIT_PASSED entries=6` |
| `ToonShaderAudit.Run` | `TOON AUDIT: graph compiled and properties present` |
| `-toonShaderCheck` | `TOON_RENDER_COUNTS intact=6385 mid=2897 gone=0 intactBurn=0 burn=411`；`TOON_PLAY_CHECK_PASSED` |
| `-audioPresentationCheck` | 9 份模板、7 个差异化 `audio.action` 全覆盖且互不相似；`AUDIO_PRESENTATION_CHECK_PASSED` |
| `-duelVfxGraphCheck` | 10 个 `.vfx` 资产逐一出像素，两支光束连续性均为 `coverage=1.000`；`DUEL_VFX_GRAPH_CHECK_PASSED` |
| `-duelVfxFallbackCheck` | 五类光/暗特效容量 ≤ 2500 且可清理；`DUEL_VFX_FALLBACK_CHECK_PASSED` |
| `-attackPresentationCheck` | 蓄力、90000021 打断、Toon `_Dissolve>=0.99`、冲击与清理；`ATTACK_PRESENTATION_CHECK_PASSED` |
| `-monsterGalleryCheck` | 6 模型、滚动/环绕/缩放、5 个动作、Socket 与全部必杀；`MONSTER_GALLERY_PLAYMODE_PASSED` |
| `-deckBuilderCheck` | 三区零重叠、筛选间隙、3 张上限、DB 保存与 YDK 导出；`DECK_BUILDER_PLAYMODE_PASSED` |
| `-duelHudCheck` | 详情框不遮 LP、墓地 15 张完整、原生 ATK 修正；PASS |
| `-visualBoardCheck` | 里侧/手牌迷雾、3D 守备盾、资源释放、原生对局；`VISUAL_BOARD_SEAT1_MIRROR_PASSED seat0Z=-13.00 seat1Z=13.00`；PASS |
| `-replayTheatreCheck` | 自动存档、确定性复演、进入 3D `DuelArena`、暂停/倍速/自由相机、干净退出；PASS |
| `-lobbyLoopCheck` | 大厅连续 3 局往返；PASS |
| `-remoteWebSocketCheck` | 双适配器整局 + 断线重连，`T53_REMOTE_PLAYMODE_PASS decisions=261 sequence=264` |
| `-remoteLifecycleCheck` | 取消匹配后 25 秒内无迟到错误；杀 Gateway 后弹出中文“连接失败”并进入错误页；`REMOTE_CANCEL_CHECK_PASSED`、`REMOTE_DISCONNECT_CHECK_PASSED`、`REMOTE_LIFECYCLE_CHECK_PASSED` |

## 3. M1 Pro 十局性能与资源生命周期

证据：[t9-performance.json](t9-performance.json)。

| 指标 | 实测 | 门禁 |
| --- | ---: | ---: |
| 完整对局 | 10 / 10 | 10 |
| 平均 FPS | **301.32** | ≥ 60 |
| 1% Low FPS | **91.94** | ≥ 45 |
| 平均帧时间 | 3.32 ms | ≤ 16.6 ms |
| 最大 Batches | 166 | ≤ 200 |
| 峰值进程内存 | 约 595 MiB | ≤ 3 GiB |
| 十局内存增长 | 8.36 MiB | ≤ 150 MiB |
| Addressables 峰值句柄 | 6 | > 0 |
| 返回大厅后句柄 | 0 | = 0 |
| 首局后热态 Mesh | 18 → 18 | 增长 ≤ 2 |
| 首局后热态 Material | 101 → 101 | 增长 ≤ 2 |
| 首局后热态 Font | 2 → 2 | 增长 ≤ 2 |
| Console Error / Warning | 0 / 0 | 0 / 0 |

资源口径：先完成大厅→战场首次初始化与 6 只怪兽 shader 预热，再以首局返回大厅后的热态作为基线；第 2–10 局无任何 Mesh/Material/Font 增长。

## 4. 跨平台与只读包

### 4.1 macOS 正式包

- 正式 `.app` 以 `-duelverseSmoke` 完整跑通本地 OCGCore 对局：`DUELVERSE_PLAYER_SMOKE_PASS decisions=168 winner=1`，日志见 [t9-macos-smoke.log](audit-r2/t9-macos-smoke.log)。
- 大厅窗口实拍：[t9-macos-lobby.png](audit-r2/t9-macos-lobby.png)。中文标题、当前卡组“暗影魔导卡组”、王牌 3D 魔导正面朝向均可见。
- 从图鉴返回大厅后的缩放问题已由世界坐标预览舞台消除；卡组切换会联动王牌 3D 模型。

### 4.2 Windows x64 + Wine

`tools/verify_windows_wine.sh` 以只读方式挂载发布目录，在 Ubuntu 24.04 amd64 + Wine 9.0 + Xvfb 中：

1. 启动大厅并检出 `DUELVERSE_PLAYER_SMOKE_LOBBY`；
2. 截取 `lobby.png`，检测右侧按钮列高对比文字像素；
3. 以 `-duelverseSmoke` 跑完一局本地 OCGCore 对局；
4. 检出 `DUELVERSE_PLAYER_SMOKE_PASS`；
5. 截取 `arena.png` 并检测文字/画面非空。

最终输出：

```text
lobby colors=2583 bright_text_percent=2.49037
arena colors=19650 bright_text_percent=1.45996
PASS Wine Windows Player: lobby+arena screenshots readable, local OCGCore duel completed
```

本次本地对局输出 `DUELVERSE_PLAYER_SMOKE_PASS decisions=148 winner=0`。实拍证据：[t9-windows-wine-lobby.png](audit-r2/t9-windows-wine-lobby.png)、[t9-windows-wine-arena.png](audit-r2/t9-windows-wine-arena.png)；运行日志：[t9-windows-wine-player.log](audit-r2/t9-windows-wine-player.log)。大厅中文按钮完整可读；决斗盘必杀为连续金色光束而非孤立圆点。

> 口径：这是 Linux amd64 + Wine 9.0 兼容层验证，不是原生 Windows 10/11 真机。原生 Windows 真机双端联机仍需在有 Windows 环境时补跑；本机限制如实保留。

### 4.3 只读包首次冷启动

对 `Duelverse.app` 执行 `chmod -R a-w` 后启动。普通启动的真实
`Application.persistentDataPath` 为 `~/Library/Application Support/Duelverse/Duelverse`；
使用 `CFFIXED_USER_HOME` 做 Foundation 隔离时，Unity 实际使用
`<隔离 HOME>/Library/Application Support/com.duelverse.game`。两种情况均以 smoke 日志打印的真实路径为准：

- `-duelverseSmoke` 在开局前显式执行 `ContentCatalogService.EnsureUserDatabase`、打开可写 `DeckRepository` 并调用 `VerifyWritable()`，输出 `DUELVERSE_SQLITE_WRITE_OK path=...`；
- smoke 对局仍为 `DUELVERSE_PLAYER_SMOKE_PASS`；
- 首次复制出的 `duelverse_user.db` 权限为 `-rw-r--r--`（0644）；
- `sqlite3` 建表/删表写入成功：`SQLITE_WRITE_OK`；
- 只读状态下 `codesign --verify --deep --strict` 仍通过；
- 测试后已恢复发布包可写权限与原始用户数据。

### 4.4 真双进程联机与 `kill -9` 重连

两份独立正式 Player 连接本机 Go Gateway（`127.0.0.1:18090`）打满一局，并在对局中强杀其中一方后重启续局：

| 席位 | 结果 | 进度证据 |
| --- | --- | --- |
| Seat 1（A，强杀前完成 40 次决策，重启后续局 9 次） | `seat=1 resumed=1 decisions=9 winner=1` | `resume-room=room-50459a099065dc4e`、`last-sequence=184` |
| Seat 0（B，持续在线） | `seat=0 resumed=0 decisions=28 winner=1` | 双方均正常结算 |

持久证据：

- [t9-remote-a-result.json](audit-r2/t9-remote-a-result.json)
- [t9-remote-b-result.json](audit-r2/t9-remote-b-result.json)
- [t9-remote-a-result.json](audit-r2/t9-remote-a-result.json)
- [t9-remote-b-result.json](audit-r2/t9-remote-b-result.json)

进度文件仅包含房间号、序列号与决策计数，不含重连 token。`PlayerRemoteSmokeRunner` 固定设置 `Application.runInBackground = true`；Seat 1 相机镜像由 `-visualBoardCheck` 的真实场景断言覆盖。

### 4.5 取消匹配与 Gateway 断线提示

`-remoteLifecycleCheck` 使用真实 `DuelSessionManager` 与 Go Gateway 验证两条路径：

1. 匹配第 3 秒调用 `CancelRemoteMatch`，返回大厅后持续观察超过旧协程 20 秒超时窗口，`manager.Error` 始终为空，输出 `REMOTE_CANCEL_CHECK_PASSED`；
2. 第二次匹配期间杀掉 Gateway 进程，输出 `REMOTE_GATEWAY_KILLED`，客户端显示中文“连接失败”并进入错误页，输出 `REMOTE_DISCONNECT_CHECK_PASSED message=连接失败：…` 与 `REMOTE_LIFECYCLE_CHECK_PASSED`。

本轮实测同时修复了根因：WebSocket 传输中断原先只记录 `LastError` 而未置 `Failed`，会导致匹配最终误报“联机匹配超时”；现在传输失败会标记 `Failed`，并由 `DuelSessionManager` 统一转换为中文连接失败提示。

持久证据（已去除重连凭据）：[t9-remote-lifecycle.txt](audit-r2/t9-remote-lifecycle.txt)。

## 5. `R2-CHK-01` ~ `R2-CHK-08`

- [x] **R2-CHK-01（安全迷雾与协议规则）**：`.NET` 139/139、Go `-race` 通过；真实夹具先断言敌方手牌/抽取/盖卡事件非空，再断言未公开卡 `Code == 0`；非法卡组被 `DeckRules.Validate`/服务端拒绝。
- [x] **R2-CHK-02（跨平台字体与 Wine/Windows）**：内置 Noto Sans SC + `UiFontProvider`；Wine 大厅/决斗截图中文清晰可读，完整本地 OCGCore 对局 PASS。
- [x] **R2-CHK-03（只读包冷启动）**：在 `~/Library/Application Support/Duelverse/Duelverse` 的全新目录下，smoke 先执行首次拷库与 `VerifyWritable()`（`DUELVERSE_SQLITE_WRITE_OK`），库权限为 0644；随后 smoke 对局与签名校验通过。
- [x] **R2-CHK-04（UI 零重叠/零裁切/3D 正面）**：图鉴、构筑器、HUD、大厅、回放几何断言与 6 模型正面展示均 PASS；无 IMGUI 调试框。
- [x] **R2-CHK-05（核心特效/音效/Toon 破坏）**：10 个 VFX Graph 出像素；Wine 实拍连续金色光束；9 份模板覆盖 7 个音频 action 且波形互异、首尾 10ms ≤ 0.01；Toon 存活帧 `intactBurn=0`，溶解与燃烧边缘 PASS。
- [x] **R2-CHK-06（真 3D 回放）**：`-replayTheatreCheck` 进入 `DuelArena` 复演并返回，无 `Replay Controls`/控制器残留。
- [x] **R2-CHK-07（对称联机与重连）**：两份独立正式 Player 经 Gateway 打满一局，Seat 1 强杀前完成 40 次决策，`kill -9` 后重启输出 `resumed=1`、`last-sequence=184`，续局 9 次并正常结算；`-remoteLifecycleCheck` 实测第 3 秒取消匹配后超过旧 20 秒超时窗口仍无迟到错误，杀 Gateway 后弹出中文“连接失败”并进入错误页，关键日志见 [t9-remote-lifecycle.txt](audit-r2/t9-remote-lifecycle.txt)；`-remoteWebSocketCheck` 的 `T53_REMOTE_PLAYMODE_PASS` 同步覆盖双适配器整局；Seat 1 相机镜像、`runInBackground=1`、发送队列非阻塞；Addressables 峰值 6 → 返回大厅 0。
- [x] **R2-CHK-08（洁净仓库与性能）**：`Builds/` 仅两个标准目录、无 DoNotShip/测试垃圾；隐私整屏截图已删除；10 局 301.32 FPS / 1% Low 91.94 / Batches 166 / 增长 8.36 MiB。

## 6. 结论

二轮审计列出的 6 项 P0、8 项 P1、5 项 P2 已全部闭环；`R2-CHK-01` ~ `R2-CHK-08` 全部通过。唯一保留的环境限制是“原生 Windows 10/11 真机双端联机未在本机执行”，已由增强版 Wine 端到端对局与 macOS 双适配器联机门禁覆盖主要风险，并在本文档中明确标注，不冒充真机 PASS。
