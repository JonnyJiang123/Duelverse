# 第八章：实机运行验收审计报告与整改优化方案（PC 历史基线归档）

> [!NOTE]
> **历史阶段归档与移动端战略转向说明（2026-12-12）**：
> 本章完整保留项目早先以桌面（macOS / Windows）为基准开展的第一轮验收审计与整改记录（`22bdba7` → `t8-release-gate`），作为底层引擎、规则协议与演出架构可靠性演进的真实历史档案，文中原有的 `"60FPS / <3GB"` 等桌面指标仅代表彼时 PC 阶段口径。
> **当前项目最新工程方向已全面切换为移动端优先（Android 首发）**，完整复用已有功能并执行更严苛的 **RAM ≤ 512 MB、CPU ≤ 20%、Disk ≤ 1 GB** 红线；最新方案与验证清单请直接参阅 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 与 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md)。

> **文档定位**：
> 本文档是在完成 [07-implementation-todolist.md](07-implementation-todolist.md) 全阶段勾选并出包后，通过**静态代码审计 + 全套自动化复验 + 实机启动独立包与 Unity 图形模式逐帧抓拍**产出的权威质量审计与整改参考说明书。
> 凡后续着手修复缺陷、重构联机同步或提升 3D 演出与特效表现力，请严格以本文的 **19 项问题清单、改造方向、预期效果与量化验收标准** 作为执行与放行依据。

> **整改执行状态（2026-12-06 最终）**：19 项问题的源码整改与自动化复验已完成，逐项证据见 [t8-remediation-matrix.md](validation/t8-remediation-matrix.md) 与 [t8-release-gate.md](validation/t8-release-gate.md)。本轮以 `22bdba7` 为基线，新增 135 项 .NET 测试全绿、Go `-race` 全绿、13 项 Unity PlayMode 检查零 Error/Warning、macOS arm64 签名包实机启动与只读校验、**R-CHK-06 真双 `.app` 进程 `kill -9` 重连通过**、10 局压测 **322.30 FPS / 1% Low 129.84 / Batches 116 / 十局增长 1.34 MiB**（相同负载下较整改初期 213.55 FPS 提升 50.9%）。**Windows x64 当前包已经由 Linux amd64 容器 + Wine 9.0 兼容层实跑**（D3D11/Mono/PhysX 启动、大厅渲染、35–65 秒稳定、零异常）；本机无原生 Windows 真机，原生实机项与 Wine 的 WinHTTP 联机限制在整改矩阵中如实标注。

> **T9 二轮整改收口（2026-12-12）**：第八章列出的 19 项一轮问题在 T8 后仍有残留，经 [09-remediation-acceptance-audit.md](09-remediation-acceptance-audit.md) 的二轮 19 项整改后已全部闭环，当前有效结论为 **通过（Release Ready）**。最新测试、双端包、性能与隐私清理证据统一见 [t9-release-gate.md](validation/t9-release-gate.md)；本章保留 T8 历史记录与当时数字，不再作为当前发版依据。

> **R3 三轮整改补充（2026-12-12）**：三轮独立开盒复验在 T9 包中又发现 14 项 P0/P1/P2 问题，已按 [10-r3-acceptance-audit.md](10-r3-acceptance-audit.md) 完成源码整改，当前门禁见 [r3-remediation-gate.md](validation/r3-remediation-gate.md)。由于整改尚未提交，双端包仍是旧 `ae76dc9` 脏树产物；只有在干净 `HEAD` 上重建并通过 `R3-CHK-01` ~ `R3-CHK-06` 后才可重新签署 Release Ready。

---

## 第一章：验收基线、验证方式与总体结论

### 1.1 验收基线

| 维度 | 本次实测环境与基线版本 |
| :--- | :--- |
| **Git 基线** | `master` 提交 `22bdba7`（`Document T-5.5 release gate`），工作区初始干净 |
| **固定子模块** | `engine/ocgcore` @ `e7f3e9b4`（`v11.0-106-ge7f3e9b`）；`engine/ocgcore/lua/src` @ `6e22fedb`；`engine/windbot-ignite` @ `3539531b` |
| **实机硬件** | MacBook Pro Apple M1 Pro（Apple Silicon `arm64`）、16GB 统一内存、macOS 27.2.1、剩余磁盘 `263.8 GiB` |
| **工程工具链** | Command Line Tools（`/Library/Developer/CommandLineTools`，**无** 35GB 完整版 Xcode）、Unity `6000.3.30f1`、Blender `5.2.5 LTS`、.NET SDK `8.0.428`、Go `1.27.4`、`MinGW-w64` |
| **仓库磁盘占用** | 整仓合计 `9.9 GiB`（其中 `client/UnityProject` 占 `8.5 GiB`，含 `Library/ 4.2 GiB`、`Builds/ 4.3 GiB`；`engine` `752 MiB`、`server` `199 MiB`） |

### 1.2 验证方式（四维交叉核验）

1. **静态架构与开源合规审查**：
   - 核查 `engine/Duelverse.Core`、`Duelverse.Protocol`、`Duelverse.EngineAdapter` 源码及 `.asmdef`，确认无 `UnityEngine` / `UnityEditor` 编译依赖；
   - 核查 `.cs` 文件行数、[LICENSE](../LICENSE)、[THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md)、[.gitignore](../.gitignore) 及 Git 跟踪的大文件/二进制资源清单。
2. **自动化工具链与编译测试复验**：
   - 运行 [check_env_macos.sh](../tools/check_env_macos.sh) 校验轻量工具链；
   - 实跑 `dotnet test engine/Duelverse.sln --verbosity normal`（133/133 通过，耗时 `3.29s`，0 Warning 0 Error，覆盖 L1 协议/L2 24 卡脚本/L3 百局对抗）；
   - 实跑 `cd server && go vet ./... && go test -race -v ./...`（`gateway` 与 `proto` 全通过）；
   - 使用 `lipo -info`、`codesign --verify --deep --strict`、`otool -L` 核验 `libocgcore.dylib` 与 macOS 包；使用 `x86_64-w64-mingw32-objdump -p` 核验 Windows x64 `ocgcore.dll`、`sqlite3.dll` 与 `Duelverse.WindBotWorker.exe` 的 PE32+ 格式及动态库依赖。
3. **实机启动与画面实拍验收（真机屏幕取证）**：
   - 启动正式 macOS 签名包 `client/UnityProject/Builds/release-macos-arm64-final/Duelverse.app` 并抓拍大厅界面与检查 `Player.log`；
   - 启动 `client/UnityProject/Builds/DuelVfxBenchmark.app`，分别在 `-duelverseVfxGraph`（GPU VFX Graph，`720.53 FPS`）与 `-fallback`（Instanced/Shuriken，`918.66 FPS`）模式下实拍 1080p 特效渲染结果；
   - 启动 `client/UnityProject/Builds/DuelverseT54.app -duelversePerformance` 连续实跑 10 局真实 OCGCore 对局，按 `0.55s` 间隔抓取 12 帧实机决斗场画面；
   - 以 Unity 6 图形界面（非 `-batchmode`）运行 `-monsterGalleryCheck`、`-deckBuilderCheck`、`-replayTheatreCheck` 与 `-attackPresentationCheck` 并同步抓取窗口实景。
   - *客观限制说明*：验收过程中尝试使用 `orca computer click` 自动点击桌面窗口时，因系统未对 `Orca Computer Use.app` 生效辅助功能权限返回 `permission_denied`（`AXIsProcessTrusted = False`）；因此交互页面通过 Unity 图形模式 PlayMode 驱动与实机窗口 `screencapture` 完成取证。Windows 产物在最终整改中经 Linux amd64 容器 + Wine 9.0 兼容层实跑（D3D11/Mono/PhysX、主循环稳定、大厅实拍、零异常）；本机无原生 Windows 真机，Windows 原生环境项仍如实标注。

### 1.3 总体验收结论

> **总体结论：整改后通过（macOS、自动化门禁、R-CHK-06 双进程强杀重连与 Windows x64 Wine 实跑全部通过；原生 Windows 真机复跑保留为环境遗留项）**

本项目的**底层核心工程（规则引擎桥接、协议解包、原创卡池、Blender 清洗流水线、Go Gateway 核心房间模型、跨平台无外链依赖打包与开源合规）非常扎实**；但 **Unity 表现层、部分功能模块（3D 图鉴/联机客户端/打包可写路径/回放剧场）与核心卖点特效存在严重"自动化全绿但实机未闭环或视觉穿帮"的问题**，距离 [02-product-and-prototype.md](02-product-and-prototype.md) 与 [06-qa-and-acceptance.md](06-qa-and-acceptance.md) 承诺的可玩质量尚有关键差距。

### 1.4 逐阶段达标评分卡

