# 第七章：从 0 到 1 保姆级可执行 TodoList 清单

> **写给小白的开工指南**：
> 这张清单就是你接下来每一天的行动路线图！全书拆成了 **Phase 0 到 Phase 5 共 42 条精细小任务**。
> **千万别想着一天做完十条**——每天专心完成 1~2 条，每条都亲手运行一下里面的"验证标准"，看见绿灯再打 `[x]`。这样哪怕完全零基础，也能在几周后看着自己的 3D 飞龙在桌面上咆哮喷火！

---

## 配合 AI Coding 助手开发的 4 步黄金工作流

当你用 Antigravity / Cursor / Claude Code 帮你写代码时，**不要只说"帮我做个游戏"**，直接复制下面这个 Prompt 模板发给它（一次只派 1 个编号任务）：

```text
请先阅读仓库根目录的 AGENTS.md 和 docs/07-implementation-todolist.md。
本次我们只执行任务 [填写编号，例如 T-1.3]。
相关架构与 API 细节请严格参照 docs/03-macro-architecture.md 和 docs/04-micro-implementation-engine.md。
要求：
1. 严禁修改无关模块或打破 .asmdef 依赖边界；
2. 写完代码后请执行对应的验证命令（例如 dotnet test 或校验脚本）；
3. 告诉我验证结果，再把该条任务勾选完成。
```

---

## Phase 0：环境通电与三项核心技术 PoC（预计第 1–3 周）

> **本阶段唯一目标**：先证明你的 MacBook M1 Pro 能编出裁判库、C# 能叫得动它、Unity 能放得出一只 3D 怪兽必杀动画——三件事不通，绝对不进正式编码！

### 0A. Mac M1 Pro 基础环境与工程初始化
- [x] **T-0.1** | 预计 1h | 无前置
  - **操作**：安装 `xcode-select --install`、Homebrew、`premake`、`git`、`git-lfs`、`sqlite`、`python@3.12`、`.NET 8 SDK (osx-arm64)`。
  - **验证标准**：运行 `tools/check_env_macos.sh` 全部输出绿勾，可用硬盘 ≥ 40GB。
  - **避坑**：别去 App Store 下 35GB 的完整版 Xcode！
- [x] **T-0.2** | 预计 1.5h | 依赖 `T-0.1`
  - **操作**：下载安装 Unity Hub，在里面安装 **Unity 6 LTS (`6000.0` 或 `6000.3` Apple Silicon)**，仅勾选 `Mac Build Support (IL2CPP)`。下载 **VS Code + C# Dev Kit** 与 **Blender LTS (Apple Silicon)**。
  - **验证标准**：Unity 能新建一个 3D (URP) 空项目并秒开 Play 模式；Blender 启动正常。
  - **避坑**：工程目录建在 `/Users/<名>/dev/projects/Duelverse`，绝不放 iCloud 同步的桌面/文稿里！
- [x] **T-0.3** | 预计 0.5h | 依赖 `T-0.2`
  - **操作**：按 [03-macro-architecture.md](03-macro-architecture.md) 创建完整根目录骨架（`engine/`, `client/`, `content/`, `asset-pipeline/`, `tools/`, `docs/`）与完整 `.gitignore`（排除 `Library/`, `Temp/`, `Builds/`, `*.meta` 误漏例外）。
  - **验证标准**：`git status` 干净，目录结构完整。

### 0B. 实验 C：规则引擎编译与 C# 控制台通电
- [x] **T-0.4** | 预计 1h | 依赖 `T-0.3`
  - **操作**：编写并运行 `tools/build_ocgcore_macos.sh`，克隆 `edo9300/ygopro-core`（带 `--recurse-submodules`），使用 Premake5 编译出 `libocgcore.dylib` 并完成 `codesign` 签名。
  - **验证标准**：`lipo -info` 输出 `Non-fat file: ... is architecture: arm64`，`codesign --verify` 通过。
  - **避坑**：必须使用 `premake5 gmake2` 而不是 `cmake`；Target 名称是 `ocgcoreshared`。
- [x] **T-0.5** | 预计 1.5h | 依赖 `T-0.4`
  - **操作**：创建纯 C# 工程 `engine/Duelverse.EngineAdapter/` 与控制台测试工程 `engine/Duelverse.Tests/`，写入 [04-micro-implementation-engine.md](04-micro-implementation-engine.md) 第 4.3 节的 `OcgNative.cs`。
  - **验证标准**：`dotnet test` 调用 `OCG_GetVersion(out major, out minor)` 成功打印出 `11.0`。
