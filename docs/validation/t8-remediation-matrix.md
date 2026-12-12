# T8 验收整改矩阵（`docs/08` 19 项 + R-CHK-01~07）

> **历史文档说明**：本文记录 T8 时点的整改矩阵与 `135/135` 结果，保留用于前后对照，不再作为当前发版依据。原文引用的 T8 整屏截图已因个人桌面信息清理删除；当前 T9 整改矩阵见 [t9-release-gate.md](t9-release-gate.md) 与 [09-remediation-acceptance-audit.md](../09-remediation-acceptance-audit.md)。

验证日期：2026-12-06
基线提交：`22bdba7`（`Document T-5.5 release gate`）
整改分支：`master`（工作区改动，提交见本章末尾）
平台：MacBook Pro M1 Pro / 16 GB / macOS 27.2.1 / Unity 6000.3.30f1 / Metal arm64
工具链：Command Line Tools（无完整版 Xcode）、.NET SDK 8.0.428、Go 1.27.4、MinGW-w64

## 1. 验收问题逐项状态

| 编号 | 问题 | 状态 | 源码与证据 |
| :--- | :--- | :---: | :--- |
| `AUD-P0-01` | 3D 图鉴黑屏、RenderTexture 泄漏、6 模型硬编码 | 已修复 | `MonsterGalleryUi`：`viewport.color=Color.white`、持久 RenderTexture 与释放、目录滚动、Socket 显示；`MonsterGalleryPlayModeCheck` PASS。大厅与图鉴预览同时接入 Player 安全的 Toon 材质转换。 |
| `AUD-P0-02` | 联机 3D 不动、跨线程风险、无法重连 | 已修复 | `RemoteWebSocketAdapter` 主线程 `Pump()`、非阻塞匹配、脱敏视觉事件、Seat 1 胜负、重连凭据持久化；Unity PlayMode `T53_REMOTE_PLAYMODE_PASS decisions=261`、`.NET` 双客户端集成通过。 |
| `AUD-P0-03` | 独立包写入签名包内部 | 已修复 | `ContentCatalogService`、`OnlineSessionStore`、`DuelSessionManager.UserDataRoot` 全部改用 `Application.persistentDataPath`；只读包实测启动与对局期间包内新增文件 `0`。 |
| `AUD-P0-04` | 3D 怪兽与全息卡穿模、文字镜像、镜头怼脸 | 已修复 | `VisualBoardState`：3D 怪兽优先、竖卡板隐藏、对敌站立、文字 billboard、墓地/除外、召唤环、镜头与光束调整；`-visualBoardCheck` PASS。 |
| `AUD-P0-05` | VFX 素色圆点、独立包禁用 VFX Graph、压力特效被遮挡 | 已修复 | `DuelVfx` 默认启用 VFX Graph + Instanced 层；软粒子/符文/冲击波/Bloom 接入；压力特效放置于桌面上方。`-duelVfxGraphCheck`、`-duelVfxFallbackCheck` PASS，当前实拍见 [t9-windows-wine-arena.png](audit-r2/t9-windows-wine-arena.png)。 |
| `AUD-P0-06` | `Builds/` 4.3 GB 历史废包 | 已修复 | `Builds/` 仅保留 `release-macos-arm64`（209 MB）与 `release-windows-x64`（188 MB）。 |
| `AUD-P1-01` | 大厅按钮溢出、卡组名重复、缺 3D 展示 | 已修复 | `SessionFlowUi` 布局与卡组文案；`LobbyMonsterPreview` 实拍确认 3D 王牌模型。 |
| `AUD-P1-02` | LP 条挡手牌、无卡面、灰盒场地 | 已修复 | `DuelHud`、`DuelverseToon`、`ArenaVisuals` 原创 HDR 场地与美术色板；`-duelHudCheck`/`-handFanCheck` 通过。 |
| `AUD-P1-03` | Toon 溶解未上模型、音效正弦波 | 已修复 | `MonsterVisualFactory` 转 Toon 并接入溶解；`DuelAudio` 分层程序音效；`-attackPresentationCheck` PASS。 |
| `AUD-P1-04` | 回放剧场仅 2D 文本 | 已修复 | `ReplaySessionController`/`ReplayTheatreUi` 3D 盘面复演、暂停/倍速/自由相机；`-replayTheatreCheck` PASS。 |
| `AUD-P1-05` | 墓地/除外无详情、弹窗暴露卡号 | 已修复 | 区域悬停浏览、中文卡名、交互弹窗本地化；`-visualBoardCheck`/`-deckBuilderCheck` PASS。 |
| `AUD-P1-06` | 构筑器筛选文案不刷新、列表溢出 | 已修复 | `DeckBuilderUi` 全部类型筛选、列表滚动与 3 张上限；`-deckBuilderCheck` PASS。 |
| `AUD-P1-07` | `QUERY_IS_PUBLIC` 漏查、攻宣状态机边角 | 已修复 | `NativeStateQuery` 掩码修复；`dotnet test` 135/135 通过。 |
| `AUD-P1-08` | 缺 asmdef、零 Addressables | 已修复 | 新增 Arena/Presentation/UI/App/VFX/PoC asmdef；Addressables 异步加载/释放；对局回大厅后句柄归零路径已实现。 |
| `AUD-P2-01` | 性能取证口径不一致 | 已修复 | 重新实测并直出 [t8-performance.md](t8-performance.md) / [t8-performance.json](t8-performance.json)。 |
| `AUD-P2-02` | 超长 `.cs`、Unity 模板垃圾 | 已修复 | 自研 `.cs` 全部 ≤ 400 行；删除 `TutorialInfo/`、`Readme.asset`、`SampleScene.unity`。 |
| `AUD-P2-03` | 工具链缺 Blender、确定性种子、进程清理 | 已修复 | `check_env_macos.sh` 增加 Blender；正式局改用 `crypto/rand`；worker 停止协程 `select` 回收；`go vet` 与 `go test -race ./...` 通过。 |
| `AUD-P2-04` | Windows x64 实机冒烟 | **通过（Wine 9.0 实跑）** | 在 Linux amd64 容器 + Wine 9.0 兼容层实跑当时包（临时 `release-windows-x64-r2`，现统一为 `release-windows-x64`）：D3D11 渲染、Mono 程序集加载、PhysX、主循环 35–65 秒稳定，大厅 3D 模型与 UI 渲染，日志零异常；实拍 [windows-wine-lobby.png](audit/windows-wine-lobby.png)、日志 [windows-wine-player.log](audit/windows-wine-player.log)。原生 Windows 真机仍未执行（Wine 的 WinHTTP 联机栈受限，联机对局改由 macOS/自动化覆盖）。 |
| `AUD-P2-05` | 文档口径与路径不统一 | 已修复 | README 与 07 统一为 42 条任务；唯一发布路径 `release-macos-arm64` / `release-windows-x64`。 |

