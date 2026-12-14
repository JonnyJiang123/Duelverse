# 第三章：移动端宏观技术架构与可扩展设计

> **写给小白的话**：  
> 为什么当前仓库 16,848 行代码里接近 **88% 可以直接搬到 Android 手机**、甚至不需要重写核心决斗？因为我们在最初立项时就把**规则引擎、协议解码、双轨状态、3D 表演、UI 交互和资产加载**装进了严格隔离的"单向盒子"里。这一章展现改造后的**移动端六层技术架构**，让你清楚每一步迁移要动哪一层、不动哪一层。

---

## 3.1 移动端六层宏观系统架构图

```mermaid
flowchart TD
    subgraph L1["L1 · 移动端交互与安全区 UI 层 (Duelverse.UI)"]
        Lobby["大厅与设置 UI / 构筑器 / 图鉴 / 回放"]
        ArenaHUD["横屏触控 HUD / 长按点击详图抽屉 / 连锁浮层"]
        SafeInput["SafeAreaFitter + MobilePointerInput (单指/双指/返回键)"]
    end

    subgraph L2["L2 · 轻量 3D 表现与功耗治理层 (Presentation & VFX)"]
        Director["PresentationDirector 演出总控"]
        Aggregator["SemanticEventAggregator 语义聚合器"]
        TrackMgr["TrackPlayer: Camera / Anim / Pooled Shuriken / Cached 22kHz Audio"]
        VisualFactory["MonsterVisualFactory (低面LOD + Tier3全息)"]
        Power["MobilePowerGovernance (30FPS / OnDemandRendering / No-Auto-PhysX)"]
    end

    subgraph L3["L3 · 客户端双轨状态与移动生命周期 (Duelverse.Core & App)"]
        Session["DuelSessionManager (OnApplicationPause / 恢复同步)"]
        AuthState["AuthoritativeDuelState 权威规则快照"]
        VisualState["VisualBoardState 视觉盘面态"]
        Recorder["ReplayRecorder (.dvr 录像)"]
        Unpacker["AndroidContentUnpacker (首启解压 + 512MB 配额守卫)"]
    end

    subgraph L4["L4 · 规则引擎抽象、协议与进程内 AI (EngineAdapter & WindBotCore)"]
        IAdapter["IDuelEngineAdapter 统一接口"]
        LocalImpl["LocalOcgCoreAdapter"]
        RemoteImpl["RemoteWebSocketAdapter (WiFi/5G重连)"]
        Framer["OcgMessageFramer (v11.0 协议解包)"]
        InProcBot["Duelverse.WindBotCore (InProcessWindBotAdapter · 零子进程)"]
    end

    subgraph L5["L5 · Android arm64-v8a 原生原生库 (16KB 页对齐)"]
        LibOcg["libocgcore.so + Lua (AGPL-3.0)"]
        LibSqlite["libsqlite3.so (Public Domain · 绕开系统限制)"]
    end

    subgraph L6["L6 · 沙盒数据与轻量资产层 (Android Sandbox & ASTC)"]
        CDB["builtin_content/: cards.cdb + duelverse.db + lua"]
        Packs["SAF user_packs/ (BYOC <= 512MB)"]
        Addr["Addressables (ASTC 6x6/8x8 压缩 Bundle)"]
    end

    L1 --> L3
    L1 --> L2
    L2 --> L3
    L3 --> L4
    LocalImpl --> Framer
    LocalImpl --> LibOcg
    L3 --> InProcBot
    L4 --> L6
    Unpacker --> L6
    L2 --> Addr
    Power --> L2
```

### 通俗解读：各层职责与移动端变更焦点
1. **原生层（L5）**：在 Android 上是编译好 16KB 页对齐的 `libocgcore.so` 与 `libsqlite3.so`，**业务行为与 PC 版 100% 等价**。
2. **适配器、协议与 AI 层（L4）**：纯 C# 代码零改直接编入 IL2CPP；唯一大升级是将 70MB 外部 `WindBotWorker` 进程内化为 **`Duelverse.WindBotCore`**，既保智商又省 70MB 包体！
3. **双轨状态与沙盒数据（L3 & L6）**：增加 `AndroidContentUnpacker` 把 APK 里的压缩资产解到 `persistentDataPath`，加上 `512 MB` 存储配额守护和 Android 切后台状态暂停/恢复保护。
4. **轻量表现与功耗治理层（L2）**：去掉 VFX Graph Compute 与 HDR，全部改用对象池化 Shuriken、ASTC 压缩贴图、22kHz 缓存音效，配合 `MobilePowerGovernance` 把 CPU 压到 **≤ 20%**。
5. **移动端触控 UI 层（L1）**：全量接入 `SafeAreaFitter` 与 `MobilePointerInput`，抹除对鼠标、悬停和键盘的隐式依赖。

