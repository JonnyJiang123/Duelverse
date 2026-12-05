# 第三章：宏观技术架构与可扩展设计

> **写给小白的话**：  
> 为什么很多个人开发者用 AI 写 Unity 游戏，写到第 3 周就开始"改一个按钮、战斗就卡死"？因为所有逻辑全都揉在了一起。  
> 这一章讲清楚 Duelverse 的"四梁八柱"：怎么把**规则引擎、状态同步、3D 表演、美术资源**彻底拆开装进各自的盒子里，做到"今天写完单机，明天想改皮肤、加 100 张新卡、甚至改成联机，都不用重写旧代码"。

---

## 3.1 六层宏观系统架构图

```mermaid
flowchart TD
    subgraph L1["L1 · 交互与界面层 (Duelverse.UI)"]
        Lobby["大厅与卡组构筑 UI"]
        ArenaHUD["决斗盘 HUD / 悬浮详情 / 连锁弹窗"]
        LabUI["3D 图鉴实验室 / 回放控制器"]
    end

    subgraph L2["L2 · 视觉表现与演出层 (Duelverse.Presentation)"]
        Director["PresentationDirector 演出总控"]
        Aggregator["SemanticEventAggregator 语义聚合器"]
        TrackMgr["TrackPlayer: Camera / Anim / VFX / Audio / Hitstop"]
        VisualFactory["MonsterVisualFactory 三级降级工厂"]
    end

    subgraph L3["L3 · 客户端业务与双轨状态层 (Duelverse.Core)"]
        Session["DuelSessionManager 决斗会话"]
        AuthState["AuthoritativeDuelState 权威规则快照"]
        VisualState["VisualBoardState 视觉盘面态"]
        Recorder["ReplayRecorder (.dvr 录像)"]
    end

    subgraph L4["L4 · 规则引擎抽象与协议层 (EngineAdapter & Protocol)"]
        IAdapter["IDuelEngineAdapter 统一接口"]
        LocalImpl["LocalOcgCoreAdapter (Phase 0-4)"]
        RemoteImpl["RemoteWebSocketAdapter (Phase 5)"]
        Framer["OcgMessageFramer (v11.0 协议解包)"]
    end

    subgraph L5["L5 · 原生规则核心与AI (Native & Bot)"]
        LibOcg["libocgcore.dylib / ocgcore.dll + Lua"]
        Bot["HeuristicDuelBot / WindBot-Ignite"]
    end

    subgraph L6["L6 · 数据与资产基础设施 (Content & Assets)"]
        CDB["SQLite: cards.cdb + duelverse.db"]
        Packs["BYOC 外挂卡包 (.lua / json)"]
        Addr["Unity Addressables (3D Prefab / VFX)"]
    end

    L1 --> L3
    L1 --> L2
    L2 --> L3
    L3 --> L4
    LocalImpl --> Framer
    LocalImpl --> LibOcg
    L3 --> Bot
    L4 --> L6
    L2 --> Addr
```

### 通俗解读：各层只干自己的事
1. **规则引擎层（L5）**：就像球赛里的**铁面裁判**——只算"谁扣血、哪张牌能发动、连锁怎么结"，**完全不懂 3D 模型和特效**。
2. **适配器与协议层（L4）**：就像**翻译官**——把裁判吐出来的 C++ 二进制暗号翻译成干净的 C# 事件对象。
3. **双轨状态层（L3）**：就像**记分牌 + 演出提示卡**——记住"现在到底该谁操作"，并且把"真实血量"和"屏幕上正在播动画的血量"分开保存。
4. **电影演出层（L2）**：就像**转播导演**——接到"星辉剑龙发动必杀"的事件，去读 JSON 剧本，指挥摄影机拉近、怪兽张嘴、放光束、震动屏幕。
5. **UI 界面层（L1）**：就像**观众手里的遥控器与字幕**——显示血量、卡片描述和确认弹窗。

---

## 3.2 两阶段架构演进（先本地零服务器 → 后平滑联机）

我们坚决避免第一天就搭微服务、Redis、K8s。通过 **`IDuelEngineAdapter`** 接口，客户端代码在两个阶段**一行都不用重写**，只需要在启动配置里把适配器实现切换一下：

### Phase 0 ~ Phase 4：本地单机极简闭环（0 服务器依赖）

```mermaid
flowchart LR
    UI["Unity 界面与 3D 战场"] --> Core["DuelSessionManager"]
    Core --> Adapter["LocalOcgCoreAdapter"]
    Adapter --> Bridge["P/Invoke Native Bridge"]
    Bridge --> Native["libocgcore.dylib (arm64)"]
    Native --> Data["SQLite + 本地 Lua 脚本"]
    Core --> Bot["本地 AI (Heuristic / WindBot)"]
```