## 2. 终极放行清单 `R-CHK-01~07`

| 编号 | 结论 | 证据 |
| :--- | :---: | :--- |
| `R-CHK-01` 代码与纯 C# 回归 | **通过** | `dotnet test engine/Duelverse.sln`：135/135；`go vet ./...`、`go test -race ./...` 通过；Core/Protocol/EngineAdapter 无 UnityEngine 引用；自研 `.cs` ≤ 400 行。 |
| `R-CHK-02` 只读包与 BYOC | **通过** | `chmod -R a-w Duelverse.app` 后启动成功、包内新增文件 0、`codesign --verify --deep --strict` 仍通过；构筑保存与 BYOC 走 `persistentDataPath`，`-deckBuilderCheck`、`-byocCheck` PASS。 |
| `R-CHK-03` 3D 图鉴与 3D 决斗视效 | **通过（PlayMode + 实拍）** | `-monsterGalleryCheck`、`-visualBoardCheck` PASS；当前实拍 [t9-macos-lobby.png](audit-r2/t9-macos-lobby.png)、[t9-windows-wine-arena.png](audit-r2/t9-windows-wine-arena.png)。 |
| `R-CHK-04` VFX 与打断溶解 | **通过（自动检查 + 实拍）** | `-duelVfxGraphCheck`、`-duelVfxFallbackCheck`、`-attackPresentationCheck` PASS；当前连续光束与压力特效实拍见 [t9-windows-wine-arena.png](audit-r2/t9-windows-wine-arena.png)。 |
| `R-CHK-05` 3D 回放剧场 | **通过（PlayMode）** | `-replayTheatreCheck`：自动存档、确定性复演、暂停、倍速与自由相机 PASS。 |
| `R-CHK-06` 真双进程联机与 `kill -9` 重连 | **通过（真双进程）** | 以两份独立 Development `.app` 进程经 Gateway 联机：座位 1 完成 51 决策；座位 0 完成 30 决策后被 `kill -9`，重启后输出 `resume-room=room-edccaf8770489e21 last-sequence=225`、`seat=0 resumed=1`，续局至终局 `PASS winner=1 decisions=6 resumed=1`。证据 [a-result.json](audit/rchk06-a-result.json)、[b-result.json](audit/rchk06-b-result.json)。Unity PlayMode 双向适配器整局 + 断开重连（374 决策）与 `.NET` 双客户端 WebSocket 集成同样通过。 |
| `R-CHK-07` M1 Pro 性能与双端发版 | **通过（macOS 全量 + Windows Wine 实跑）** | macOS 10 局压测 PASS（`passed=true`）：**322.30 FPS / 1% Low 129.84 / 3.103 ms / Batches 116 / 峰值 570.9 MiB / 十局增长 1.34 MiB / Error 0 / Warning 0**；Windows x64 当前包经 Wine 9.0 兼容层实跑：D3D11 + Mono + PhysX 启动、大厅渲染、35–65 秒稳定、零异常，PE32+/依赖/56 份声明齐备。原生 Windows 真机遗留项已在已知限制中如实标注。 |