- [x] **T-0.6** | 预计 3h | 依赖 `T-0.5`
  - **操作**：实现 `OcgDuelHandle.cs`（带 `GCHandle` 与 `cardReaderDone` 释放内存），从 `ProjectIgnis/CardScripts` 复制 `constant.lua` 与 `utility.lua`，在内存里喂入 2 张测试通常怪兽。
  - **验证标准**：控制台零闪退跑通 1 回合：`OCG_CreateDuel` → 抽牌 → `MSG_SELECT_IDLECMD` 召唤 → `MSG_ATTACK` 攻击扣血 → `OCG_DestroyDuel` 销毁。
  - **避坑**：`seed[4]` 必须填非零随机数，否则引擎直接拒绝创建对局。

### 0C. 实验 A & B：CC0 3D 怪兽入场与电影级必杀 PoC
- [x] **T-0.7** | 预计 2h | 依赖 `T-0.2`
  - **操作**：在 CC0 开源网站下载 1 只飞龙与 1 只人形法师免费模型（格式 `.glb`/`.fbx`），打开 Blender 手动或先简单导成标准 Unity 可用模型（含 `Idle` 与 `Attack` 两个动作）。
  - **验证标准**：模型拖入 Unity 场景能站稳在原点 `(0,0,0)` 且动作循环正常播放。
- [x] **T-0.8** | 预计 3h | 依赖 `T-0.7`
  - **操作**：在 Unity 6 URP 场景中建一个灰盒桌面，放好怪兽并安装 `Cinemachine` + `Visual Effect Graph`。制作 1 条 **3 秒召唤+必杀演出（Timeline + 相机低角度环绕推近 + 光束粒子 + Hitstop 震动）**。
  - **验证标准**：按下运行键可流畅播放电影级大招，右上角 `Stats` 窗口稳定 ≥ 60 FPS。
- [x] **T-0.9** | 预计 1h | 依赖 `T-0.6`, `T-0.8`
  - **操作**：把 `libocgcore.dylib` 拷入 `Assets/Plugins/macOS/`（设置 `macOS + ARM64`），在 Unity 里挂一个极简测试按钮调用 `OCG_GetVersion` 并打印。
  - **验证标准**：在 Unity Editor PlayMode 与 Build 出来的 macOS `.app` 中均能正确打印 `OCGCore 11.0`，**Phase 0 Gate 全部打勾过关！**

---

## Phase 1：纯逻辑决斗引擎与协议闭环（预计第 4–7 周）

> **本阶段目标**：完全不碰 3D 画面，专心在纯 C# 里把《星界起源》24 张卡、协议解包、双轨状态、信息迷雾、基础陪练 AI 全部写透并测到铜墙铁壁。

### 1A. 仓库程序集与协议解码层
- [x] **T-1.1** | 预计 1.5h | 依赖 `T-0.9`
  - **操作**：建立 `Duelverse.Core`、`Duelverse.Protocol`、`Duelverse.EngineAdapter` 三个纯 C# 项目与对应 Unity `.asmdef`（彻底隔离 `UnityEngine` 引用）。
  - **验证标准**：`dotnet build` 与 Unity 工程均无编译冲突。
- [x] **T-1.2** | 预计 3h | 依赖 `T-1.1`
  - **操作**：编写 `OcgMessageFramer.cs` 与 `OcgBinaryReader.cs`，实现按 `uint32 frameSize` 分帧与 10 字节 `LocInfoDto` 读取。
  - **验证标准**：编写单元测试喂入模拟字节流（包含未知 `msg_type = 250`），能精确跳帧而不崩溃。
- [x] **T-1.3** | 预计 5h | 依赖 `T-1.2`
  - **操作**：对照 [04-micro-implementation-engine.md](04-micro-implementation-engine.md) 4.4.2 节表，逐个解析 16 个战局通知消息 DTO（`MSG_START`, `MSG_WIN`, `MSG_NEW_TURN`, `MSG_NEW_PHASE`, `MSG_DRAW`, `MSG_MOVE`, `MSG_POS_CHANGE`, `MSG_SET`, `MSG_SUMMONING`, `MSG_SPSUMMONING`, `MSG_CHAINING`, `MSG_CHAIN_SOLVING`, `MSG_CHAIN_END`, `MSG_ATTACK`, `MSG_ATTACK_DISABLED`, `MSG_DAMAGE` 等）。
  - **验证标准**：全部 16 个消息各有至少 1 条字节级 NUnit 解析断言通过。