### Phase 5：服务端权威联机架构（防止客户端作弊）

```mermaid
flowchart TD
    PlayerA["玩家A Unity客户端 (RemoteWebSocketAdapter)"] --> GW["Go WebSocket Gateway"]
    PlayerB["玩家B Unity客户端 (RemoteWebSocketAdapter)"] --> GW
    GW --> Room["Room & Matchmaking Service"]
    Room --> Worker["独立 C++ Duel Worker 进程<br/>(每个房间隔离或池化 OCGCore)"]
    Worker -->|"AGPL隔离边界: 完整公开服务端源码"| CoreEngine["libocgcore.so + Lua"]
    Room --> PG["PostgreSQL (玩家/卡组/战绩)"]
    Room --> ReplayStore["对象存储 (回放流水 .dvr)"]
    CDN["CDN (Addressables 3D资产包)"] --> PlayerA
    CDN --> PlayerB
```

- **为什么用独立 C++ Duel Worker 进程？**  
  因为玩家或外部卡包的自定义 Lua 脚本万一有死循环或内存越界，独立 Worker 崩溃只会影响那一局，**绝不会拖垮整个 Go 联机大厅服务器**；同时方便按局限制 CPU 与内存上限。

---

## 3.3 核心架构机制：规则态与演出态双轨解耦（解决规则与动画冲突）

> **为什么这是整个项目最关键的设计？**  
> 因为在游戏王规则里：**你宣布攻击的那一刻，战斗还没有发生！** 对手随时可以拍出一张《星界雷击陷阱》把你的怪兽炸掉。如果一开始就播完整劈砍动画，炸了之后画面怎么圆回来？

我们的解决方案是**把一次攻击拆成两段信号 + 状态快照对齐**：

```mermaid
sequenceDiagram
    actor Player as 玩家A
    participant UI as 决斗UI
    participant Core as AuthoritativeDuelState<br/>(权威规则态)
    participant Engine as OCGCore 引擎
    participant Director as PresentationDirector<br/>(演出调度器)

    Player->>UI: 点击星辉剑龙攻击对手怪兽
    UI->>Engine: OCG_DuelSetResponse(攻击宣言)
    Engine-->>Core: 吐出 MSG_ATTACK + MSG_SELECT_CHAIN(询问对手)
    Core->>Director: 派发语义事件 [AttackDeclared]
    Director->>Director: 播放 0~0.8s 抬手蓄力 → 进入 ChargeHold 呼吸循环等待!

    alt 分支1: 对手发动陷阱卡连锁无效并破坏
        Engine-->>Core: 吐出 MSG_CHAINING → MSG_ATTACK_DISABLED → MSG_MOVE(进墓地)
        Core->>Core: 权威快照秒变: 星辉剑龙已在墓地
        Core->>Director: 派发 [ChainActivated] → [AttackNegated] → [MonsterDestroyed]
        Director->>Director: 打断 ChargeHold → 播陷阱特写 → 播能量消散与破碎!
    else 分支2: 对手放弃连锁, 攻击命中!
        Engine-->>Core: 吐出 MSG_DAMAGE_STEP_START → MSG_DAMAGE(-500) → MSG_MOVE
        Core->>Core: 权威快照秒变: 对手LP=7500, 敌怪进墓地
        Core->>Director: 派发 [AttackCommitImpact] → [DamageApplied]
        Director->>Director: 解除悬挂 → 爆出 1.5~3.2s 光束贯穿 + 顿帧 + 扣血跳字!
    end

    Note over Player,Director: 玩家在任意时刻按下 [跳过 Space]:
    Player->>Director: RequestSkipCurrent()
    Director->>Core: 读取最新 AuthoritativeDuelState
    Director->>Director: 立即停止粒子与镜头 → 瞬移盘面完全对齐权威快照!
```

---

## 3.4 工程目录结构与 Unity Assembly Definition 隔离图

### 3.4.1 Monorepo 仓库目录树