---

## 3.2 两阶段架构演进（移动端本地零服务器 → 弱网权威联机）

通过 **`IDuelEngineAdapter`** 接口，单机与联机上层 UI 及 3D 演出代码**一行都不用重写**，只需切换适配器实现：

### Phase 0 ~ 4 + 移动端单机闭环（离线全功能可玩）

```mermaid
flowchart LR
    UI["Android 触控 UI 与 3D 战场"] --> Core["DuelSessionManager"]
    Core --> Adapter["LocalOcgCoreAdapter"]
    Adapter --> Bridge["IL2CPP AOT P/Invoke"]
    Bridge --> Native["libocgcore.so + libsqlite3.so (arm64-v8a)"]
    Native --> Data["persistentDataPath 解压卡库 + SAF BYOC"]
    Core --> Bot["HeuristicDuelBot 或 InProcessWindBotAdapter"]
```

### Phase 5：服务端权威联机架构（适配手机 Wi-Fi / 5G 与切后台重连）

```mermaid
flowchart TD
    PhoneA["玩家A Android客户端 (RemoteWebSocketAdapter)"] -->|"WebSocket (支持adb reverse/WiFi/5G)"| GW["Go WebSocket Gateway (120s 移动重连宽限)"]
    PhoneB["玩家B Android/桌面客户端 (RemoteWebSocketAdapter)"] --> GW
    GW --> Room["Room & Matchmaking Service"]
    Room --> Worker["独立 C++ Duel Worker 进程\n(每个房间隔离 OCGCore)"]
    Worker -->|"AGPL隔离边界: 公开服务端源码"| CoreEngine["libocgcore.so + Lua"]
    Room --> PG["PostgreSQL / 状态存储"]
    Room --> ReplayStore["对象存储 (回放流水 .dvr)"]
```

- **移动端重连增强**：手机玩家切回桌面接电话或穿过电梯从 Wi-Fi 切换至 5G 时，Go Gateway 通过 **120 秒重连宽限** + 每席位 256 帧历史缓冲保留房间；手机切回前台（`OnApplicationPause(false)`）时，`RemoteWebSocketAdapter` 自动跳过指数退避立即发送 `RECONNECT`，补齐漏帧或全量快照瞬间恢复战局！

---

## 3.3 核心架构机制：规则态与演出态双轨解耦（移动端无卡死保障）

```mermaid
sequenceDiagram
    actor Player as 玩家A(手机触控)
    participant UI as 触控决斗UI
    participant Core as AuthoritativeDuelState
    participant Engine as libocgcore.so
    participant Director as PresentationDirector

    Player->>UI: 单指自星辉剑龙拖拽攻击箭头至敌方怪兽
    UI->>Engine: OCG_DuelSetResponse(攻击宣言)
    Engine-->>Core: 吐出 MSG_ATTACK + MSG_SELECT_CHAIN(询问对手)
    Core->>Director: 派发语义事件 [AttackDeclared]
    Director->>Director: 播放抬手蓄力 → 进入 ChargeHold 呼吸循环

    alt 分支1: 对手发动陷阱卡连锁无效并破坏
        Engine-->>Core: MSG_CHAINING → MSG_ATTACK_DISABLED → MSG_MOVE(送墓)
        Core->>Core: 权威快照秒变: 星辉剑龙已在墓地
        Core->>Director: [ChainActivated] → [AttackNegated] → [MonsterDestroyed]
        Director->>Director: 打断蓄力 → 播陷阱特写 → 池化粒子消散与溶解!
    else 分支2: 对手放弃连锁, 攻击命中!
        Engine-->>Core: MSG_DAMAGE_STEP_START → MSG_DAMAGE(-500) → MSG_MOVE
        Core->>Core: 权威快照秒变: 对手LP=7500, 敌怪进墓地
        Core->>Director: [AttackCommitImpact] → [DamageApplied]
        Director->>Director: 解除悬挂 → 光束贯穿 + Hitstop + 扣血跳字!
    end

    Note over Player,Director: 玩家点击右上角 [跳过⏭] 或手机切后台恢复:
    Player->>Director: RequestSkipCurrent()
    Director->>Core: 读取最新 AuthoritativeDuelState
    Director->>Director: 停止粒子归还对象池 → 盘面 100% 瞬间对齐权威快照!
```