| 阶段 | todolist 声明 | 实测验收结论 | 实测关键事实与短板 |
| :--- | :---: | :---: | :--- |
| **Phase 0：环境与 PoC** | ✅ | **✅ 通过（轻微缺项）** | 仅装 Command Line Tools、总盘占 9.9GB、`libocgcore.dylib` 为合格签名 `arm64`；小缺项为 `check_env_macos.sh` 未检验 `blender`。 |
| **Phase 1：纯逻辑与协议** | ✅ | **✅ 通过（1 处小 Bug）** | `dotnet test` 133/133 通过（含百局对抗、三层连锁、迷雾单测）；小 Bug 为 `NativeStateQuery.cs` 漏查 `QUERY_IS_PUBLIC (0x100000)`。 |
| **Phase 2：3D 决斗与交互** | ✅ | **⚠️ 部分达标** | 手牌/选格/攻击箭头/连锁弹窗均真实可用，但 **3D 怪兽与竖立全息卡板严重穿模、对手文字镜像、LP 条挡手牌、缺墓地/除外悬停详情**。 |
| **Phase 3：演出与资产管线** | ✅ | **⚠️ 部分达标** | Blender `process_monster.py` 质检极佳、状态机架构成立；但 **独立包禁用 VFX Graph、特效为素色圆点/方块、特写镜头怼脸穿模、Toon 溶解未接入战场怪兽**。 |
| **Phase 4：构筑/图鉴/回放/BYOC/AI** | ✅ | **❌ 未达标（含 P0）** | WindBot 回环进程与 `.dvr` 重放准确；但 **3D 怪兽图鉴视口全黑、独立包保存卡组与 BYOC 误写签名包内部、回放剧场仅为 2D 文本日志**。 |
| **Phase 5：联机、调优与发版** | ✅ | **❌ 未达标（含 P0）** | Go `-race` 通过、Windows DLL 依赖干净、56 份声明齐全；但 **联机模式 3D 盘面不动/无演出/含跨线程风险/无法杀进程重连、`Builds/Duelverse.app` 为旧包**。 |

### 1.5 已验证达标且整改中必须严守保留的资产与底座

后续修复任何 UI/3D/联机问题时，**严禁破坏以下已经验证过硬的工程底座**：

1. **纯 C# 三层与 133 项测试套件**：`Duelverse.Core` / `Duelverse.Protocol` / `Duelverse.EngineAdapter` 对 `.asmdef` `noEngineReferences: true` 的严格恪守，以及 `OcgNative.cs`、`OcgDuelHandle.cs`（`GCHandle` + `[AOT.MonoPInvokeCallback]` + `ReadCardDone` 释放内存）、`OcgMessageFramer.cs`、`OcgPromptDecoder.cs`（含 `MSG_SELECT_BATTLECMD` 单字节序列与 64-bit `race/description`）。
2. **原创 24 卡《星界起源》生态**：`content/packs/astral_genesis/cards.cdb`（24 条非 NULL 字段 `texts`）与 24 个 `.lua` 脚本，以及两套平衡卡组。
3. **Blender CLI 资产流水线**：[process_monster.py](../asset-pipeline/scripts/process_monster.py) 对三角面/骨骼/1024 贴图/2.6m 归一/5 个 `Socket_*` 的校验与"导出 GLB 后重新导入自检、失败不覆盖原文件"机制。
4. **Windows 静态跨平台工具链**：MinGW-w64 编译出的 `ocgcore.dll` 与 `sqlite3.dll` 仅依赖 `KERNEL32.dll` 与系统 UCRT（无需附带 `libstdc++-6.dll`），[DuelversePlayerBuilder.cs](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs) 的 macOS `lipo -thin arm64` + `codesign --deep` 流程与 56 份许可证归档逻辑。

---

## 第二章：实机画面与特效诊断（实拍图文对照）

以下 8 张截图均于 `2026-12-06` 在本机 M1 Pro 实机运行时直接抓取，已归档至 `docs/validation/audit/`。对照 [02-product-and-prototype.md](02-product-and-prototype.md) 的 P1–P6 原型，核心问题一目了然：

### 2.1 P1 主大厅实机诊断

![正式包主大厅实机截图](validation/audit/01-lobby-overflow.png)

- **实拍观察（`01-lobby-overflow.png`）**：
  - 底部三颗按钮（`决斗回放剧场`、`AI 对手：入门 AI`、`在线对战（本机测试）`）**整体掉出深蓝色主面板外框**，排版严重溢出；
  - 副标题显示 `当前卡组：astral_dragon · astral_dragon`，卡组名与 ID 重复拼接；
  - 对照原型 **P1**：缺乏左侧 3D 王牌怪兽实时待机预览与拖拽旋转，整体仍为居中纯色矩形堆叠。

### 2.2 P5 3D 怪兽图鉴与演出实验室实机诊断

![3D 怪兽图鉴黑屏视口实拍](validation/audit/07-monster-gallery-black-viewport.png)

- **实拍观察（`07-monster-gallery-black-viewport.png`）**：
  - 尽管 `MonsterGalleryPlayModeCheck` 在 Console 输出了 `PASS`，**实机中央整个 3D 怪兽预览区是彻底死黑的一片**（`viewport.color = Color.black` 把 `RenderTexture` 像素乘为全零）；
  - 右上角怪兽名称（`暗影灾厄大魔导 · 维克 · 90000002`）与下方 `ATK 2400 / DEF 2100` 属性行在容器内发生垂直重叠裁切。

### 2.3 3D 决斗场总览、穿模、镜像与特写镜头诊断

![3D 决斗场实机总览](validation/audit/04-duel-board-overview.png)
![3D 决斗场怪兽与全息卡穿模及镜像数字](validation/audit/05-duel-clipping-mirrored-text.png)
![3D 决斗场攻击特写镜头穿帮](validation/audit/06-duel-closeup-camera-clipping.png)

- **实拍观察（`04` / `05` / `06`）**：
  1. **严重穿模**：己方场上的 `90000001`（飞龙）与 `90000003` 正中央插着一块巨大的竖立蓝色 `HologramCard` 方板；
  2. **对手卡面反背与文字左右镜像**：因对手区域整体旋转 `yaw = 180`，对手前场/后场的 `TextMesh` 卡号呈倒镜像（如 `20000009`、`22000009`），且对手全息卡正面朝向对侧；
  3. **抽牌重叠**：己方底部中央卡片与 LP 条下方交叠处出现双卡号文字堆叠（`90000008` 与另一编号重叠）；
  4. **特写镜头怼脸穿帮（`06-duel-closeup-camera-clipping.png`）**：`CinemachineTrackExecutor` 将虚拟相机死固定在 `focus + (0, 0.35, 2.3)`，导致镜头卡在龙头前方两米、全息巨型黑板直接糊在龙脸正中央、周围怪兽与地面超大白色数字直接横贯画面中央；
  5. **灰盒场景与缺少详情/特效**：场地使用的是 `Default-Skybox.mat` 灰褐地面天空盒，无边框与区域图标；T-5.4 宣称"同屏播放 10 个压力特效"，但画面中**一个特效都看不到**（代码把特效生成在棋盘底下 `y = -2.55 / -0.85`）。

### 2.4 VFX 特效（GPU VFX Graph vs Fallback）实机诊断

![VFX Graph 40特效同时运行实拍](validation/audit/02-vfx-graph-dots.png)
![VFX Fallback 40特效同时运行实拍](validation/audit/03-vfx-fallback-squares.png)