- [x] **T-1.4** | 预计 5h | 依赖 `T-1.3`
  - **操作**：解析 7 个交互询问消息 DTO 与 `ResponseEncoder`（`MSG_RETRY`, `MSG_SELECT_IDLECMD`, `MSG_SELECT_BATTLECMD`, `MSG_SELECT_CHAIN`, `MSG_SELECT_CARD`, `MSG_SELECT_PLACE`, `MSG_SELECT_POSITION`, `MSG_SELECT_EFFECTYN`, `MSG_SELECT_YESNO`, `MSG_SELECT_TRIBUTE`）。
  - **验证标准**：单元测试校验 `MSG_SELECT_BATTLECMD` 攻击列表中 `uint8 seq + uint8 directAttack` 偏移绝对精确！

### 1B. 原创 24 卡数据库与 Lua 效果库
- [x] **T-1.5** | 预计 2h | 依赖 `T-1.1`
  - **操作**：使用 SQLite 脚本生成 `content/packs/astral_genesis/cards.cdb` 与 `duelverse.db`，按第 2.5 节写入全部 24 张卡的 `datas` 与 `texts`（注意 `str1..str16` 写 `""`）。
  - **验证标准**：用 C# `SqliteRepository` 读出所有 24 张卡，字段无 `NULL` 报错。
- [x] **T-1.6** | 预计 4h | 依赖 `T-1.5`
  - **操作**：编写怪物卡 `c90000001.lua` ~ `c90000013.lua` 的脚本（含通常怪空文件、特召、检索、加攻、反转、直接攻击、同调）；复杂逻辑可参考 `ProjectIgnis/CardScripts` 标准写法。
  - **验证标准**：每张怪兽写 1 条纯 C# 效果测试全部跑绿。
- [x] **T-1.7** | 预计 4h | 依赖 `T-1.6`
  - **操作**：编写魔陷卡 `c90000014.lua` ~ `c90000024.lua` 的脚本（重点验证场地光环、装备代破、墓地苏生、速攻、攻宣陷阱 `90000021`、反击陷阱 `90000023`）。
  - **验证标准**：专门测试"攻击宣言 → 连锁 `90000021` → 再连锁 `90000023` 康掉陷阱"的三层连锁场景测试通过！
- [x] **T-1.8** | 预计 1h | 依赖 `T-1.7`
  - **操作**：写入 `pack.json` 与两套演示卡组 `astral_dragon.ydk`、`shadow_mage.ydk` 放入 `content/packs/astral_genesis/`。
  - **验证标准**：`CardPackLoader` 能自动扫出卡包并解析出 2 套完整合法卡组。

### 1C. 核心抽象、权威双轨状态、AI 与百局压测
- [x] **T-1.9** | 预计 3h | 依赖 `T-1.4`
  - **操作**：定义 `IDuelEngineAdapter` 接口并完成 `LocalOcgCoreAdapter` 全链路封装。
  - **验证标准**：外部调用者只需传 `DuelStartConfig` 和 `DuelResponseDto`，不再看见任何 `IntPtr`。
- [x] **T-1.10** | 预计 4h | 依赖 `T-1.9`
  - **操作**：编写 `AuthoritativeDuelState`（即时随消息更新盘面/LP/手牌/墓地）及 `QueryAuthoritativeSnapshot(int viewerTeam)` 信息迷雾脱敏过滤器。
  - **验证标准**：单测验证 `viewerTeam == 0` 时，Team 1 的手牌与盖放伏卡 `CardCode == 0`。
- [x] **T-1.11** | 预计 4h | 依赖 `T-1.10`
  - **操作**：实现纯 C# 规则陪练机器人 `HeuristicDuelBot`（支持通召/特召、攻击有利交换、攻宣陷阱和反击陷阱自动触发）。
  - **验证标准**：能够自己跟自己顺畅打完一局直到一方 LP 归零。
- [x] **T-1.12** | 预计 3h | 依赖 `T-1.11`
  - **操作**：在 `Duelverse.Tests` 中编写"100 局连续自动化回归测试"（不同随机种子，校验无崩溃、无死循环、无 `MSG_RETRY` 异常循环）。
  - **验证标准**：100 局测试在 15 秒内全部绿灯通过，**Phase 1 Gate 打勾过关！**

---

## Phase 2：3D 决斗场与完整可玩交互（预计第 8–12 周）

> **本阶段目标**：把纯 C# 里跑通的牌局，搬上全 3D 立体桌面，做出可以亲手点出牌、看怪兽进场打架的真正可玩版本！