```text
duel-world/ (即 Duelverse 根目录)
├── AGENTS.md                           # AI Coding 与开发者铁律
├── README.md                           # 仓库总入口
├── THIRD_PARTY_NOTICES.md              # 开源协议清单 (AGPL-3.0 / MIT / CC0)
├── engine/                             # 【纯 C++/C# 规则与适配层，零 Unity 依赖】
│   ├── ocgcore/                        # edo9300/ygopro-core 子模块源码
│   ├── Duelverse.Core/                 # 权威状态机、双轨模型、回放记录、AI接口
│   ├── Duelverse.Protocol/             # EDOPro v11.0 二进制解包器 & 强类型消息DTO
│   ├── Duelverse.EngineAdapter/        # IDuelEngineAdapter + OcgCore P/Invoke 桥接
│   └── Duelverse.Tests/                # NUnit 单元测试 & 100局自动化回归测试
├── client/
│   └── UnityProject/                   # Unity 6 LTS 客户端工程
│       └── Assets/
│           ├── Plugins/
│           │   ├── macOS/libocgcore.dylib   # Apple Silicon arm64 原生库
│           │   └── Windows/ocgcore.dll      # Windows x64 交叉支持
│           └── Game/
│               ├── CoreLinks/          # 引用/同步 engine/ 纯C#代码的 .asmdef 入口
│               ├── Presentation/       # PresentationDirector / 轨道执行器 / JSON解析
│               ├── Monsters/           # Tier1-3 怪兽Prefab、骨骼模板、Socket规范
│               ├── Arena/              # 3D 决斗盘、格子坐标配置、灯光材质
│               ├── VFX/                # URP VFX Graph / Shader Graph 通用特效库
│               ├── Audio/              # 音效/BGM/Mixer 管理
│               ├── UI/                 # 6大界面 (Lobby / HUD / Chain / Deck / Lab / Replay)
│               └── Tests/              # Unity PlayMode 冒烟测试
├── content/
│   ├── packs/
│   │   └── astral_genesis/             # 官方内置 24 张原创卡包 (零侵权可开箱即玩)
│   │       ├── pack.json
│   │       ├── cards.cdb
│   │       ├── scripts/                # c90000001.lua ~ c90000024.lua
│   │       ├── presentations/          # 卡片演出绑定与技能剧本 JSON
│   │       └── decks/                  # 2套开箱即玩 .ydk 演示卡组
│   └── user_packs/                     # BYOC 用户外挂卡包默认扫描目录 (.gitignore忽略大资源)
├── asset-pipeline/                     # 【M1 Pro 本地 Python + Blender CLI 流水线】
│   ├── scripts/process_monster.py      # 自动缩放、对齐脚底、减面、补Socket、质检
│   ├── templates/                      # 6类标准骨架参考文件
│   └── requirements.txt
├── server/                             # 【Phase 5 联机服务端】
│   ├── gateway/                        # Go WebSocket Gateway & 房间服务
│   ├── duel-worker/                    # 独立 C++ / C# 进程运行 OCGCore
│   └── proto/                          # Protobuf 网络协议定义
├── tools/
│   ├── check_env_macos.sh              # M1 Pro 工具链一键自检脚本
│   ├── build_ocgcore_macos.sh          # 编译 arm64 libocgcore.dylib & 自动签名脚本
│   └── run_core_tests.sh               # 跑纯 C# 回归测试脚本
└── docs/                               # 本设计实现全书 (01 ~ 07)
```

### 3.4.2 Unity Assembly Definition (`.asmdef`) 单向依赖图

> **为什么要配 `.asmdef`？**  
> 一是不让 AI 不小心在规则层里写进 `GameObject.Find`；二是改 UI 代码时 Unity 只重编译 `Duelverse.UI`，**编译等待从 15 秒降到 1.5 秒**，大幅提升 M1 Pro 开发幸福感。

```mermaid
flowchart BT
    Core["Duelverse.Core<br/>(纯 C# · 无引擎依赖)"]
    Protocol["Duelverse.Protocol<br/>(纯 C# · 无引擎依赖)"]
    Adapter["Duelverse.EngineAdapter<br/>(纯 C# · P/Invoke)"]
    Pres["Duelverse.Presentation<br/>(Unity URP / Cinemachine / VFX)"]
    UI["Duelverse.UI<br/>(UGUI / TextMeshPro)"]
    App["Duelverse.App<br/>(场景装配 & 启动入口)"]

    Protocol --> Core
    Adapter --> Protocol
    Adapter --> Core
    Pres --> Core
    UI --> Core
    UI --> Pres
    App --> UI
    App --> Pres
    App --> Adapter
```

---

## 3.5 面向长期迭代的 5 大可扩展插槽设计

为了防止产品后期想加新功能时"牵一发动全身"，我们在架构中预埋了 5 个标准插槽（Extension Points）：

### 插槽 1：规则引擎抽象接口 `IDuelEngineAdapter`
把引擎创建、推进、响应、查询全部收口到一个接口里：