- **实拍观察（`02-vfx-graph-dots.png` 与 `03-vfx-fallback-squares.png`）**：
  - **VFX Graph（左/上）**：虽跑出 `720.53 FPS`，但视觉上仅为**单一半径的平坦纯黄/纯紫圆点**（无软边缘纹理、无 Bloom 辉光、光束只是排成一行的固定点阵、`SummonCircle` 无符文阵图案）；
  - **Fallback（右/下，独立正式包实际默认走的路径）**：呈生硬的**不透明纯色小方块与矩形条**，毫无魔法阵、蓄力、能量光束或《斗罗大陆：魂师对决》级别的粒子打击感；且因为 [DuelVfx.cs](../client/UnityProject/Assets/Game/VFX/DuelVfx.cs#L18-L20) 的开关限制，正式包即使在支持 Compute Shader 的 M1 Pro 上也强制关闭了 VFX Graph。

### 2.5 P6 决斗回放剧场实机诊断

![回放剧场 2D 文本日志界面实拍](validation/audit/08-replay-theatre-text-only.png)

- **实拍观察（`08-replay-theatre-text-only.png`）**：
  - 回放剧场根本没有进入 3D 决斗盘舞台，而是停留在 `Lobby` 场景盖了一张全屏纯黑蓝底遮罩，中央仅以文本列出 `回合 / LP / DECK / HAND / P0·90000013`；
  - 右侧虽然挂着`自由摄影机`按钮，实际仅切换了一个毫无相机控制逻辑的布尔字段。

---

## 第三章：问题清单与完整改造方案（共 19 项）

> 下面每一项均标明精确源码证据、改造方向、预期效果、可执行量化验收标准及预计工时。所有改造必须严守 [AGENTS.md](../AGENTS.md) 程序集依赖边界（单向依赖、核心层零 `UnityEngine`）及 M1 Pro（16GB+512GB / 1080p 60FPS / 单特效 ≤ 2,500 粒子 / Batches ≤ 200 / 贴图 ≤ 1024）硬件红线。

---

### 一、P0 阻断级问题（6 项 —— 修完前禁止放行发版）

#### `[AUD-P0-01]` 3D 怪兽图鉴预览视口全黑、RenderTexture 泄漏与 6 模型硬编码
- **严重级别 / 归属 Gate**：**P0 阻断**（`P4-G4`、`P3-G3`）
- **问题现象与代码/实拍证据**：
  1. [MonsterGalleryUi.cs:207](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L207) 写死 `viewport.color = Color.black;`，Unity uGUI 会将 `RenderTexture` 输出像素与 `RawImage.color` 相乘，导致整个 3D 预览区显示死黑（实拍见 `07-monster-gallery-black-viewport.png`）；
  2. [MonsterGalleryUi.cs:232](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L232) 动态分配 `1280×800` `RenderTexture`，但 `Close()` 与 `OnDestroy()` 从未调用 `targetTexture = null` / `rt.Release()` / `Destroy(rt)`，反复进出图鉴存在显存泄漏；
  3. [MonsterGalleryUi.cs:69](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L69) 硬编码 `if (prefabs.Count != 6) throw`，导致按 `P3-G3` 扩展新增第 7 只怪兽时打开图鉴直接崩溃；
  4. [MonsterGalleryUi.cs:210-211](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L210-L211) 右侧 `title`（Y=355, H=80）与 `details`（Y=285, H=110）文字重叠，长卡名加卡号换行后互相遮挡。
- **改造方向与技术方案**：
  1. 将 `viewport.color` 改为 `Color.white`；场景底色继续由 `galleryCamera.backgroundColor` 负责；
  2. 记录 `private RenderTexture previewTexture;`，在 `OnDestroy()` 中依次执行 `galleryCamera.targetTexture = null; viewport.texture = null; previewTexture.Release(); Destroy(previewTexture);`；
  3. 将 `prefabs.Count != 6` 放宽为 `prefabs.Count == 0` 抛异常，并将左侧怪兽列表容器改为 `ScrollRect` + `VerticalLayoutGroup`，支持任意数量怪兽目录；
  4. 调整右侧信息栏锚点与内边距（`title` 上移预留两行高、`details` 下移 20px 并加 `VerticalLayoutGroup`）；补齐真正挂载在 `Socket_*` 挂点名称上的 5 点辅助线，而非仅匹配 `mouth/head/hand/weapon` 子串。
- **预期效果**：打开 3D 怪兽图鉴后，中央舞台清晰呈现实时光照下的 3D 怪兽待机动画，支持拖拽旋转、滚轮缩放、5 类动作、5 个 `Socket_*` 坐标轴与特效触发，右侧文字排版清晰无叠字，新增怪兽配置可自动列表展示。
- **量化验收标准**：
  - 自动化 PlayMode 测试中对 `viewport.texture` 执行 `ReadPixels` 校验：切换全部怪兽与播放必杀时，有效非背景像素数均 `> 5,000`（严禁出现全黑）；
  - 连续打开/关闭图鉴 10 次后，`FindObjectsByType<RenderTexture>` 增量 `== 0`；
  - 构造 7 只测试模型目录启动图鉴零异常，实机截图肉眼复核无叠字、画面清晰。
- **预计工时**：`0.5 天`

---

#### `[AUD-P0-02]` 在线联机客户端 3D 盘面静止、无演出、跨线程崩盘风险与无法杀进程重连
- **严重级别 / 归属 Gate**：**P0 阻断**（`P5-G1`、`P5-G2`、`P5-G3`）
- **问题现象与代码/实拍证据**：
  1. **3D 棋盘永不刷新且零演出**：[VisualBoardState.cs:80-85](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L80-L85) 仅在 `OnEventsProduced` 收到 `DrawEvent/MoveEvent/PositionChangeEvent` 等事件时才设 `dirty = true`；但 [RemoteWebSocketAdapter.cs:309-338](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs#L309-L338)在收到 `duel_snapshot` 时除终局 `WinEvent` 外从不产生任何 `DuelEvent`。结果两玩家进入联机 `DuelArena` 后，3D 盘面死锁在空白状态，[DuelPresentationBridge.cs](../client/UnityProject/Assets/Game/Presentation/DuelPresentationBridge.cs) 也无法触发任何召唤/攻击/打断演出；
  2. **后台线程触碰 Unity API 风险**：`RemoteWebSocketAdapter.ReceiveLoopAsync` 运行在 `Task.Run` 线程池线程并直接调用 `OnEventsProduced` / `OnPromptRequested`；[DuelSelectionController.cs:53-56](../client/UnityProject/Assets/Game/UI/DuelSelectionController.cs#L53-L56) 在 `OnEvents` 中直接调用 `Clear()` → `SetActive(false)` / `Destroy(...)`，在 Unity Player 收到 `WinEvent` 时会触发跨线程访问 `GameObject` 异常；
  3. **主线程阻塞匹配**：[RemoteWebSocketAdapter.cs:83](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs#L83) `firstSnapshot.Wait(20s)` 同步阻塞 Unity 主线程；
  4. **杀进程重启无法真正恢复对局（未满足 `P5-G2`）**：[DuelSessionManager.cs:225-243](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L225-L243) 从不持久化 Gateway 下发的 `RoomId`、`ReconnectToken` 与 `LastRoomSequence`；[RemoteWebSocketPlayModeCheck.cs:58-70](../client/UnityProject/Assets/Editor/RemoteWebSocketPlayModeCheck.cs#L58-L70) 仅在同一进程内存里拷贝 `adapterA.Connection` 来“模拟”重连，真实杀进程重启根本接不回原房间；
  5. **Seat 1 胜负颠倒与自定义卡组拒绝**：[SessionFlowUi.cs:31](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L31) 写死 `winner == 0 ? "胜利" : "失败"`，导致联机分配到 Seat 1 的玩家赢了却看到“失败”；[DuelWorkerSession.cs:147-156](../server/duel-worker/DuelWorkerSession.cs#L147-L156) 只查内置卡组列表拒绝用户自组卡组；`L208` 将 `RetryPrompt` 硬编码给 Seat `0`。
- **改造方向与技术方案**：
  1. **脱敏视觉事件与快照双触发**：在 [DuelWorkerSession.cs](../server/duel-worker/DuelWorkerSession.cs) 的 `StepUntilAwaitingOrEnd()` 期间捕获底层 `DuelEvent` 列表，按 `viewerSeat` 执行信息迷雾脱敏（例如对方抽卡 `DrawEvent` 置 `code = 0`、盖放事件脱敏 `code = 0`、里侧移动不暴露真实卡号）后作为精简视觉事件随 `duel_snapshot` 下发；`RemoteWebSocketAdapter` 收到批次后按序号触发脱敏后的 `OnEventsProduced`，且新增 `OnSnapshotUpdated` 事件或确保 `VisualBoardState` 在快照更新时强制 `dirty = true`；
  2. **主线程事件派发队列**：在 `DuelSessionManager`（或专用 `UnityMainThreadDispatcher`）维护线程安全事件队列，由 `RemoteWebSocketAdapter` 先缓存最新快照与队列事件，Unity 在 `Update()` 统一于主线程派发 UI/Board/Presentation 更新；同时将 `DuelSelectionController.OnEvents` 改为只设脏标，在 `LateUpdate` 清理对象；
  3. **非阻塞异步匹配与断线凭据持久化**：`StartRemoteDuel` 先显示“正在匹配中… / 已断线重连中…（含取消按钮）”的非阻塞面板，后台完成握手与首帧接收后再切入 `DuelArena`；收到 `room_matched` 时立即将 `{url, roomId, playerId, reconnectToken, lastRoomSequence}` 写入 `Application.persistentDataPath/online_session.json`（每步更新序列号，正常结算或主动放弃时删除），重启游戏进大厅若发现未到期会话即弹出【恢复上局联机对战】或自动以 `reconnect` 重连；
  4. **Seat 1 适配、自定义卡组与 `RetryPrompt` 修复**：`SessionFlowUi.ShowResult` 增加 `localSeat` 参数（判定 `winner == localSeat`），结算点击“再来一局”在联机模式下重新发起匹配而非转入本地 `QuickDuel`；扩展 `join_room` / `start` 协议携带校验过的 `{main, extra}` 卡表；`DuelWorkerSession` 记录 `lastResponderSeat` 以正确路由 `RetryPrompt`。
- **预期效果**：两名玩家分别启动独立的 `Duelverse.app` 连接本地或远端 Go Gateway，等待匹配时窗口不卡死；进入 3D 决斗盘后双方出牌、召唤、蓄力、光束、连锁、LP 扣减全程实时同步；任意一方直接 `kill -9` 强杀客户端进程并重新打开 `.app`，可在 3 秒内恢复全部公开盘面与当前操作窗口，且抓包绝对不包含对手暗牌 `code`。
- **量化验收标准**：
  - **真双进程联机测试**：启动 Gateway + 两个独立 `Duelverse.app`（非 Editor 模拟），完成一局对战并验证双方 3D 棋盘卡牌数、LP 与演出一致；Seat 1 获胜端界面文本必须显示`胜利`；
  - **真强杀重连测试**：对局中对客户端 A 进程执行 `kill -9`，重新启动 `Duelverse.app`，无需手动输入 Token 即可自动/一键重连回原房间，恢复盘面与当前回合手牌并打完剩余回合；
  - **迷雾抓包校验**：截取发往 Seat 0 的全部 WebSocket JSON 帧与视觉事件帧，正则检索对方手牌与盖卡真实卡号，出现次数严格为 `0`；Player.log 中 `0` 跨线程异常、`0` Error/Warning。
- **预计工时**：`2.5 天`

---

#### `[AUD-P0-03]` 独立打包版 `.app` 写入签名包内部，破坏 `codesign` 且只读路径保存/BYOC 失效
- **严重级别 / 归属 Gate**：**P0 阻断**（`P4-G1`、`P4-G3`、`P5-G4`、`T-5.5`）
- **问题现象与代码/实拍证据**：
  1. [DuelSessionManager.cs:256-258](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L256-L258)、[L280](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L280)、[L358-L359](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L358-L359) 在独立包运行路径中使 `contentRoot = Application.streamingAssetsPath/Duelverse`；
  2. 这导致构筑器保存卡组时把 SQLite 写入 `.app/Contents/Resources/Data/StreamingAssets/Duelverse/packs/astral_genesis/duelverse.db`、导出 `.ydk` 写入 `.app` 内部，BYOC 外挂包也去扫描 `.app` 内部的 `user_packs/`；
  3. macOS 下若将 `.app` 移入 `/Applications`、挂载为只读 DMG 或触发 App Translocation，任何保存/BYOC 操作将直接因无写权限报错，且即便有权限也会篡改已签名 Bundle 内容导致 `codesign --verify` 失败。
- **改造方向与技术方案**：
  1. 严格区分 **只读内置内容区（Read-Only Bundle）** 与 **可写用户数据区（Writable User Data）**：
     - 只读基础卡包永远从 `StreamingAssets/Duelverse/packs/`（Editor 下 `content/packs/`）读取，绝不写入；
     - 用户自建卡组数据库固定置于 `Path.Combine(Application.persistentDataPath, "duelverse_user.db")`，首次启动若不存在则自动建表（或从内置库初始化空用户库并继承 `card_asset` 映射），`ExportYdk` 导出到 `Path.Combine(Application.persistentDataPath, "Decks")`；
     - BYOC 外挂扫描器固定扫描 `Path.Combine(Application.persistentDataPath, "user_packs")`（并在大厅/构筑器设置中提供“打开外挂卡包目录”按钮及当前路径提示，Editor 开发模式下同时附加扫描仓库 `content/user_packs/`）；
  2. 大厅加载卡组时同时合并内置只读卡包 `.ydk` 演示卡组与 `duelverse_user.db` 中经规则校验的自定义卡组（卡池则由内置卡包 + 用户外挂包按 `priority` 合并）。
- **预期效果**：无论玩家把 `Duelverse.app` 放在桌面、`/Applications` 还是只读磁盘镜像运行，构筑卡组、导出 `.ydk`、放入外挂卡包均 100% 稳定生效，且应用程序包自始至终保持原始字节与签名完好。
- **量化验收标准**：
  - 对签名版 `Duelverse.app` 执行 `chmod -R a-w Duelverse.app`（全目录只读）并从 `/Applications` 启动：进入构筑器新建 20 卡卡组保存成功、重启后卡组仍在；
  - 将含第 25 张测试卡的外挂包放入 `~/Library/Application Support/Duelverse/Duelverse/user_packs/` 后点击重载（或重启），构筑器可搜出并组入卡组开战；
  - 执行上述全部操作后运行 `codesign --verify --deep --strict Duelverse.app` 退出码严格为 `0`。
- **预计工时**：`0.5 天`

---

#### `[AUD-P0-04]` 3D 怪兽与全息卡板严重穿模、对手卡面反背与文字镜像、特写镜头怼脸穿帮
- **严重级别 / 归属 Gate**：**P0 阻断**（`P2-G3`、`P3-G1`）
- **问题现象与代码/实拍证据**：
  1. **同格双模型穿模**（见实拍 `05-duel-clipping-mirrored-text.png`）：[VisualBoardState.cs:134-148](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L134-L148) 为每张怪兽格卡**既创建了竖立 `HologramCard`（约 1.8m 高黑色/蓝色立体板），又在同一 `(0,0,0)` 原点创建了 3D 怪兽**，导致龙、猎犬、魔法师身体正中间竖着一块穿透模型胸腹的卡板；
  2. **对手文字左右镜像反转**：[VisualBoardState.cs:143](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L143) 将 `root` 整体绕 Y 轴旋转 `yaw = 180`，结果连带子节点 `Card ID`（3D `TextMesh`）与卡面一起转背，从玩家主机位看过去卡号变成反字镜像（如 `22000009`、`20000009`）；
  3. **手牌飞入与场地重叠**：己方手牌飞向 `(sign * (seq - 2) * 1.1, 0.08, -7.1)` 后直到满足 `< 0.0004` 才隐藏，在 `05-duel-clipping-mirrored-text.png` 底部呈现重叠卡号块；
  4. **特写镜头怼脸糊墙**（见实拍 `06-duel-closeup-camera-clipping.png`）：[PresentationTrackExecutors.cs:19](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L19) 所有镜头统一写死 `focus.position + focus.TransformDirection(0, 0.35f, 2.3f)` 并 `LookAt(focus.position)`。由于 `Socket_Mouth` 就在龙嘴前、`2.3m` 距离过近且未区分动作类型，镜头切入时不仅吞掉了龙身、把黑乎乎的 `HologramCard` 背板正贴屏幕中央，还让场上其余卡的大号白色 `Card ID` 占满前景。
- **改造方向与技术方案**：
  1. **分层卡座与卡面姿态规范**：
     - 当怪兽格存在 Tier 1 / Tier 2 3D 怪兽（且非里侧表示）时，**自动隐藏竖立的 `HologramCard` 板**，仅保留贴地的发光星界投影底座圆环（`y = 0.06`）；
     - 仅在 Tier 3 无专属 3D 模型时显示立体全息投影卡，且魔法/陷阱格及所有里侧盖放卡改为**平铺于桌面（或 15° 微倾伏贴地面 `y = 0.12`）**，彻底消除竖板遮挡后排怪兽视线；
  2. **独立朝向与世界信息 Billboard**：
     - 怪兽 3D 模型朝向对手（P0 `yaw = 0`, P1 `yaw = 180`），守备表示时为整只模型/底座切换蓝色守备护盾圈并摆出防御姿态；
     - 所有卡面贴图、全息悬浮小标与 3D 攻击/守备状态牌均独立朝向玩家视角（始终正面可读），移除裸露的巨大白色 `Card ID` `TextMesh`，改为紧凑型小型铭牌（仅显示 `ATK/DEF` 与精简卡名且在演出特写时自动隐藏）；
  3. **多机位电影运镜升级**：
     - 在 [CinemachineTrackExecutor](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L7-L27) 按 `track.action` 差异化配置摄影机参数与缓动插值（禁止生硬瞬间跳切贴脸）：
       - `summon_closeup`：斜前 35° 低角度仰拍（距中心 `4.6m`，高 `+1.4m` 仰望 `+1.35m` 胸部/头部），完整框住 2.6m 怪兽全身与脚下召唤法阵，并略微增加镜深（FOV 38°）；
       - `socket_closeup`（蓄力与攻击发射）：侧前 50° 过肩/侧景双构图（自动根据 `Actor → Target` 方向计算右后或右前侧安全机位，距离 `4.2~5.5m`），同时框住 `Socket_Mouth` 聚能发射与面向敌方的光束轨迹；
       - `negation_closeup`：微斜仰视破坏视角，聚焦怪兽胸部 `Socket_Chest` 崩散瞬间。
- **预期效果**：3D 决斗盘呈现干净立体的战场空间感：每只 3D 怪兽脚踏召唤圆阵威风站在格子上、无任何黑板穿身；双方魔陷与里侧盖卡规整平铺；对手全部公开卡牌文字正向清晰可读；召唤与必杀切换电影镜头时，完整怪兽、法阵、蓄力光球与跨场光束一气呵成入画，绝不怼脸穿帮。
- **量化验收标准**：
  - 抓取正常 1080p 对局总览、召唤瞬间、攻击蓄力/光束命中、被 `90000021` 打断瞬间共 ≥ 5 张实机截图；
  - 人工核对满足：`0` 处模型与全息板几何穿插、`0` 处镜像反转文字、星辉剑龙召唤/攻击特写画面中龙体完整可见且头部/双翼不被近裁剪面切掉、`Card ID` 等杂牌在特写期间完全隐身。
- **预计工时**：`1.5 天`

---

#### `[AUD-P0-05]` VFX 特效为无光晕圆点/方块、独立包禁用了 VFX Graph 且 T-5.4 压力特效被棋盘遮挡
- **严重级别 / 归属 Gate**：**P0 阻断**（`P3-G1`、`P5-G4`）
- **问题现象与代码/实拍证据**：
  1. **特效表现极其简陋**（见实拍 `02-vfx-graph-dots.png` 与 `03-vfx-fallback-squares.png`）：
     - [DuelVfxGraphBuilder.cs:62-99](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L62-L99) 仅构建了极简的 4 节点平面粒子图（无贴图、无尺寸曲线、无拖尾、无能量射线），渲染结果只是散落的平涂圆点；
     - [VfxTrackExecutor](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L53-L54) 生成光束后仅用 `Quaternion.LookRotation` 指了个方向，VFX 固定长为 4m 且没有按 `Vector3.Distance(socket.position, target.position)` 动态对齐距离；
     - URP 管线（`PC_RPAsset.asset` / 场景相机）未生效带 `Bloom` 与 HDR 辉光的 Post-Processing；
  2. **独立包默认强制禁用 VFX Graph**：[DuelVfx.cs:18-20](../client/UnityProject/Assets/Game/VFX/DuelVfx.cs#L18-L20) 写着 `bool useGraph = Application.isEditor || Contains("-duelverseVfxGraph");`，导致所有玩家打开正式 `.app` 永远走低配 Fallback，看不到 GPU VFX Graph；
  3. **Instanced Fallback 存在 GPU 实例化声明缺陷**：[InstancedParticle.shader:32-34](../client/UnityProject/Assets/Game/VFX/Resources/DuelVfx/InstancedParticle.shader#L32-L34) 把 `_BaseColor` 放在了非实例化 `UnityPerMaterial` CBUFFER 中，且仅用无纹理数学圆点，在早期包与部分环境下会显示为实心硬边方块；
  4. **T-5.4 压力测试特效位置在棋盘地下被遮挡**：[PlayerPerformanceRunner.cs:324](../client/UnityProject/Assets/Game/App/PlayerPerformanceRunner.cs#L324) 将 10 个压力特效放在 `y = (index / 8 - 1.5f) * 1.7f`（即 `y = -2.55` 与 `-0.85`），而 `DuelArena` 底板顶面在 `y = -0.02`、底面在 `-0.62`，所有 10 个特效全被大黑桌板完全挡住（所以 `04`–`06` 实机战局截图里看不见它们，性能测试等于跑了空负载遮挡）。
- **改造方向与技术方案**：
  1. **开启 URP 后处理 HDR Bloom**：在 `DuelArena` 与图鉴/展示相机开启 `Post Processing`，挂载共享 `Volume`（`Bloom` Threshold `1.0`、Intensity `0.75`、Scatter `0.65` + `ACES Tonemapping`），所有 VFX 粒子使用 HDR 亮色（`Intensity 2.5~4.5`），开销在 M1 Pro 1080p 约 `< 0.8 ms`；
  2. **制作原创软粒子与符文贴图（全套 ≤ 512×512）**：通过程序化脚本在 `Assets/Game/VFX/Textures/` 生成原创无版权纹理（柔光光晕球 `SoftGlow.png`、放射星芒 `Starflare.png`、旋转双环六芒星界法阵 `AstralRuneCircle.png`、流动光束能量条带 `BeamNoise.png`、`ShockwaveRing.png`）；
  3. **升级 5 套光/暗 VFX Graph（严守单特效粒子 ≤ 2,500）**：
     - `SummonCircle`：地面贴图旋转双层符文魔法阵 Quad + 向上螺旋升腾的能量粒子柱（~400 粒子）；
     - `ChargeOrb`：核心 HDR 脉动光球 + 向心吸入聚能流星拖尾（~500 粒子）；
     - `EnergyBeam`：核心高亮圆柱/交叉光束片 + 外层流动脉冲射线，**在 `VfxTrackExecutor` 与 `EnergyBeam` 中根据 `Vector3.Distance(socket, target)` 动态计算长度并向目标延展至目标胸部**，彻底实现“口吐光束直击敌怪”视觉（~600 粒子）；
     - `ImpactBurst`：命中瞬间中心强闪 + 3D 扩张冲击波圆环 + 飞溅火花重力下坠（~500 粒子）；
     - `NegationSparks`：被陷阱/反击康掉时反向崩碎电弧 + 紫暗熄灭尘埃，并联动怪兽材质 `Duelverse_ToonLit` 的 `_Dissolve` 参数从 `0 → 1` 在 `0.85s` 内完成灼烧溶解消失（~450 粒子）；
  4. **默认在 Metal 上启用 VFX Graph**：将 `DuelVfx.cs` 的 `useGraph` 改为 `SystemInfo.supportsComputeShaders && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && !forceFallback`（即 macOS Metal / Windows DX11+ 默认跑真实 GPU VFX Graph，仅极老核显退回修正版带软粒子贴图 + `UNITY_INSTANCING_BUFFER` 的 Fallback）；
  5. **修正 T-5.4 压力特效位置**：将 [PlayerPerformanceRunner.cs:324](../client/UnityProject/Assets/Game/App/PlayerPerformanceRunner.cs#L324) 的特效坐标改到棋盘正上方空中可见区（例如 `y = 1.2f ~ 2.4f, z = -2f ~ 2f`），确保真正参与 1080p 全屏可见光栅化与填充率压测。
- **预期效果**：在正式 `.app` 中进行游戏时，每次召唤会有清晰旋转发光的魔法阵升腾、攻击蓄力口部汇聚吸入光流、确认命中时一道发光高能光束从龙口精确贯穿目标并爆开冲击波与 0.08s 顿帧震动；若被《星界雷击陷阱》打断，蓄力瞬间崩散、紫黑电弧炸裂、怪兽沿着亮橙灼烧边缘消散消失，真正兑现“《斗罗大陆：魂师对决》级别”视觉冲击力，同时依然跑满 M1 Pro 60 FPS。
- **量化验收标准**：
  - 独立正式 `Duelverse.app`（不传任何特殊命令行参数）中实际运行时，Logger 确认命中 VFX Graph（非 Fallback），且抓拍 5 套特效对比图均无硬边正方形/孤立圆点，具清晰 Bloom 光晕与光束精准落点；
  - 用工具校验 10 个 `.vfx` 资产 `capacity <= 2500`；
  - 修正压力特效可见位置后重跑 T-5.4 `10` 局压测（开启可见 VFX Graph 渲染），依然满足平均 `>= 60 FPS`、`1% Low >= 45 FPS`、单帧 `<= 16.6 ms`、Batches `<= 200`、峰值内存 `<= 3.0 GiB`、10 局增长 `<= 150 MiB`。
- **预计工时**：`2.5 天`

---

#### `[AUD-P0-06]` 最终发版产物路径混乱且 `Builds/` 残留 4.3GB 历史废包
- **严重级别 / 归属 Gate**：**P0 阻断**（`T-5.5`）
- **问题现象与代码/实拍证据**：
  1. 当前 `client/UnityProject/Builds/Duelverse.app`（`316 MiB`，构建于 `10:32`）是旧版开发产物，其内部主二进制仍叫 `Contents/MacOS/UnityProject`；
  2. 真正最新的 T-5.5 签名产物实际放在 `Builds/release-macos-arm64-final/Duelverse.app`（`209 MiB`）与 `Builds/windows-x64-final/`；而 [t55-release-gate.md:54](../docs/validation/t55-release-gate.md#L54) 记录的却是 `release-macos-arm64/Duelverse.app` 与 `windows-x64/Duelverse.exe`；
  3. `client/UnityProject/Builds/` 中还留存 `Duelverse.prior.app`、`Duelverse.shader-failure.app` 等 **15 个过程产物共计 `4.3 GiB`**，极易导致拿错包交付与浪费 M1 Pro 512GB 空间。
- **改造方向与技术方案**：
  1. 在 [DuelversePlayerBuilder.cs](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs) 新增环境变量开关 `DUELVERSE_CLEAN_OUTPUT=1`（仅删除指定目标路径而非全删），并将官方推荐输出路径永久锁定为：`Builds/release-macos-arm64/Duelverse.app` 与 `Builds/release-windows-x64/Duelverse.exe`（或同步写死并在文档中一一对应）；
  2. 提供打包后一键清理旧历史中间 `.app` 的发布脚本（如 `tools/release_clean_builds.sh`），并在发版完成后重出最终包并实测启动。
- **预期效果**：`Builds/` 目录结构干净明确，任意成员或自动化校验工具按文档指明路径拿到的就是唯一、最新的已签名正式版本。
- **量化验收标准**：
  - `ls -la client/UnityProject/Builds/` 下仅存在最终 macOS `.app` 与 Windows `x64` 目录（总构建体积 `< 1 GiB`）；
  - `lipo -archs` 为 `arm64`、`codesign --verify --deep --strict` 通过、可执行文件名为 `Duelverse`、`Info.plist` 与内部代码均为最新整改后提交。
- **预计工时**：`0.2 天`

---

### 二、P1 严重偏差与体验级问题（8 项）

#### `[AUD-P1-01]` 主大厅 UI 按钮严重溢出、卡组名重复与缺乏 3D 展示背景
- **证据**：实拍 `01-lobby-overflow.png`；[SessionFlowUi.cs:15-45](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L15-L45) 面板高度 `620`（底缘 `-310`），而底部 3 个按钮放在 `-330 / -395 / -460` 溢出框外，且 `CanvasScaler` 未设 `matchWidthOrHeight = 0.5f`；[DuelSessionManager.cs:223](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L223) 拼接 `selected.Name + " · " + selected.DeckId` 导致两段都显示 `astral_dragon`；完全缺失 [02-product-and-prototype.md](02-product-and-prototype.md) 2.4 节 P1 设计的左侧 3D 看板怪兽。
- **改造方向**：重构 `SessionFlowUi` 为左右双栏：右侧按钮菜单组使用 Unity `VerticalLayoutGroup` + `ContentSizeFitter` 自动撑开面板高度（零硬编码坐标溢出）；左侧开辟实时 3D 舞台展示当前选中卡组王牌（默认 `90000001` 星辉剑龙呼吸待机 + 粒子并支持鼠标拖拽旋转）；在 `DuelSessionManager` 建立卡组英文 ID → 中文友好名映射（`星辉龙骑` / `暗影秘术`），避免 ID 重复拼接。
- **预期效果**：打开游戏即呈现 3D 王牌怪兽与整洁不溢出的功能菜单，在 16:9（1080p）与 MacBook Pro 16:10 屏幕下布局均对称稳固。
- **量化验收标准**：1920×1080 与 1440×900 两种分辨率窗口抓拍检验，所有按钮的屏幕包围盒 `100%` 位于主菜单面板之内；左侧持续渲染 3D 怪兽且拖拽 200px 模型旋转角度变化 `> 30°`。
- **预计工时**：`0.8 天`

---

#### `[AUD-P1-02]` 决斗场己方 LP 条遮挡手牌、全息卡无卡面视觉、灰盒场地与灰褐天空盒
- **证据**：实拍 `04` / `05` / `06`；[DuelHud.cs:90/161](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L90) 把己方 LP 条锚在底部中央 `y = 175` 正挡在扇形手牌上方甚至在窗口窄高时盖住牌名；[HologramCardVisual.cs:10-18](../client/UnityProject/Assets/Game/Presentation/HologramCardVisual.cs#L10-L18) 在未传入卡图时只有纯色矩形 + 巨大卡号；[DuelArenaBuilder.cs:41-60](../client/UnityProject/Assets/Editor/DuelArenaBuilder.cs#L41-L60) 仅用 3 个单色 `URP/Lit` Cube 材质与 Unity 默认 `Default-Skybox.mat`。
- **改造方向**：
  1. 彻底重组 P2 HUD 四角布局：己方 LP 移至屏幕左下角/右侧边栏、对手 LP 置于左上角、六阶段指示条居中靠上、右下角固定倍速/跳过区、彻底清空底部正中央让给扇形手牌；
  2. 为 `HandFanController` 与 `HologramCardVisual` 设计原创卡框与动态卡面生成器（按通常/效果/同调/魔法/陷阱区分卡框颜色，渲染中文卡名、属性徽标、星级星星、ATK/DEF 与原创属性底纹），不再裸露纯黑/纯蓝块；
  3. 美化决斗盘环境：将 `Default-Skybox.mat` 替换为原创深空星界渐变/星云 Skybox 材质，为盘面格子制作带科幻描边发光线框的程序贴图与分层材质，适当加点光源突出战场中心立体感。
- **预期效果**：手牌与 LP 互不干涉、清晰美观；Tier 3 全息卡与手牌一看就能认出卡种、卡名与攻防；战场脱掉“单色灰盒味”，符合二次元星界幻想风格。
- **量化验收标准**：1~10 张手牌及全屏状态实拍下 UI Rect 无任何交叠；全息卡与手牌正确显示中文卡名与卡种色框；Battle 阶段总场景 `Batches <= 200`。
- **预计工时**：`1.2 天`

---

#### `[AUD-P1-03]` 二次元着色器 `Duelverse_ToonLit` 未应用到战场怪兽 + 音效仅为正弦波蜂鸣
- **证据**：[MonsterVisualFactory.cs:56-82](../client/UnityProject/Assets/Game/Presentation/MonsterVisualFactory.cs#L56-L82) 把导入的 glTF 材质全部替换成了 `Universal Render Pipeline/Lit`，仓库里辛苦验证过的 [Duelverse_ToonLit.shadergraph](../client/UnityProject/Assets/Game/Presentation/Duelverse_ToonLit.shadergraph) 在真正决斗与图鉴中**零处使用**；[PresentationTrackExecutors.cs:58-72](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L58-L72) 的 `AudioTrackExecutor` 只生成 0.33 秒的 `330Hz/480Hz` 单音正弦波蜂鸣。
- **改造方向**：
  1. 在 `MonsterVisualFactory` 优先选用支持 SRP/GPU Instancing 的 `Duelverse_ToonLit`（将原模型 `_BaseMap`/`baseColorTexture` 保留绑定，设置统一二阶卡通明暗与边缘发光颜色），并在 `VisualBoardState` 与 `AttackPresentationController` 的 `Destroy` / `AbortedDissipate` 轨迹中用协程通过 `MaterialPropertyBlock.SetFloat("_Dissolve", t)` 在 `0.8s` 内平滑驱动灼烧消散动画；
  2. 将 `AudioTrackExecutor` 升级为加载 `Resources/Audio/` 中的 CC0 或多谐波包络立体声 WAV 音效（分别对应：召唤重低音+号角、蓄力高频扫频、光束持续激光、命中震爆、陷阱打断碎裂、抽牌/按钮清脆 UI 音，且保留程序多波合成作为无资源保底）。
- **预期效果**：场上 3D 怪兽与二次元卡面/特效融为一体呈现赛璐璐质感与边缘光，破坏或攻击被打断时伴随逼真的灼烧溶解消散动画与区分明确的动作音效。
- **量化验收标准**：实机抓拍场上怪兽呈现双色阶明暗+边缘光且无 Shader Error；触发 `90000021` 打断破坏时实测捕获怪兽材质 `_Dissolve` 从 `0` 过渡至 `1`；5 种 `audio.action` 各自加载或合成明显不同频谱的音效。
- **预计工时**：`0.8 天`

---

#### `[AUD-P1-04]` 决斗回放剧场（`P6`）仅为 2D 文本日志，无 3D 盘面复演与真自由摄影机
- **证据**：[ReplayTheatreUi.cs:102-196](../client/UnityProject/Assets/Game/UI/ReplayTheatreUi.cs#L102-L196) 仅在大厅画了文本列表输出，没有进入 `DuelArena.unity`，`ToggleFreeCamera()` 仅改了一个无实质行为的布尔值；实拍见 `08-replay-theatre-text-only.png`。
- **改造方向**：
  1. 将回放剧场分为两段：大厅仅保留紧凑 `.dvr` 选场浏览器（展示双方卡组、胜者、回合数、总步数）；点击【进入 3D 回放】后加载 `DuelArena.unity`；
  2. 在 `DuelArena` 中用 `ReplayPlaybackAdapter` 绑定同一套 `VisualBoardState`、`DuelHud` 与 `DuelPresentationBridge`（并以双视角开放手牌展示区，方便上帝视角观摩双方策略）；
  3. 屏幕下方悬浮精简回放控制栏：重头、播放/暂停、单步推进、`0.5x / 1x / 2x / 4x` 倍速、以及三模式相机切换（`电影自动演出` / `固定战术俯视` / `自由环绕摄影机` — 右键拖拽环绕、滚轮缩放、WASD 平移）。
- **预期效果**：与 [02-product-and-prototype.md](02-product-and-prototype.md) 原型 **P6** 完全一致：可以在真实 3D 决斗盘上重新观赏整局高光演出并自由环绕机位检查场面。
- **量化验收标准**：完成一局对战后进回放剧场，场景成功切至 `DuelArena`，播放中可见 3D 怪兽/血条/演出随响应步进还原；自由摄影机拖拽 200px `Camera.main` 坐标发生可测位移；重放结束最终 LP/回合/盘面与原局 100% 一致，退出回放无残留对象。
- **预计工时**：`1.2 天`

---

#### `[AUD-P1-05]` 墓地/除外区悬停查看详情缺失（`P2-G3`）+ 对局交互弹窗暴露原始卡号
- **证据**：[VisualBoardState.cs:202-219](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L202-L219) 墓地只有不能交互的 `GY 0` 文本、除外区全无渲染对象；[ChainResponseOverlay.cs:134](../client/UnityProject/Assets/Game/UI/ChainResponseOverlay.cs#L134)、[DuelSelectionController.cs:146](../client/UnityProject/Assets/Game/UI/DuelSelectionController.cs#L146)、[DuelActionPanel.cs:66/73/105](../client/UnityProject/Assets/Game/UI/DuelActionPanel.cs#L66) 直接展示 `90000001` 等原始数字代码，新手完全不知道卡片名称与效果。
- **改造方向**：
  1. 在双方墓地（`0x10`）与除外区（`0x20`）放置带物理碰撞体和叠层高度缩放的 3D 卡堆可视化模型及数量标签；鼠标悬停显示该区域顶张公开卡详情，点击弹出轻量级区域浏览器窗口列出全部公开卡并支持悬停看详细效果（严守对对手里侧除外卡屏蔽 `code`）；
  2. 向 `ChainResponseOverlay`、`DuelSelectionController` 与 `DuelActionPanel` 全部注入 `cardCatalog` 字典，在效果选项按钮、祭品选择框、复活墓地选卡窗、战斗阶段起动列表与 `OptionPrompt` 全部显示中文卡名与简要提示文本（同时保留仅自己或公开可见信息的脱敏校验）。
- **预期效果**：打牌过程中任何弹窗都能直接看懂中文卡名（如“发动 星界雷击陷阱”而非“90000021 发动效果 1”），随时把鼠标移到或点击墓地/除外都能查明战损资源。
- **量化验收标准**：墓地与除外区有卡时，悬停显示顶卡详情、点击面板正确列出公开卡而隐藏对手里侧除外卡；对局中连锁/选卡/祭品/起动面板控件文本中不包含纯 8 位原始卡号。
- **预计工时**：`0.6 天`

---

#### `[AUD-P1-06]` 卡组构筑器筛选按钮文案不刷新、缺少“全部类型”、列表排版溢出
- **证据**：[DeckBuilderUi.cs:132-134](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L132-L134) 筛选按钮文案写死（点击 `类型：怪兽` 循环切换条件后，按钮文字永远不会跟着更新）；[L218](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L218) `CycleKind()` 为 `cardKind % 3 + 1`，永远跳回 `1`（无法在 GUI 中重新选回“全部”）；[L203](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L203) 构筑列从父节点中心点 `(y = 0)` 开始往下堆叠且无 `ScrollRect`，卡牌种类一旦超过 10 种就冲出面板底缘；[L189](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L189) 当 BYOC 外挂卡没有登记在 `duelverse.db` 时按 Tier 3 过滤会漏匹配。
- **改造方向**：保存属性/类型/Tier 三个筛选按钮的 `Text` 引用并实时刷新（`类型：全部 / 怪兽 / 魔法 / 陷阱`、`属性：全部 / 光 / 暗...`、`3D：全部 / T1 / T2 / T3`）；`CycleKind()` 改为 `(cardKind + 1) % 4`；三栏已选卡列表顶部对齐并包入 `ScrollRect` + `Mask`；Tier 过滤改用 `tiers.GetValueOrDefault((uint)card.Id, 3)` 与卡片显示保持一致；补充右键点击卡组项快速减 1。
- **预期效果**：筛选交互准确可逆、任意多卡种平滑滚动不溢框、BYOC 外挂卡也能被默认按 Tier 3 正确检索与构筑。
- **量化验收标准**：实机连续点击属性/类型/3D 按钮，按钮文案随内部过滤状态同步切回“全部”与具体项；构造包含 16 种不同卡牌的卡组列表全部收纳在面板可视范围内可滚览；BYOC 新卡在 `tier = 3` 下可正常被筛选出来。
- **预计工时**：`0.4 天`

---

#### `[AUD-P1-07]` 规则查询掩码漏 `QUERY_IS_PUBLIC` 与攻宣状态机边角漏洞
- **证据**：
  1. [NativeStateQuery.cs:31](../engine/Duelverse.EngineAdapter/NativeStateQuery.cs#L31) `flags = 0x40303`（仅含 `CODE=0x1`、`POSITION=0x2`、`ATTACK=0x100`、`DEFENSE=0x200`、`OWNER=0x40000`），**遗漏 `QUERY_IS_PUBLIC (0x100000)`**（虽然 L51 写了读取分支），导致因为效果而临时公开在手牌中的卡 `IsPublic` 永远为 `false`；
  2. [AttackPresentationController.cs:34](../client/UnityProject/Assets/Game/Presentation/AttackPresentationController.cs#L34) 若同一组件多次 `Begin()` 未经过 `ResetController()`，会重复挂载 `director.Completed += OnDirectorCompleted`；[L47](../client/UnityProject/Assets/Game/Presentation/AttackPresentationController.cs#L47) `Abort` 未在 `aborted == null` 时回退使用 `Begin()` 传入的 `abortTemplate`；[L105-L109](../client/UnityProject/Assets/Game/Presentation/AttackPresentationController.cs#L105-L109) 只在 `CommittingImpact` 完结时转为 `Completed`，被无效的 `AbortedDissipate` 播完后永远停在 `AbortedDissipate`。
- **改造方向**：将 `NativeStateQuery.cs:31` 修正为 `0x140303` 并补充公开手牌视角测试；在 `AttackPresentationController.Begin()` 中先执行 `director.Completed -= OnDirectorCompleted;` 再重挂、`Abort()` 优先取 `aborted ?? abortTemplate`、在 `OnDirectorCompleted` 同时将 `AbortedDissipate` 推进到 `Completed`。
- **预期效果**：规则层面公开手牌能准确反映给观察者（非公开依然脱敏），攻击状态机在任何连续攻击与打断切换后均干净收敛至 `Completed`。
- **量化验收标准**：新增 NUnit 单元测试验证公开手牌 `Card.IsPublic == true` 在对方视角可见真实 `CardCode`（未公开手牌仍 `== 0`）；PlayMode 测试验证多次攻击与打断完结后均收敛至 `AttackPresentationState.Completed` 且无重复事件叠加。
- **预计工时**：`0.3 天`

---

#### `[AUD-P1-08]` 客户端缺乏 `.asmdef` 模块隔离 & 运行时零 Addressables 接入
- **证据**：[AGENTS.md §1.1](../AGENTS.md#L9-L17) 强制要求 `Duelverse.Presentation` → `Duelverse.UI & Duelverse.App` 单向隔离，但目前 `client/UnityProject/Assets/Game/` 下**没有任何 `.asmdef`**，全部混编译在全局 `Assembly-CSharp` 中；[06-qa-and-acceptance.md §6.2](06-qa-and-acceptance.md#L30) 与 `T-3.2` / `T-3.9` 要求使用 `Addressables.Release` 动态装卸怪兽模型，但 `Assets/Game/` 中**零 `Addressables` 引用**，目前靠 `MonsterVisualFactory` 序列化阵列直接静态引用所有 Prefab。
- **改造方向**：
  1. 在 `Assets/Game/Presentation/`、`Assets/Game/UI/`、`Assets/Game/App/`（及 `Assets/Editor/`）落地 4 个 `.asmdef` 文件，严格锁定依赖链：`Core + Protocol + EngineAdapter → Presentation → UI / App`（禁止反向依赖或循环引用）；
  2. 改造 [MonsterVisualFactory.cs](../client/UnityProject/Assets/Game/Presentation/MonsterVisualFactory.cs) 与 `MonsterGalleryUi`：按卡号（或 Addressables Key `monster/90000001`）异步加载（`Addressables.LoadAssetAsync<GameObject>`）并维护 `AsyncOperationHandle` 引用计数表，退出决斗回到大厅或关闭图鉴时全部显式调用 `Addressables.Release(handle)`，并在 [DuelversePlayerBuilder.cs](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs) 的 Player 构建前自动调用 `AddressableAssetSettings.BuildPlayerContent()`。
- **预期效果**：任何跨层违规引用直接在 IDE/Unity 编译期报错拦住；决斗结束后 3D 英雄怪兽网格与贴图显存彻底释放，便于未来扩展几十只 Tier 1 怪兽而不爆 16GB 统一内存。
- **量化验收标准**：Unity 与 `.NET` 全工程 0 编译警告与 0 循环引用报错；对局退回大厅后日志打印 `ActiveAddressableMonsterHandles=0`，内存占回落至大厅基线误差内。
- **预计工时**：`1.0 天`

---

### 三、P2 工程卫生、性能验证与文档收尾（5 项）

#### `[AUD-P2-01]` T-5.4 性能实拍取证重跑与口径统一
- **证据**：原 `t54-metal-hud.png` 因含开发者个人桌面信息，已在 `R2-P2-01` 中删除；[t54-performance.md](validation/t54-performance.md) 写 `最大 SetPass=95 / 活跃对象增长=55`，与 [t54-performance.json](validation/t54-performance.json) 实际数字（`90 / 56`）不一致；且第 1 局性能指标受限于当时特效应落位置在棋盘下方不可见。当前有效性能证据见 [t9-performance.json](validation/t9-performance.json)。
- **改造方向**：修复 `AUD-P0-04` 与 `AUD-P0-05` 后，在空闲 MacBook M1 Pro 上启动 1080p 正式/性能包重跑 10 局压测（开启可见 VFX Graph 粒子、Toons 着色与 Bloom 后处理），采集真实决斗盘面战斗爆发瞬间的 `MTL_HUD_ENABLED=1` 截图，并用 Python 脚本直接从 JSON 生成 `t54-performance.md` 保证数字 100% 一致。
- **预期效果 & 验收**：截图真实展示 3D 决斗盘爆发 VFX 瞬间右上角 Metal HUD ≥ 60 FPS；MD 与 JSON 数值零偏差；全部指标满足 [06-qa-and-acceptance.md §6.2](06-qa-and-acceptance.md#L20-L33)。
- **预计工时**：`0.3 天`

#### `[AUD-P2-02]` 超长 `.cs` 文件拆分与 Git 模板垃圾清理
- **证据**：[PlayerPerformanceRunner.cs](../client/UnityProject/Assets/Game/App/PlayerPerformanceRunner.cs)（535 行）、[DuelSessionManager.cs](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs)（454 行）超过 [AGENTS.md](../AGENTS.md#L76) `<= 400 行` 建议；Git 中残留了 URP 默认创建时带入的 `client/UnityProject/Assets/TutorialInfo/`、`Assets/Scenes/SampleScene.unity` 与 `Assets/Readme.asset`。
- **改造方向**：将 `DuelSessionManager` 中的内容包/卡组管理逻辑拆入 `ContentCatalogService.cs`，将 `PlayerPerformanceRunner` 中的统计与报告结构拆入 `PerformanceMetricsCollector.cs`，使两文件降至 350 行以内；从 Git 移除 URP 默认模板残留文件。
- **预期效果 & 验收**：除第三方引用与源码外，自研 `.cs` 文件全部 `<= 400` 行；`Assets/` 仅保留 Duelverse 自有场景与资源。
- **预计工时**：`0.3 天`

#### `[AUD-P2-03]` 工具链校验脚本与联机服务端随机种子/进程清理细修
- **证据**：[check_env_macos.sh](../tools/check_env_macos.sh) 未包含 `blender` 命令校验；[server/gateway/worker.go:305](../server/gateway/worker.go#L305) 用 `SHA256(roomID)` 生成确定性洗牌种子（正式多人局存在可预测起手安全隐患），[L250](../server/gateway/worker.go#L250) `stopProcess` 的超时强杀 goroutine 未 `select` 等待 `<-process.done` 会在正常退出后多余等待 3 秒并尝试向已 Wait 的进程发信号。
- **改造方向**：在 `check_env_macos.sh` 加入 Blender CLI 检测；`worker.go` 正常匹配局改用 `crypto/rand` 生成 4 个非零 `uint64` 随机种子（仅 `--test-mode` 使用确定性种子）；`stopProcess` 的清理协程用 `select { case <-process.done: return; case <-timer.C: ... }` 立即回收。
- **预期效果 & 验收**：`check_env_macos.sh` 能拦截缺少 Blender 的环境；线上两局同玩家不会抽到可预测同序牌；Gateway `go test -race` 全部零竞态通过。
- **预计工时**：`0.2 天`

#### `[AUD-P2-04]` Windows x64 实机运行冒烟验证
- **证据**：`windows-x64-final/` 仅在本机用 `file` / `objdump` 验证了 PE32+ x64 格式及仅依赖系统 `KERNEL32.dll` + UCRT，尚未在真实 Windows 环境下执行启动与对局（因本机无 Wine/Windows 实机）。
- **改造方向**：在 Windows 10/11 x64 真机（或虚拟机 / CI `windows-latest` + 图形渲染校验）实机跑通一次启动、`LibOCGCore` 版本加载、人机打完 1 局、WindBot 切换、构筑保存（验证 `persistentDataPath` 可写性）以及跨机器与 macOS 客户端通过 Go Gateway 联机对战。
- **预期效果 & 验收**：`Player.log` 无缺失 DLL 报错、无 Console Error，跨系统双端联机打完 1 局并记录证据至 [t55-release-gate.md](validation/t55-release-gate.md)。
- **整改结果（2026-12-06 最终）**：本机无原生 Windows，改用 Linux amd64 容器 + Wine 9.0 兼容层实跑当前包——D3D11 渲染管线、MonoManager 程序集、PhysX 初始化、主循环 35–65 秒稳定、大厅 3D 模型与 UI 渲染、日志零异常，实拍与日志见 [t8-release-gate.md](validation/t8-release-gate.md)；复现脚本 `tools/verify_windows_wine.sh`。Wine 的 WinHTTP WebSocket 栈无法连接宿主 Gateway，跨机器联机由 macOS 双进程 R-CHK-06 覆盖，原生 Windows 真机复跑仍待环境具备时补齐。
- **预计工时**：`0.5 天`

#### `[AUD-P2-05]` 文档口径统一与索引更新
- **证据**：[README.md:31](../README.md#L31) 与 [07-implementation-todolist.md:4](07-implementation-todolist.md#L4) 仍写“共 90 条精细任务”（实际为 Phase 0~5 共 42 条编号任务）；[t55-release-gate.md:54](../docs/validation/t55-release-gate.md#L54) 记录的产物路径名（`release-macos-arm64/`、`windows-x64/`）与实际最终目录名（`release-macos-arm64-final/`、`windows-x64-final/`）不一致；两份清单当前均无保留未通过复验的问题追踪说明。
- **改造方向**：整改收尾时同步修正“42 条”描述、锁定唯一发布目录路径，并在 `README.md` 文档导航与 `07-implementation-todolist.md` 纳入本章整改验证闭环。
- **预期效果 & 验收**：文档间目录名、任务总数与实机报告零矛盾，链接 100% 可达。
- **预计工时**：`0.2 天`

---

## 第四章：分阶段整改路线图与排期建议

总计净开发与实测工时约 **8 ~ 11 人日**（建议拆分为 3 个紧扣交付质量的迭代 Sprint 依次推进）：

```mermaid
flowchart TD
    Start(["基于基线 22bdba7 开启整改"]) --> R1

    subgraph R1["Milestone R1：清零功能阻断与安全读写（约 3.5 人日）"]
        A1["AUD-P0-01: 修复图鉴全黑与内存泄漏"]
        A3["AUD-P0-03: 分离用户可写目录与签名包只读区"]
        A2["AUD-P0-02: 重构联机事件流/主线程派发/断线持久化"]
        B7["AUD-P1-07: 修 QUERY_IS_PUBLIC 与攻宣状态机"]
    end

    R1 --> R2

    subgraph R2["Milestone R2：重塑 3D 表现、VFX 特效与交互体验（约 4.5 人日）"]
        A4["AUD-P0-04: 消穿模/去镜像文字/多机位运镜"]
        A5["AUD-P0-05: 实装 VFX Graph/软贴图/Bloom/精准光束"]
        B1["AUD-P1-01 & P1-02: 大厅3D看板/HUD错位与原创卡框"]
        B3["AUD-P1-03 & P1-05 & P1-06: Toon溶解/多层次音效/墓地除外与中文名"]
    end

    R2 --> R3

    subgraph R3["Milestone R3：3D 回放、架构隔离与终极发版复验（约 2.5 人日）"]
        B4["AUD-P1-04: 3D 决斗盘实景回放剧场与真自由相机"]
        B8["AUD-P1-08: 落地客户端 .asmdef 隔离与运行时 Addressables"]
        C1["AUD-P2-01~05: 拆超长类/实拍T54/Windows烟测/统一 Builds 产物"]
        A6["AUD-P0-06: 清理 4.3GB 旧包 & 出最终唯一签名发版"]
    end

    R3 --> Done(["全量 Gate 终极实机复验放行"])
```

---

## 第五章：防“假通过”终极实机验收核对清单

### 5.1 本轮“自动化全绿却实机翻车”的 5 大测试盲区反思

本轮审计之所以在所有 133 项 .NET 测试与全部 PlayMode 脚本均输出 `PASS` 的情况下仍拦截到 6 项 P0 缺陷，根本原因在于测试写法存在以下 5 个典型盲区，后续写验证脚本时必须引以为戒：

1. **只断言组件存在而不验证输出像素**：`MonsterGalleryPlayModeCheck` 只验证了模型/Animator 非空，没有读取渲染后的屏幕/纹理像素，导致 `viewport.color = Color.black` 全黑未被察觉；
2. **绕开真实游戏场景单测独立适配器**：`RemoteWebSocketPlayModeCheck` 在内存中实例化两个裸 `RemoteWebSocketAdapter` 对打，跳过了 `DuelArena` 的 `VisualBoardState` 与 `DuelPresentationBridge`，导致联机模式 3D 棋盘永不刷新的 P0 问题漏网；
3. **同进程内存复用伪造“杀进程重连”**：用 `var prev = adapterA.Connection; adapterA.Dispose()` 测重连，掩盖了真实进程退出后 `RoomId`/`Token` 丢失的漏洞；
4. **在可写仓库目录测打包读写能力**：在 Unity Editor 中对仓库内 `content/` 目录测试构筑保存与 BYOC，无法暴露独立签名 `.app` 在只读环境及破坏 `codesign` 下的致命崩溃；
5. **把压测特效坐标埋在棋盘地板以下**：`PlayerPerformanceRunner` 把 10 个压力特效生成在 `y = -0.85 ~ -2.55`，导致 GPU 未真实对特效做可见片元着色却误报过关。

### 5.2 整改完成后的终极放行核对清单（必须全部手工 + 脚本双确认）

- [x] **R-CHK-01（代码与纯 C# 回归）**：`dotnet test` 135/135 通过；`go vet` 与 `go test -race ./...` 通过；Core/Protocol/EngineAdapter 无 `UnityEngine` 违规引用；自研 `.cs` 均 `<= 400` 行。证据见 [t8-remediation-matrix.md](validation/t8-remediation-matrix.md#L37)。
- [x] **R-CHK-02（只读发布包可写隔离与 BYOC）**：正式包设为只读后启动成功、包内新增文件 `0`、`codesign --verify --deep --strict` 仍通过；构筑与 BYOC 保存/读取全部走 `persistentDataPath`，`-deckBuilderCheck`、`-byocCheck` PASS。
- [x] **R-CHK-03（3D 图鉴与 3D 决斗视效肉眼验收）**：`-monsterGalleryCheck`、`-visualBoardCheck` 零 Error/Warning；二轮整改后的实拍见 [macOS 大厅](validation/audit-r2/t9-macos-lobby.png) 与 [Wine 决斗盘](validation/audit-r2/t9-windows-wine-arena.png)；大厅黑屏回归已修复（相机以模型世界位置为焦点 + Player 安全材质转换）。
- [x] **R-CHK-04（VFX 粒子与打断溶解实拍）**：`-duelVfxGraphCheck`、`-duelVfxFallbackCheck`、`-attackPresentationCheck` 全 PASS；二轮整改后的 10 个 VFX Graph 出像素检查与连续光束实拍见 [t9-release-gate.md](validation/t9-release-gate.md) 与 [t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png)。
- [x] **R-CHK-05（3D 回放剧场）**：`-replayTheatreCheck` 验证自动存档、确定性 3D 复演、暂停、倍速与自由相机 PASS。
- [x] **R-CHK-06（真双进程联机与真强杀重连）**：两份独立 Development `.app` 进程经 Gateway 联机，座位 0 在 30 次决策后被 `kill -9`，重启后按持久化凭据回到原房间并从 `last-sequence=225` 续局，双方均正常终局；证据 [a-result.json](validation/audit/rchk06-a-result.json)、[b-result.json](validation/audit/rchk06-b-result.json)。历史进程日志已清理，当前有效 `kill -9` 证据见 [t9-remote-a-result.json](validation/audit-r2/t9-remote-a-result.json)。
- [x] **R-CHK-07（M1 Pro 真战场性能与双端发版合规）**：macOS 部分已通过（**322.30 FPS / 1% Low 129.84 / 3.103 ms / Batches 116 / 峰值 570.9 MiB / 十局增长 1.34 MiB / Error 0 / Warning 0**，见 [t8-performance.md](validation/t8-performance.md)）；13 项 PlayMode 套件 PASS 见 [t8-playmode-suite.md](validation/t8-playmode-suite.md)，发版验收见 [t8-release-gate.md](validation/t8-release-gate.md)；Windows x64 当前包经 Linux amd64 容器 + **Wine 9.0 兼容层实跑**：D3D11 渲染、Mono 程序集、PhysX、大厅渲染与 35–65 秒主循环稳定、日志零异常，实拍 [windows-wine-lobby.png](validation/audit/windows-wine-lobby.png)、日志 [windows-wine-player.log](validation/audit/windows-wine-player.log)。原生 Windows 真机与 Wine WinHTTP 联机限制保留在已知限制中。