### 2A. 3D 决斗盘与视觉资源基座
- [x] **T-2.1** | 预计 3h | 依赖 `T-1.12`
  - **操作**：在 Unity 6 URP 场景 `DuelArena.unity` 搭建 3D 决斗盘棋盘网格、双方高台、环境光与天空盒；按第 5.1.1 节精确坐标表建立 `BoardLayoutConfig` ScriptableObject。
  - **验证标准**：所有 3D 格位（怪兽×10、魔陷×10、EMZ×2、场地×2、卡组/额外/墓地/除外）坐标位置与朝向精准无重叠。
  - **实现说明**：坐标与朝向按 5.1.1；该表相邻中心间距小于所述 2.6 单位卡格深度，因此场景采用 1.7 × 1.8 的内缩标记避免几何重叠，完整尺寸卡牌仍需在后续交互设计中处理遮挡。
- [x] **T-2.2** | 预计 3h | 依赖 `T-2.1`
  - **操作**：编写 `MonsterVisualFactory` 初始版（先支持 Tier 2 通用 CC0 3D 怪兽与 Tier 3 3D 全息立体卡板），制作 3D 全息卡座 Prefab（背面、正面动态贴图、半透明悬浮光圈）。
  - **验证标准**：随意传入 24 张卡中任意卡号，场上都能生出对应 3D 实体或立体全息卡，绝不报空。
  - **实现说明**：初始版由调用方提供通用模型或卡面；没有贴图时使用带卡号的占位全息卡，外部未知卡号也能回退。
- [x] **T-2.3** | 预计 3h | 依赖 `T-2.2`
  - **操作**：实现 `VisualBoardState` 视图同步器：监听 `MSG_DRAW`、`MSG_MOVE`、`MSG_SET`、`MSG_POS_CHANGE`，控制卡牌从卡组飞向手牌/场地，攻防旋转 90° 与守备蓝盾显隐。
  - **验证标准**：双方交替出牌时，牌组厚度、场上站位、墓地计数与权威态时刻吻合。
  - **验证记录**：Unity PlayMode 内运行一局原生引擎双 AI 对局（371 步），逐步比较双方牌组、墓地和场上站位；另覆盖抽牌与移动起点、守备旋转和盖卡保密，零 Warning / Error。

### 2B. 玩家手势交互与四大 UI 面板
- [x] **T-2.4** | 预计 4h | 依赖 `T-2.3`
  - **操作**：实现底部扇形手牌系统 `HandFanController`（悬停上浮放大、绿色/金色可操作描边高亮、点击弹出【通常召唤/盖放/发动】气泡菜单）。
  - **验证标准**：手牌数从 1 到 10 张变化时排列整齐不重叠，仅合法可操作的卡亮绿边。
  - **验证记录**：图形模式 PlayMode 验证 1–10 张手牌、悬停、射线点击、高亮与菜单，并用真实原生对局确认通常召唤指令被接受；零 Warning / Error。
- [x] **T-2.5** | 预计 3h | 依赖 `T-2.4`
  - **操作**：实现 3D 选格与选卡交互（应对 `MSG_SELECT_PLACE` 亮青色全息高亮格、`MSG_SELECT_POSITION` 弹出攻守选择窗、`MSG_SELECT_CARD / TRIBUTE` 弹出多选卡片面板）。
  - **验证标准**：上级召唤与《星界复苏》从墓地选怪拉人操作顺滑直观。
  - **验证记录**：Unity PlayMode 中使用真实原生引擎完成祭品召唤与《星界复苏》选墓地怪兽；另验证格位射线、攻守掩码、祭品权重和隐藏信息，零 Warning / Error。
- [x] **T-2.6** | 预计 3h | 依赖 `T-2.5`
  - **操作**：实现战斗阶段 3D 贝塞尔攻击指示箭头（指向目标怪兽时显示 ATK 差值预估，指向空场提示"直接攻击"）。
  - **验证标准**：可以流畅拖动箭头完成普通攻击和直接攻击。
  - **验证记录**：图形 PlayMode 跨帧模拟真实鼠标拖拽，原生引擎验证普通攻击、直接攻击及可直攻时选择怪兽；里侧数值保持隐藏，零 Warning / Error。
- [x] **T-2.7** | 预计 3h | 依赖 `T-2.5`
  - **操作**：开发 P3 连锁响应弹窗 `ChainResponseOverlay`（支持查看当前 Chain Stack、"隐藏弹窗观察盘面"开关、倒计时与右键快速取消）。
  - **验证标准**：手动操作与 AI 互发 3 层连锁无界面卡死。
  - **验证记录**：原生引擎内通过弹窗响应并与对手完成三层连锁；图形 PlayMode 验证隐藏、恢复及右键取消，强制效果不能取消，零 Warning / Error。