---

## 3.4 工程目录结构与 `.asmdef` 单向依赖隔离图

### 3.4.1 Monorepo 仓库目录树（移动端就绪版）

```text
Duelverse/
├── AGENTS.md                           # AI Coding 铁律（含 RAM<=512MB/CPU<=20%/Disk<=1GB）
├── README.md                           # 仓库总入口（Android 构建 + M1 Pro 宿主说明）
├── THIRD_PARTY_NOTICES.md              # 开源协议清单 (AGPL-3.0 / Public Domain SQLite / SIL OFL / CC0)
├── engine/                             # 【纯 C++/C# 规则与适配层，零 Unity 依赖】
│   ├── ocgcore/                        # edo9300/ygopro-core 子模块源码
│   ├── windbot-ignite/                 # ProjectIgnis/WindBot-Ignite 子模块源码
│   ├── Duelverse.Core/                 # 权威状态机、双轨模型、回放记录、SQLite 仓储、BYOC加载
│   ├── Duelverse.Protocol/             # EDOPro v11.0 二进制解包器 & DTO
│   ├── Duelverse.WindBotCore/          # 纯 C# 进程内 WindBot 策略库 (无独立可执行运行时)
│   ├── Duelverse.EngineAdapter/        # IDuelEngineAdapter + OcgCore P/Invoke + InProcessWindBotAdapter
│   ├── Duelverse.WindBotWorker/        # (可选) 桌面/测试用外置 Worker 工程
│   └── Duelverse.Tests/                # NUnit 单元测试 & 百局自动化回归 (dotnet test 2秒跑通)
├── client/
│   └── UnityProject/                   # Unity 6 LTS 客户端工程 (Android 首发)
│       └── Assets/
│           ├── AddressableAssetsData/  # Addressables 配置 + link.xml (IL2CPP High Stripping 保活)
│           ├── Plugins/
│           │   ├── Android/arm64-v8a/  # libocgcore.so + libsqlite3.so (16KB ELF 页对齐)
│           │   ├── macOS/libocgcore.dylib  # M1 Pro 编辑器/PlayMode 本地调试库
│           │   └── Windows/            # 桌面交叉参考插件
│           ├── Settings/               # Mobile_RPAsset (URP Mobile SDR 主配置)
│           └── Game/
│               ├── CoreLinks/          # 纯 C# 包引用入口
│               ├── VFX/                # 对象池化 Shuriken 特效 (Mobile禁用VFX Graph Compute)
│               ├── Arena/              # 3D 决斗盘、BoardLayoutConfig、OS优先字体 UiFontProvider
│               ├── Presentation/       # PresentationDirector、半精度 ToonLit、低面工厂
│               ├── Monsters/           # AstralGenesis 移动端减面+ASTC资产 (发布剔除 PoC/)
│               ├── UI/                 # SafeAreaFitter、MobilePointerInput、6大横屏触控界面
│               └── App/                # AndroidContentUnpacker、MobilePowerGovernance、DiskQuotaGuard
├── content/
│   ├── packs/astral_genesis/           # 内置 24 张原创卡 (打包期压为 content-bundle.zip)
│   ├── shared/ignis/                   # constant.lua / utility.lua / proc_synchro.lua
│   └── user_packs/                     # 桌面测试 BYOC；手机端在 persistentDataPath/user_packs
├── asset-pipeline/                     # M1 Pro 本地 Blender CLI 移动端减面与 LOD 质检脚本
├── server/                             # Phase 5 Go WebSocket Gateway + C++ Duel Worker
├── tools/
│   ├── check_env_android_macos.sh      # M1 Pro + Android SDK/NDK + adb 一键自检
│   ├── build_ocgcore_android.sh        # Android arm64-v8a libocgcore.so 编译 (16KB对齐)
│   ├── build_sqlite_android.sh         # Android arm64-v8a libsqlite3.so 编译 (16KB对齐)
│   ├── build_ocgcore_macos.sh          # M1 Pro 本地单测宿主 dylib 编译
│   └── verify_android_adb.sh           # 真机 ADB 全自动验收 (PSS / CPU% / 磁盘 / 16KB页)
└── docs/                               # 本设计实现全书 + 迁移方案(11) + 移动端用例(12)
```

### 3.4.2 Unity Assembly Definition (`.asmdef`) 单向依赖图