```csharp
namespace Duelverse.Core.Engine
{
    public interface IDuelEngineAdapter : IDisposable
    {
        event Action<IReadOnlyList<DuelEventDto>> OnEventsProduced;
        event Action<DuelPromptDto> OnPromptRequested;

        void InitializeDuel(DuelStartConfig config);
        void StepUntilAwaitingOrEnd();
        void SubmitResponse(DuelResponseDto response);
        AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam);
    }
}
```
- **迭代威力**：现在实现 `LocalOcgCoreAdapter`；Phase 4 实现 `ReplayPlaybackAdapter`（读 `.dvr` 文件吐事件给演出引擎）；Phase 5 实现 `RemoteWebSocketAdapter`（发给 Go 服务器）；将来若做原创商业游戏，实现 `CustomRuleEngineAdapter` 即可无痛换核！

### 插槽 2：BYOC 外挂卡包热加载器 `CardPackLoader`
通过扫描 `content/packs/*/` 与 `content/user_packs/*/` 下的 `pack.json` 自动加载外部 `.cdb` 与 `.lua`：

```json
{
  "schemaVersion": 1,
  "packId": "astral_genesis",
  "displayName": "星界起源 (Astral Genesis)",
  "version": "1.0.0",
  "priority": 100,
  "database": "cards.cdb",
  "scriptsDir": "scripts",
  "presentationsDir": "presentations",
  "decksDir": "decks"
}
```
- 高 `priority` 卡包可覆盖低优先级同卡号脚本或皮肤配置，支持社区玩家无缝制作"MOD 扩展包"。

### 插槽 3：卡牌逻辑 ID 与 3D 视觉皮肤解耦
数据库严格区分 `card_definition.id`（规则唯一 ID，如 `90000001`）与 `card_asset.skin_id`（如 `default`、`cyber_chroma`、`golden_anniversary`）。同一张星辉剑龙可以拥有多套 3D 模型、多套材质颜色与多套必杀演出剧本，**完全不触碰 Lua 规则脚本**。

### 插槽 4：数据驱动演出轨道执行器 `ITrackExecutor`
`PresentationDirector` 播放 JSON 时间轴时，把每个轨道分发给注册好的执行器字典：
- `"camera"` → `CinemachineTrackExecutor`
- `"animation"` → `AnimatorTrackExecutor`
- `"vfx"` → `VfxGraphTrackExecutor`
- `"audio"` → `AudioTrackExecutor`
- `"hitstop"` → `TimeScaleHitstopExecutor`
- **未来想增加 "手柄震动 (Haptics)" 或 "全屏后处理色差 (PostFX)"**：只需新增一个实现 `ITrackExecutor` 的小类注册进去，已有几百个演出 JSON 零修改全部继续兼容。

### 插槽 5：AI 决策策略接口 `IDuelBot`
```csharp
public interface IDuelBot
{
    string BotName { get; }
    DuelResponseDto Decide(DuelPromptDto prompt, AuthoritativeDuelState visibleState);
}
```
先用 150 行纯 C# 写好 `HeuristicDuelBot` 保证能顺畅打牌；后期用 `WindBotIgniteClient` 接入更强 AI，或者做难度分级（新手陪练 / 进阶战术），上层对局管理器完全无感知。

---

## 3.6 权威状态与信息迷雾（Fog of War）安全边界

哪怕在单机阶段写状态同步，也必须从第一天按**"视角脱敏（View Filtering）"**设计 `QueryAuthoritativeSnapshot(int viewerTeam)`，避免 Phase 5 联机时把对手手牌透传给客户端导致外挂透视：

| 字段 / 区域 | 对己方客户端 (`viewerTeam == owner`) | 对对手客户端 (`viewerTeam != owner`) | 盖放后翻开 / 公开时 |
| :--- | :--- | :--- | :--- |
| **己方/对手 LP、阶段、回合数** | 完整下发 | 完整下发 | 完整下发 |
| **己方手牌** | 完整下发 `code` 与可操作标识 | **仅下发数量与占位符 (`code = 0`)** | 若因效果公开 (`is_public`) 才下发真实 `code` |
| **场上表侧表示卡牌** | 完整下发 | 完整下发 | 完整下发 |
| **场上里侧盖放怪兽/魔陷** | 控制者可见自己盖卡的真实 `code` | **强制遮罩为 `code = 0`（仅传背卡状态）** | 反转或发动连锁时由 `MSG_POS_CHANGE` / `MSG_CHAINING` 揭晓 |
| **双方卡组剩余顺序** | **仅下发剩余张数 `deckCount`** | **仅下发剩余张数 `deckCount`** | 仅当检索或展示卡组时按需同步公开列表 |
| **双方墓地 / 表侧除外区** | 完整下发 | 完整下发（里侧除外仅持有者可见或按规则遮罩） | — |

> **一句话牢记**：`LocalOcgCoreAdapter` 在单机模式下也要主动走一遍这个脱敏过滤器再把状态交给 UI，这样你在本地调试时看到的逻辑，就和未来连上网之后 **100% 一模一样**！