- [x] **T-2.8** | 预计 3h | 依赖 `T-2.4`
  - **操作**：开发 P2 顶/底 HUD（双方 LP 平滑滚动条、回合与 6 阶段指示条、左下角悬浮卡牌详情窗——注意对对手盖卡屏蔽详情）。
  - **验证标准**：鼠标指着敌方表侧怪兽显示实时加成后攻防；指着盖卡仅显示"未知里侧卡"。
  - **验证记录**：图形 PlayMode 使用真实鼠标输入悬停；原生引擎场地加成后显示实时 ATK 2100，敌方盖卡脱敏，LP 平滑与六阶段指示通过，零 Warning / Error。
- [x] **T-2.9** | 预计 3h | 依赖 `T-2.8`
  - **操作**：开发极简 P1 主大厅 `Lobby.unity` 与结算面板（赢/输/再来一局），打通"启动游戏 → 点快速开战 → 打完一局 → 回大厅"。
  - **验证标准**：连续手打完成 3 局完整对局，**Phase 2 Gate 打勾过关！**
  - **验证记录**：大厅、本地会话、AI、结算、重开与返回已接通；界面控件驱动的 3 局自动对局和独立 macOS 应用 smoke test 通过。用户确认连续完成 3 局人工对局，并能正常再开或返回大厅；Phase 2 Gate 通过。

---

## Phase 3：电影级演出引擎与 M1 Pro 资产管线（预计第 13–17 周）

> **本阶段目标**：实现灵魂卖点！让游戏呈现《斗罗大陆：魂师对决》般震撼运镜与粒子爆裂，并且建好一套在 M1 Pro 上丝滑运转的 3D 模型自动清洗流水线。

### 3A. M1 Pro 本地 Blender CLI 流水线与 6 大骨骼模板
- [x] **T-3.1** | 预计 3h | 依赖 `T-2.9`
  - **操作**：编写并验证 `asset-pipeline/scripts/process_monster.py`（实现自动化导入、缩放定身高、脚底归零、Decimate 减面、自动补齐 `Socket_*` 挂点、输出校验 JSON）。
  - **验证标准**：用 3 个来源不同、大小乱七八糟的模型跑脚本，全部输出 2.6m 统一身高且 `passed: true`。
  - **验证记录**：两个不同 CC0 素材包与原创高面数模型均在 GLB 重导后达到 2.6m，骨骼、动画数量和五个挂点保留；超骨骼、超大贴图及失败时不覆盖输出均已验证，详见 `asset-pipeline/reports/validation_report.json`。
- [x] **T-3.2** | 预计 3h | 依赖 `T-3.1`
  - **操作**：编写 Unity 编辑器扩展 `MonsterAssetPostprocessor.cs`，限制导入贴图最大 1024×1024 并开启压缩、检查 5 个 Socket 是否齐备、配置 Addressables 分组。
  - **验证标准**：拖入 4K 贴图会自动压到 1024，Memory 占用直线下降。
  - **验证记录**：Unity 实际导入 4096×4096 贴图后为 1024×1024，Profiler 显示约 171 MiB 降至 2.7 MiB；完整／缺失挂点预制体和实际 GLB 的 Addressables 登记均通过，场景 PlayMode 验证通过。
- [x] **T-3.3** | 预计 5h | 依赖 `T-3.2`
  - **操作**：搭建 6 大基础骨架 Animator Controller（共用标准参数名 `Charge` / `IsHoldingCharge` / `ReleaseAttack` / `Hit` / `Destroy`），制作或用云端 AI（混元 3D/Tripo/CC0 + Mixamo/UniRig）导入并洗好 2 只 Tier 1 王牌怪兽（`90000001` 星辉剑龙、`90000002` 暗影大魔导）与 4 只 Tier 2 怪兽。
  - **验证标准**：6 只怪兽全部通过 `process_monster.py`（面数 ≤ 25k/12k），在 Unity 中 Animator 状态切换丝滑无报错。
  - **验证记录**：6 只卡牌模型及蛇形、浮空模板均通过清洗；六类控制器及两套额外模型控制器的挂点、动作引用和 PlayMode 状态切换通过，见 `docs/validation/t33-models.json`。当前使用 CC0 起步模型；缺少专属动作的状态复用现有动作，后续可替换。

### 3B. 二次元渲染与 VFX 粒子库
- [x] **T-3.4** | 预计 4h | 依赖 `T-3.3`
  - **操作**：使用 URP Shader Graph 制作 `Duelverse_ToonLit`（含双色阶阴影、边缘发光、破坏溶解 Noise 参数）。
  - **验证标准**：调整溶解值 `0 -> 1` 时怪兽可以沿着灼烧亮边消散消失。
  - **验证记录**：Unity 6000.3.30f1 / Metal 下 Shader Graph 编译通过；真实怪兽 PlayMode 渲染在溶解值 0、0.5、1 时分别覆盖 6385、3206、0 像素，中间状态检测到 1663 个灼烧色像素，且测试期间无 Console Error/Warning。材质参数与复验方法见 `docs/validation/t34-toon.md`。