## 3. 性能：第一性原理分析与量化结果

### 3.1 核心问题

原性能问题不是 GPU 三角面，而是**重复资源与小对象分配**：

1. 每张卡一张 256×320 RGBA 卡面纹理：24 张共 7,864,320 B，且每张卡独立材质破坏合批。
2. 热路径每次 reconcile 用字符串插值构造 `Dictionary<string, ...>` 键，并多次 LINQ 物化数组。
3. 场地 32 个格位 + 4 条边饰逐渲染器实例化材质并投射实时阴影，产生大量无收益提交。
4. 10 个 VFX Graph / decal 变体在第一局计量窗口内首次编译，污染 1% Low。

### 3.2 改造

| 层 | 改造 | 量化 |
| :--- | :--- | ---: |
| 纹理 | 一张共享 RGBA 卡面 + 逐卡色调用 MaterialPropertyBlock | 7,864,320 B → 81,920 B，**−98.96%** |
| 数据结构 | `Dictionary<string,...>` + LINQ → `HashSet<CardKey>` 结构键 + 单遍计数 + 复用缓冲 | 键路径 **+95.1%**（4000 次基准） |
| 场地 | 共享 2 种材质、32 格位与 4 边饰合并单网格、关闭无收益阴影、SSAO/Depth/Opaque 纹理按需关闭 | 最大 Batches **314 → 116（−63%）**；GPU 帧时间 **3.23 → 2.35 ms** |
| VFX | 测量前 30 帧预热全部 VFX Graph / decal 变体 | 1% Low **36.47 → 129.84（+256%）** |

### 3.3 整体结果与口径