```mermaid
flowchart BT
    Core["Duelverse.Core\n(纯 C# · 零引擎依赖)"]
    Protocol["Duelverse.Protocol\n(纯 C# · 零引擎依赖)"]
    WindBotCore["Duelverse.WindBotCore\n(纯 C# · 零进程依赖)"]
    Adapter["Duelverse.EngineAdapter\n(纯 C# · P/Invoke + InProcessBot)"]
    VFX["Duelverse.VFX\n(对象池化 Shuriken)"]
    Arena["Duelverse.Arena\n(棋盘坐标 + 字体)"]
    Pres["Duelverse.Presentation\n(URP Mobile / 演出导演)"]
    UI["Duelverse.UI\n(SafeArea / 触控 UI)"]
    App["Duelverse.App\n(APK解压 / 电源治理 / 入口)"]

    Protocol --> Core
    WindBotCore --> Core
    Adapter --> Protocol
    Adapter --> WindBotCore
    Adapter --> Core
    Pres --> VFX
    Pres --> Arena
    Pres --> Core
    Pres --> Adapter
    UI --> Core
    UI --> Pres
    UI --> Arena
    App --> UI
    App --> Pres
    App --> Arena
    App --> Adapter
```

---

## 3.5 面向长期迭代的 5 大可扩展插槽设计（移动端就绪版）

1. **插槽 1：规则引擎抽象接口 `IDuelEngineAdapter`**
   - 保持 `InitializeDuel`、`StepUntilAwaitingOrEnd`、`SubmitResponse`、`QueryAuthoritativeSnapshot` 纯净接口；在单机（`LocalOcgCoreAdapter`）、3D 回放（`ReplayPlaybackAdapter`）、移动端弱网联机（`RemoteWebSocketAdapter`）之间无缝切换。
2. **插槽 2：BYOC 外挂卡包加载器 `CardPackLoader` + 移动 SAF 适配器**
   - 桌面和手机沙盒同样扫描 `builtin_content/packs/` 与 `persistentDataPath/user_packs/` 下的 `pack.json`（`schemaVersion: 1`），手机端额外经 `DiskQuotaGuard` 校验可用空间（`user_packs + replays + cache <= 512 MB`）。
3. **插槽 3：卡牌逻辑 ID 与 3D 视觉皮肤解耦**
   - `card_asset` 表的 `(card_id, skin_id)` 映射严格脱离规则脚本；同一王牌怪兽可按移动端性能档加载 LOD0/LOD1 或全息卡皮肤。
4. **插槽 4：数据驱动演出轨道执行器 `ITrackExecutor`**
   - `"camera"` → `CinemachineTrackExecutor`
   - `"animation"` → `AnimatorTrackExecutor`
   - `"vfx"` → `VfxTrackExecutor`（移动端统一走对象池化 Shuriken，免除 Compute 着色器开销）
   - `"audio"` → `AudioTrackExecutor`（22kHz 单声道缓存复用）
   - `"hitstop"` → `TimeScaleHitstopExecutor`
   - 预留 `"haptics"` → `MobileHapticsExecutor`（通过可开关轻震动强化必杀打击感）。
5. **插槽 5：AI 决策策略接口 `IDuelBot`**
   - 轻量级 `HeuristicDuelBot`（入门陪练）与同进程 `InProcessWindBotAdapter`（进阶 AI）实现同一 `IDuelBot` 接口，**彻底消除手机端跨进程开销**。

---

## 3.6 权威状态与信息迷雾（Fog of War）安全边界（100% 保留）

无论单机人机还是手机联机，始终通过 `QueryAuthoritativeSnapshot(int viewerTeam)` 严格脱敏：

| 字段 / 区域 | 对己方客户端 (`viewerTeam == owner`) | 对对手客户端 (`viewerTeam != owner`) | 盖放后翻开 / 公开时 |
| :--- | :--- | :--- | :--- |
| **己方/对手 LP、阶段、回合数** | 完整下发 | 完整下发 | 完整下发 |
| **己方手牌** | 完整下发 `code` 与可操作标识 | **仅下发数量与占位符 (`code = 0`)** | 因效果公开时下发真实 `code` |
| **场上表侧表示卡牌** | 完整下发 | 完整下发 | 完整下发 |
| **场上里侧盖放怪兽/魔陷** | 控制者可见真实 `code` | **强制遮罩为 `code = 0`（仅传卡背）** | `MSG_POS_CHANGE` / `MSG_CHAINING` 揭晓 |
| **双方卡组剩余顺序** | **仅下发 `deckCount`** | **仅下发 `deckCount`** | 检索/展示时按需同步公开列表 |
| **双方墓地 / 表侧除外区** | 完整下发 | 完整下发 | — |