- [x] **T-3.5** | 预计 5h | 依赖 `T-3.4`
  - **操作**：使用 VFX Graph（与 Shuriken 保底）制作 5 套通用光/暗属性特效：召唤魔法阵、蓄力光球、高能光束发射、命中爆破、被无效消散火花，并严格控制单特效粒子 ≤ 2,500。
  - **验证标准**：M1 Pro 上 1080p 满屏爆特效帧率依然 ≥ 60 FPS。
  - **验证记录**：五种效果及光／暗配色的 VFX Graph 和 Shuriken 保底均已验证；M1 Pro / Metal 独立 1080p 场景中 40 个效果同时播放，GPU 图平均 589.57 FPS、保底平均 747.05 FPS，画面覆盖 40/40 采样区，运行时零 Error/Warning。详细条件见 `docs/validation/t35-vfx.md`。

### 3C. 数据驱动演出调度器与冲突状态机
- [x] **T-3.6** | 预计 4h | 依赖 `T-3.5`
  - **操作**：实现 `SemanticEventAggregator` 与 `PresentationResolver`，读取 `content/packs/.../presentations/*.json` 映射卡牌专属演出或属性模板。
  - **验证标准**：配置好 `card_90000001.json` 与 `attack_astral_burst.json`，新加配置不需改 C# 代码。
  - **验证记录**：真实卡包配置、卡牌优先与光／暗属性回退、无效引用拒绝及纯 JSON 新增绑定均通过 Unity PlayMode；召唤确认、攻击宣言／无效／命中和规则快照不变亦通过，见 `docs/validation/t36-presentations.md`。
- [x] **T-3.7** | 预计 5h | 依赖 `T-3.6`
  - **操作**：实现 `PresentationDirector` 及 5 大 `ITrackExecutor`（Cinemachine 切镜、Animator 动作、VFX 挂 Socket 发射、音效触发、0.08s Hitstop 顿帧与屏幕震动）。
  - **验证标准**：星辉剑龙出场及发动攻击时能自动运镜至龙嘴特写再爆射光束！
  - **验证记录**：真实竞技场与 `90000001` 模型经引擎事件回调完成召唤运镜、嘴部挂点光束、命中爆裂、音效和 0.08 秒顿帧并恢复；全路径无 Error/Warning，见 `docs/validation/t37-presentation-director.md`。
- [x] **T-3.8** | 预计 5h | 依赖 `T-3.7`
  - **操作**：攻克核心痛点——实现 `AttackPresentationController` 状态机（攻击宣言进 `ChargeHoldLoop` 呼吸等待 → 被 `90000021` 无效时立即进 `AbortedDissipate` 崩散 → 确认打中时才进 `CommittingImpact`）。
  - **验证标准**：录制/实机验证"星辉剑龙蓄力即将喷射时被星界雷击打断消散爆炸"场景，画面逻辑无缝衔接！
  - **验证记录**：PlayMode 实机验证蓄力保持、`90000021` 打断进入暗属性消散、无效后拒绝提交命中，以及确认分支进入光束冲击并完成；真实竞技场桥接同步通过，见 `docs/validation/t38-attack-state-machine.md`。
- [x] **T-3.9** | 预计 3h | 依赖 `T-3.8`
  - **操作**：上线三档倍速（`1x` / `2x` / `极速`）与 `Space` 一键跳过强制对齐功能，并加入"连续 50 次半途按跳过"的自动化压测用例。
  - **验证标准**：每次跳过后视觉盘面与 `AuthoritativeDuelState` 100% 匹配，退回大厅释放 Addressables 无内存泄漏，**Phase 3 Gate 打勾过关！**
  - **验证记录**：50/50 次半途跳过均与权威快照一致，三档倍速、时间缩放恢复和零残留演出对象通过；真实大厅完成 3 局、196 个玩家决策后返回并释放会话，卸载 1682 个对象且无 Error/Warning。风／地属性无专属模板时也已安全回退。见 `docs/validation/t39-speed-skip.md`，Phase 3 Gate 通过。

---

## Phase 4：卡组构筑器、回放剧场、BYOC 与 WindBot（预计第 18–21 周）

> **本阶段目标**：从"能打的一局演示"升级为"完整的单机战略卡牌游戏"。