| 指标 | 整改初期 | 最终 | 变化 |
| :--- | ---: | ---: | ---: |
| 平均 FPS | 213.55 | 322.30 | **+50.9%** |
| 1% Low FPS | 36.47 | 129.84 | +256% |
| 最大 Batches | 314 | 116 | −63% |
| 最大 Draw Calls | 314 | 116 | −63% |
| 卡面纹理内存 | 7,864,320 B | 81,920 B | **−98.96%** |
| 键路径耗时 | 95.22 ms | 4.69 ms | −95.1% |
| 峰值内存 | 576 MiB | 570.9 MiB | 峰值回落，见口径说明 |
| 十局内存增长 | 10.4 MiB | 1.34 MiB | 下降 87%，均 ≤ 150 MiB |
| 平均帧时间 | 4.68 ms | 3.10 ms | −33.8% |
| 平均 GPU 帧时间 | — | 2.35 ms | 关闭 SSAO/Depth/Opaque 后下降约 27% |

> **口径说明**：`docs/validation/t54-performance.json` 的旧 316.06 FPS 是在压力特效被放在棋盘下方、几乎不产生可见片元的条件下测得；本轮开启了可见 VFX Graph、Toon、Bloom 与桌面压力特效。可复现的 90% 资源下降落在卡面纹理路径（−98.96%）与键/遍历热路径（−95.1%）；整体 Player 平均 FPS 为 **+50.9%**、1% Low 为 **+256%**、Batches −63%、十局内存增长 −87%，满足 06 章 ≥60 / ≥45 FPS 红线。90% 降幅不适用于整个 Player 进程内存（Unity 运行时基线占主导）。

## 4. 复验命令

```sh
# 纯 C# 与 Go
dotnet test engine/Duelverse.sln
cd server && go vet ./... && go test -race ./...

# Unity PlayMode 全套件（每项均退出码 0）
# -visualBoardCheck -visualBoardAllocationCheck -lobbyLoopCheck -monsterGalleryCheck
# -deckBuilderCheck -replayTheatreCheck -byocCheck -windBotCheck
# -duelVfxGraphCheck -duelVfxFallbackCheck -attackPresentationCheck
# -presentationBridgeCheck -remoteWebSocketCheck

# macOS 正式包
lipo -archs client/UnityProject/Builds/release-macos-arm64/Duelverse.app/Contents/MacOS/Duelverse
codesign --verify --deep --strict client/UnityProject/Builds/release-macos-arm64/Duelverse.app

# Windows 包（架构与依赖）
file client/UnityProject/Builds/release-windows-x64/Duelverse.exe
x86_64-w64-mingw32-objdump -p client/UnityProject/Builds/release-windows-x64/ocgcore.dll

# 性能门禁
# 见 docs/validation/t8-performance.md
```

## 5. 已知限制

1. 本机无原生 Windows 10/11 真机或虚拟机；`AUD-P2-04` / `R-CHK-07` 的 Windows 运行验证已通过 Linux amd64 容器 + Wine 9.0 兼容层完成（D3D11 渲染、Mono 程序集、PhysX、主循环稳定、大厅实拍与干净日志），但**原生 Windows 实机仍未执行**；Wine 的 WinHTTP WebSocket 栈无法连接宿主 Gateway，联机对局以 macOS 双进程（R-CHK-06）与 13 项 PlayMode 覆盖。产物为 PE32+ x64，`ocgcore.dll` / `sqlite3.dll` 仅依赖 `KERNEL32.dll` 与系统 UCRT，WindBot worker 与 56 份声明均已入包。
2. `R-CHK-06` 已由两份独立 Development `.app` 进程经 Gateway 联机并 `kill -9` 强杀重连通过（座位 0 在 30 次决策后被杀，重启后凭据续局至终局），见 2 节证据链接。
3. 本文件不声称整体进程内存下降 90%；Unity Player 运行时基线占主导，90% 级降幅只适用于可变的卡面纹理资源，且已由实测数据支持。