- [x] **T-4.1** | 预计 5h | 依赖 `T-3.9`
  - **操作**：开发 P4 卡组构筑器（筛选卡名/属性/类型/3D分级、主卡组/额外卡组拖拽增删、同名上限 3 张校验、保存进 `duelverse.db` 与 `.ydk` 导出）。
  - **验证标准**：能自己组一套新卡组保存后在大厅选中开打。
  - **验证记录**：构筑器支持全部筛选、点击／拖拽增删、20/15/15 配比与跨区域同名 3 张限制；真实 Lobby PlayMode 完成数据库保存、YDK 导出、选中新卡组开战和返回清理，零 Error/Warning，129 项测试通过。见 `docs/validation/t41-deck-builder.md`。
- [x] **T-4.2** | 预计 4h | 依赖 `T-4.1`
  - **操作**：开发 P5 3D 怪兽图鉴与演出调试实验室（浏览全怪兽列表、鼠标旋转缩放、点按钮独立播待机/召唤/必杀/受击/破坏、打开 Socket 辅助线框）。
  - **验证标准**：不用进决斗就能预览全部 6 只怪兽的大招演出。
  - **验证记录**：Lobby 中的独立 RenderTexture 观察台已支持六模型目录、拖拽环绕、滚轮缩放、五类动作、Socket 辅助线和六只必杀连播；关闭后释放观察台，PlayMode 零 Error/Warning。见 `docs/validation/t42-monster-gallery.md`。
- [x] **T-4.3** | 预计 4h | 依赖 `T-4.2`
  - **操作**：开发 `ReplayRecorder` 与 P6 决斗回放剧场（每局自动保存 `.dvr`；实现 `ReplayPlaybackAdapter` 重放 Seed + Responses，支持暂停/倍速/切自由摄影机）。
  - **验证标准**：重新播放刚打完的一局，每回合抽卡与最终 LP 完全相同。
  - **验证记录**：正式对局自动保存完整 Seed、牌组与 341 个响应；回放逐提示核对权威快照，抽卡序列与最终 LP／牌组数量一致。剧场暂停、8x 和自由摄影机开关通过，零 Error/Warning，130 项测试通过。见 `docs/validation/t43-replay-theatre.md`。
- [x] **T-4.4** | 预计 3h | 依赖 `T-4.1`
  - **操作**：完善 `CardPackLoader` BYOC 外挂扫描器，支持读取 `content/user_packs/` 下的外部卡包并动态按 `priority` 合并卡池与演出配置。
  - **验证标准**：丢入一个包含第 25 张测试卡的外挂文件夹，重启游戏直接可在构筑器里搜到并上场。
  - **验证记录**：内置与用户包按 priority 合并卡库、脚本、演出和卡组；第 25 张测试卡可从构筑器搜索、保存并在原生对局权威状态中出现。临时包与卡组清理通过，零 Error/Warning，131 项测试通过。见 `docs/validation/t44-byoc.md`。
- [x] **T-4.5** | 预计 5h | 依赖 `T-4.4`（可选进阶）
  - **操作**：参考 `ProjectIgnis/WindBot-Ignite`，在 Mac 用 `.NET SDK` 编译/启动它并通过本地环回进程实现高难度 AI 接口 `WindBotAdapter`。
  - **验证标准**：玩家可在大厅选择【入门 AI】或【进阶 WindBot AI】开战，**Phase 4 Gate 打勾过关！**
  - **验证记录**：固定 WindBot-Ignite `3539531b381316d1e045040c899bfa295a77a9f2`，使用 .NET SDK 8 构建自包含 arm64 回环进程并实现 `WindBotAdapter`。Unity 大厅按钮切换、权威快照脱敏、39 个玩家决策完整对局、结算与返回大厅释放均通过，0 Warning／Error 且无残留子进程；完整复验见 `docs/validation/t45-windbot.md`，Phase 4 Gate 通过。

---

## Phase 5：在线联机、M1 Pro 极致调优与开源发版（预计第 22–24 周）

> **本阶段目标**：安全上线联机对战并做好开源社区首发！

- [x] **T-5.1** | 预计 5h | 依赖 `T-4.4`
  - **操作**：在 `server/proto/` 定义 `ClientCommand`、`ServerEventBatch`、`ReconnectRequest`；在 `server/gateway/` 编写 Go WebSocket Gateway 与房间匹配管理器。
  - **验证标准**：两个终端测试客户端能连上本地 Go 服务进入同一房间。
  - **验证记录**：安装 Go 1.27.4 arm64，落地 schema v1 的命令、事件批次与重连协议，以及带房间内单调序号和 WebSocket heartbeat 的 Go Gateway／匹配器。两个独立终端进程实际进入同一房间 `room-a332b51c287b95ac`（席位 0／1，双方成员数 2）；`go test -race`、`go vet` 与 10 次重复测试全部通过。见 `docs/validation/t51-gateway.md`。
- [x] **T-5.2** | 预计 5h | 依赖 `T-5.1`
  - **操作**：编写 `server/duel-worker/` 独立进程封装 OCGCore（负责跑规则并严格按 `viewerTeam` 执行信息迷雾脱敏后推给 Go Gateway），写好连接断线保护。
  - **验证标准**：抓包检测发给客户端 A 的数据中绝对不包含对手手牌/盖卡真实卡号。
  - **验证记录**：自包含 arm64 OCGCore worker 已接入 Gateway，按 viewer seat 生成并单播脱敏快照，只把提示发给当前应答玩家，不转发原始 OCGCore 消息。实连抓包中 seat 0 对手 5 张手牌与测试盖卡全部 `code=0`，seat 1 自己的真实卡号保留；一人断线时 worker 存活，最后一人离开后自动回收。133 项 .NET 测试、Go `-race` 与 `go vet` 通过。见 `docs/validation/t52-authoritative-worker.md`。
- [x] **T-5.3** | 预计 4h | 依赖 `T-5.2`
  - **操作**：在 Unity 客户端实现 `RemoteWebSocketAdapter`（遵循 `IDuelEngineAdapter`）及断线重连追帧逻辑（Snapshot + 补发序列）。
  - **验证标准**：两个 Mac/Windows 客户端成功完成一局联机，中途强杀再重连 100% 恢复盘面。
  - **验证记录**：新增纯 C# `RemoteWebSocketAdapter`、Unity 在线模式入口，以及 Gateway 90 秒重连宽限、每席位 256 帧缓存和 Snapshot + 序列补发。.NET 双远端实连完成 372 个决策并在中途重连；Unity 6 PlayMode 双远端完成 261 个决策，`T53_REMOTE_PLAYMODE_PASS` 且零 Error／Warning。Gateway 中断会回收全部 worker。见 `docs/validation/t53-remote-websocket.md`。
- [x] **T-5.4** | 预计 4h | 依赖 `T-5.3`
  - **操作**：在 MacBook Pro M1 Pro 上跑 `MTL_HUD_ENABLED=1` 与 Unity Profiler 压测 10 局，修复卡顿 GC Alloc 尖峰与残留 Asset 句柄。
  - **验证标准**：满足第六章 6.2 节所有性能指标（1080p 60FPS、内存 ≤ 3GB、10 局增长 ≤ 150MB）。
  - **验证记录**：Unity 6000.3.30f1、Metal arm64、1920×1080，连续 10 局真实 OCGCore 对局并同时运行 10 个可见压力特效。T9 最终实测平均 **301.32 FPS**，1% Low **91.94 FPS**，平均帧 3.32 ms，Batches 最大 **166**，峰值内存约 595 MiB，十局增长 **8.36 MiB**，Console 0 Error／0 Warning；热态 Mesh 18→18、Material 101→101、Font 2→2，Addressables 峰值 6、返大厅 0。见 `docs/validation/t9-performance.json` 与 `docs/validation/t9-release-gate.md`。
- [x] **T-5.5** | 预计 3h | 依赖 `T-5.4`
  - **操作**：补全 `LICENSE`（AGPL-3.0-or-later）、`THIRD_PARTY_NOTICES.md`，打包 macOS Apple Silicon `.app`（及 Windows x64 构建验证），在一个全新空目录执行 Clean Clone 跑通全流程验证。
  - **验证标准**：全部 Gate 通过，开源仓库可正式对外发布！
  - **验证记录**：根 `LICENSE` 与 `THIRD_PARTY_NOTICES.md` 已补全；从
    Clean Clone `b14afff` 重新通过环境检查、原生内核／Worker 构建、
    133 项 .NET 测试、Go race/vet、macOS arm64 签名 Player 构建与实机启动，
    以及 Windows x64 Player／运行时依赖构建验证。两平台包内各含 56 个声明文件，
    构建后 Git 工作区保持干净。Windows x64 后续经 Linux amd64 容器 + Wine 9.0
    兼容层实跑完整本地 OCGCore 对局，T9 历史包 SHA 为
    `ae76dc9277edbb1479407d48a4d53c5485cdb23f`；原生 Windows 真机双端联机仍未执行并如实标注。
    R3 三轮整改后的当前工作区门禁见 `docs/validation/r3-remediation-gate.md`，T9 历史记录见
    `docs/validation/t9-release-gate.md`；T5.5 历史记录见
    `docs/validation/t55-release-gate.md`。
