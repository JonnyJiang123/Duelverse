# 第一章：前期深度调研、原方案排雷与架构决策 (ADR)

> **写给小白的话**：  
> 做游戏最怕"第一天热情满满装环境，第三天发现网上找的教程版本不兼容、电脑显卡带不动、写到一半发现核心库版权有坑"。这一章就是帮你把所有**别人踩过的坑、上游源码的真实模样、以及为什么这么选**一次性讲透。读完这章，你不会再对任何技术选型感到心里没底。

---

## 1.1 调研背景与验证基准

在你的前期设想（来自 ChatGPT 共享调研）中，核心创意已经非常清晰且极具竞争力：

- **规则层**：不自己瞎编脆弱的新规则，而是站在游戏王成熟的开源自动化决斗生态上；
- **体验层**：打破传统模拟器"2D 纸片互撞"的枯燥感，实现**全 3D 怪兽实体化登场 + 《斗罗大陆：魂师对决》级别的电影运镜与必杀技能演出**；
- **研发方式**：个人开发 + AI Coding 辅助，先本地跑通爽感，再考虑联网与扩展。

为了把这份"宏观想法"变成**小白照着敲命令就能从 0 到 1 做出来**的工程文档，我们对相关上游仓库源码（`edo9300/ygopro-core`、`Fluorohydride/ygopro-core`、`ProjectIgnis/CardScripts`、`BabelCDB`、`MDPro3`、`WindBot` 等）与苹果芯片环境做了交叉核查，并设定了**两条不可妥协的工程基准**：

1. **最低硬件基准**：一台 **MacBook Pro M1 Pro（16GB 统一内存 + 512GB SSD，macOS Apple Silicon `arm64`）** 必须能跑通全部开发、编译、调试、资产加工与打包流程，且游刃有余。
2. **开箱开源合规**：代码仓库本身必须能合法开源、克隆后无需找盗版游戏资源就能直接开打完整一局。

---

## 1.2 上游开源生态一手实测评估

以下是经过源码核验的开源项目真实档案（特别纠正了网上常见的许可证误解与平台版本陷阱）：

| 项目名称 | 真实仓库 / 来源 | 核心能力 | 实际许可证 | 技术栈与版本现状 | 复用结论与建议 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **OCGCore (Project Ignis)** | `github.com/edo9300/ygopro-core` | 决斗状态机 + Lua 脚本虚拟机，支持最新大师规则 MR5 / Speed / Rush | **AGPL-3.0-or-later**（含 MIT 原作头） | C++17 + 内置 Lua，**Premake5** 构建（API v11.0） | **主引擎核心（必用）**。直接编译为 `libocgcore.dylib` (`arm64`) / `ocgcore.dll` |
| **OCGCore (Classic)** | `github.com/Fluorohydride/ygopro-core` | 经典 YGOPro 决斗规则核心 | **MIT** | C++ + Lua，使用旧版 `create_duel` / `process` 接口 | **仅作历史参考或未来 MIT 替换路线对比**，不与 EDOPro 卡脚本兼容 |
| **CardScripts** | `github.com/ProjectIgnis/CardScripts` | 上万张卡牌的 Lua 效果脚本与 `utility.lua` / `proc_*.lua` | **AGPL-3.0** | Lua（与 `edo9300/ygopro-core` 强绑定） | **外挂卡包核心参考**。内置 24 张原创卡脚本按其 `utility.lua` 写法编写 |
| **BabelCDB** | `github.com/ProjectIgnis/BabelCDB` | `cards.cdb` SQLite 卡牌基础数值与文本库 | 数据整理仓库（含卡名版权注意） | SQLite (`datas` + `texts` 表) | **结构完全复用**。主仓库只放原创 24 卡，外部卡池通过 BYOC 导入 |
| **WindBot-Ignite** | `github.com/ProjectIgnis/WindBot-Ignite` | 适配 EDOPro 协议的人机对战 AI | GPL/开源社区分支 | C# (.NET)，需注意 macOS arm64 编译/Mono 兼容 | **Phase 4 进阶接入**；Phase 1–3 先用自研纯 C# 轻量机器人 `HeuristicDuelBot` |
| **MDPro3** | `code.moenext.com/sherry_chaos/MDPro3` | Unity 6 (`6000.0.10f1`) 实现的现代 3D 风格决斗客户端 | 开源代码 + **非开源 Master Duel 资产** | Unity 6 + C#，但底层接入的是 **Fluorohydride/YGOPro1 协议** | **仅学习 UI 交互与 Unity 结构**！绝对禁止搬运其资源，也不要照搬它的旧协议解包代码 |
| **YGOProUnity_V2** | `github.com/lllyasviel/YGOProUnity_V2` | 早期 Unity 决斗客户端原型 | GPL-3.0 | Unity 5.6.7（极其老旧）+ 老 YGOPro 协议 | **仅作概念验证历史参考**，现代 Unity 6 工程无需参考其过时组件 |
| **Godot Duel Arena** | 开源 Godot 卡牌决斗项目 | 规则状态机与大量自动化测试集 | 开源 | Godot 4 | **反向印证**：77 张卡写了 1 万条测试仍未写完规则，证明**绝不能从零手写规则引擎** |

> **一句话总结生态复用率**：  
> 用好现成规则生态能直接省掉 **90%+ 的规则开发工作量**；我们真正要把时间花在刀刃上的，只有**原生桥接（Bridge）+ 3D 决斗盘交互 + 数据驱动电影级演出引擎 + 轻量化资产流水线**这四块。

---

## 1.3 原调研方案 5 大致命工程暗坑与修正方案

原 ChatGPT 调研在宏观方向上非常敏锐，但因为未在真实源代码与 Mac M1 Pro 上落地验证，埋了 **5 个足以让小白在第一周就彻底卡死的大坑**。我们已逐个排雷并给出根治方案：

### 暗坑 1：3D AI 生成显卡要求与 M1 Pro 硬件严重错配
- **原方案的问题**：推荐本地部署 `Microsoft TRELLIS.2` 或全精度 `Hunyuan3D-2.1` 批量生成怪兽模型，并注明"至少 24GB 显存 NVIDIA GPU"。
- **为什么会卡死**：MacBook Pro M1 Pro 只有 **16GB 统一内存**，且没有 NVIDIA CUDA 显卡。如果在本地硬装 PyTorch + 24GB 权重的 TRELLIS.2，要么环境依赖直接报错装不上，要么内存瞬间爆满、疯狂读写 SSD 导致系统死机卡死。
- **修正方案**：
  1. **Phase 0 ~ Phase 2 彻底零 AI 算力启动**：直接使用开源 **CC0 免费低模 3D 怪兽包**（如 Quaternius Monsters / Kenney 资源）+ Mixamo 免费动作，0 元、0 显卡依赖 10 分钟跑通游戏！
  2. **Phase 3 独创怪兽用"云端生成 + 本地 Blender 自动化"**：用免费/低成本云端 API（混元 3D 官网免费额度、Tripo3D / Meshy、Replicate 上的 UniRig，或按小时几块钱租用 AutoDL 云显卡）导出 `.glb`，再回到 M1 Pro 上用 **Apple Silicon 原生 Blender CLI Python 脚本**完成自动减面、归一化身高、挂载点校验。

### 暗坑 2：把 `OCGCore.dll` 当默认且缺失 macOS arm64 编译与调用保护
- **原方案的问题**：架构图里写着 `OCGCore.dll`，构建方式一笔带过，没有说明 Mac 苹果芯片如何编译、加载与防止内存崩溃。
- **为什么会卡死**：
  1. `.dll` 是 Windows 专用库，macOS 根本加载不了，Apple Silicon 必须编译成 **`arm64` 架构的 `.dylib`（动态链接库）**；
  2. `edo9300/ygopro-core` 默认使用的是 **Premake5** 构建系统，不是常见 CMake；
  3. macOS Apple Silicon 开启了严格的代码签名与只读内存保护：自编译 `.dylib` 如果不执行 `codesign`、或者 C# 回调没有 `[AOT.MonoPInvokeCallback]`、或者托管委托被 C# 垃圾回收器（GC）收走，Unity 会**直接闪退（SIGSEGV）**，连异常栈都看不到！
  4. `OCG_CardData` 里的 `setcodes` 指针如果不通过 `cardReaderDone` 回调手动释放，长期对局会持续内存泄漏。
- **修正方案**：第四章 [04-micro-implementation-engine.md](04-micro-implementation-engine.md) 直接提供一键式 `build_ocgcore_macos.sh`（自动调 Premake5 编译 arm64 + `lipo` 校验 + `codesign` 签名 + 部署到 Unity），以及**带 `GCHandle` 锁、内存释放、非零 Seed 校验的生产级 C# P/Invoke 封装代码**。

### 暗坑 3：混淆两代 YGOPro 协议（最隐蔽的二进制错位坑）
- **原方案的问题**：同时把 `MDPro3`、`YGOProUnity_V2` 和 `EDOPro (OCGCore)` 列为参考工程，未警示两者二进制协议并不兼容。
- **为什么会卡死**：`YGOProUnity_V2` 与 `MDPro3` 遵循的是 **Fluorohydride 老版 YGOPro 协议**（比如消息没有前置 `uint32` 长度、很多索引是 1 字节 `uint8`、`race` 是 32 位）；而 `edo9300/ygopro-core` v11.0 则是**全新设计的新版 C API 与消息流**（每条消息前自带 `uint32 size`、`loc_info` 占 10 字节、描述 `description` 占 8 字节 `uint64`、`sequence` 大多为 4 字节 `uint32`，但 `MSG_SELECT_BATTLECMD` 里的攻击列表 `sequence` 偏偏又保留了 `uint8`！）。一旦照抄老项目解包代码，读出来的卡号和坐标全都是乱码！
- **修正方案**：第四章直接依据 `edo9300/ygopro-core` 最新 `ocgapi.h`、`duel.cpp`、`playerop.cpp` 的一手结构，给出精确到字节的 `OcgMessageFramer` 与 `OcgBinaryReader` 规范。

### 暗坑 4：忽视 AGPL-3.0 传染性与卡图/IP 版权风险
- **原方案的问题**：轻描淡写建议"使用 BabelCDB + 自行美术资源"，没有区分 MIT 与 AGPL-3.0 的法律后果，也没有提供不依赖版权卡牌的可玩起点。
- **为什么会卡死**：
  1. `edo9300/ygopro-core` 和 `ProjectIgnis/CardScripts` 是 **AGPL-3.0-or-later**！只要你在服务端或客户端链接并分发它，整个关联工程必须按 AGPL-3.0 开源（包括你未来搭建的联机服务器！）；
  2. 直接把游戏王官网或《Master Duel》的卡名、卡图、模型放进 GitHub 仓库，极易收到版权下架通知（DMCA）。
- **修正方案**：
  1. **内置 100% 原创开源卡包《星界起源》**（24 张卡 + 2 套对局卡组 + CC0 模型），仓库克隆即合法可玩；
  2. 支持 **BYOC（Bring Your Own Content）外挂卡包目录**，让用户本地自行导入兼容数据包；
  3. 设计 **`IDuelEngineAdapter` 抽象接口**，让上层 UI、演出系统、3D 决斗盘完全不直接绑定 `ocgcore`，未来若要出商业闭源原创游戏，只需替换一个实现类（甚至接入 MIT 规则核心或自研简易规则内核）即可脱身。

### 暗坑 5：512GB 硬盘与 16GB 内存无预算导致爆盘卡顿
- **原方案的问题**：未统计开发工具盘空间与运行时内存分配。
- **为什么会卡死**：小白在 Mac 上经常习惯性去 App Store 点下载 **35GB+ 的完整版 Xcode**，再加上多个 Unity 版本、未压缩 4K 贴图、本地 AI 模型权重，很快 512GB 硬盘剩余空间跌破 20GB，Unity 打包直接失败、系统虚拟内存交换卡成幻灯片。
- **修正方案**：严禁安装完整 Xcode，只装 **2.5GB 的 `xcode-select` 命令行工具**；所有 3D 贴图严格限制 ≤ 1024×1024；建立全盘 ~28GB–35GB 与运行内存 < 3GB 的硬性看门狗预算。

---

## 1.4 六份正式架构决策记录（ADR-001 ~ ADR-006）

> **什么是 ADR？** 就像装修房子前签下的"定稿确认单"——白纸黑字写清"选了什么、放弃了什么、以后遇到什么情况再改主意"，避免开发到一半反复推翻重写。

### ADR-001：游戏客户端引擎选型 —— Unity 6 LTS + URP (Metal)
- **决策**：选用 **Unity 6 LTS（`6000.0 LTS` 或 `6000.3 LTS`，Apple Silicon 原生版）+ Universal Render Pipeline (URP)**。
- **为什么不选 UE5**：UE5 在 M1 Pro 16GB 上仅编辑器的阴影/Lumen/Nanite 内存与磁盘消耗（安装包 + 源码缓存动辄 50GB+）就会严重挤压 16GB 统一内存，打包体积庞大且二次元/卡牌 UI 生态明显不如 Unity 轻快。
- **为什么不选 Godot 4**：Godot 非常轻巧且 MIT 开源，但现阶段对"电影级多轨镜头时间轴（Timeline + Cinemachine）"与"炫酷 GPU 粒子（VFX Graph）"的成熟开箱工作流远弱于 Unity 6，小白用 AI Coding 写 C# Unity 脚本的资料命中率也高得多。
- **费用与硬件实测结论**：Unity Personal 对个人与年营收 20 万美元以下团队免费且无 Runtime Fee；Unity 6 原生运行在 Apple Silicon 上并通过 Metal 驱动 URP 与 VFX Graph Compute Shaders，M1 Pro 16GB 足以流畅胜任。
- **重新审视条件**：仅当项目团队转为纯 Godot 技术栈或需要引擎源码级修改时重启评估。

### ADR-002：决斗规则核心与抽象层 —— `edo9300/ygopro-core` v11.0 + `IDuelEngineAdapter`
- **决策**：主规则引擎锁定 **`edo9300/ygopro-core` v11.0（AGPL-3.0-or-later）**，同时在 C# 业务层之上强制包一层 **`IDuelEngineAdapter`** 接口。
- **理由**：游戏王规则存在几千个极易出错的边缘特例（时点错过、连锁逆序结算、伤判细分时点等），`edo9300` 维护着业界最完整的现代 MR5（含连接、灵摆、超量等）实现与社区脚本生态。而 `IDuelEngineAdapter` 把 C++ 指针和二进制消息隔绝在适配器内部，上层只面对干净的 C# 事件模型。
- **合规代价与逃生舱**：采用 `edo9300` 意味着**本开源项目同样采用 AGPL-3.0-or-later 开源分发**；若未来要推出商业闭源 IP，可通过替换 `IDuelEngineAdapter` 为纯自研规则引擎或基于 MIT 协议的 `Fluorohydride` 派生版实现彻底解耦。

### ADR-003：3D 资产生产策略 —— 三级降级呈现 + 云端生成/本地 Blender CLI
- **决策**：采用**分级降级渲染（Tier 1 专属模型 / Tier 2 骨架模板模型 / Tier 3 3D 全息投影卡）**，并把重型 AI 生图/生模搬到云端，本地 M1 Pro 仅运行 **Blender LTS 无头批处理 Python 脚本**。
- **理由**：即使靠 AI，4,600 张卡做独立模型也需数千人工小时，必须优先保"王牌怪兽出彩、全卡池随时能打"；M1 Pro 本地跑 Blender CLI 减面/调原点/绑 Socket 只需几秒钟，既稳又快。

### ADR-004：核心运行模式 —— 离散 Command/Event 驱动 + 规则态与演出态双轨分离
- **决策**：客户端维护两套状态——**`AuthoritativeDuelState`（权威规则快照，毫秒级秒更）** 与 **`VisualBoardState`（视觉演出状态，慢慢播动画）**；中间通过不可变事件队列与 `PresentationDirector` 衔接。
- **理由**：普通回合制手游点攻击就能从头播到尾，但游戏王存在**"攻击宣言后对手突然拍出一张盖卡反击"**的中断机制。双轨分离后：
  1. 规则先停在"等待响应"，演出先播"抬手蓄力循环"；
  2. 如果被对手卡片无效，演出立即中断播放"能量消散"，无需回滚错误的扣血数据；
  3. 玩家按"跳过演出（Skip）"或开启"竞技极速模式"时，视觉盘面直接对齐权威快照，绝不会出现"血量显示错了"或"卡死在半空"的 Bug。

### ADR-005：开源内容策略 —— 内置 24 张原创卡牌 + BYOC 外挂卡包
- **决策**：主仓库内嵌一套 **24 张完全原创版权卡牌《星界起源 / Astral Genesis》** 与配套 CC0 怪兽模型；同时提供标准 `content/packs/<pack_name>/` 目录规范，支持玩家/开发者自由挂载自定义 `.cdb` 与 `.lua`。
- **理由**：彻底杜绝侵权风险，同时确保任何人 `git clone` 下来就能在 5 分钟内打出一局包含召唤、装备、连锁、攻宣陷阱与胜负结算的完整 3D 对局。

### ADR-006：渐进式服务端路线 —— Phase 0–4 本地单机零服务器 → Phase 5 服务端权威
- **决策**：前 5 个阶段（约前 4–5 个月）**完全不搭建 Go 服务端、不装 PostgreSQL/Redis**，直接在客户端本地通过 `LocalOcgCoreAdapter` 运行，用内置 C# 机器人或本地 `WindBot-Ignite` 对打。直到单机版 3D 体验与演出打磨完毕，再在 Phase 5 启用实现同一接口的 `RemoteWebSocketAdapter`。
- **理由**：极大降低个人小白前期心智负担，把全部精力聚焦在"游戏好不好玩、3D 演出酷不酷"上。

---

## 1.5 个人开发预算与时间投入评估（M1 Pro 版）

### 方案 A：¥0 极致零成本学习与完整可玩路线（强烈推荐小白起步）
| 开支项目 | 实际工具与资源 | 费用 |
| :--- | :--- | :--- |
| 游戏引擎与渲染 | Unity 6 LTS Personal（免费，无 Runtime Fee） | **¥0** |
| 规则核心与数据库 | `edo9300/ygopro-core` + Lua + SQLite | **¥0** |
| 3D 建模整理与动作 | Blender LTS + Quaternius/Kenney CC0 怪兽包 + Mixamo 免费动作 | **¥0** |
| AI 辅助编程 | 你已有的 AI Coding 工具（按日常订阅） | **¥0 额外软件费** |
| 音效与背景音乐 | Kenney Audio / Freesound (CC0) / Sonniss GDC 免费音效包 | **¥0** |
| **合计（Phase 0 ~ Phase 4 完成单机版）** | — | **¥0** |

### 方案 B：¥500 ~ ¥3,000 进阶视觉打磨路线（Phase 3 引入独创高精怪兽与商业特效包）
| 开支项目 | 用途说明 | 估算费用 |
| :--- | :--- | :--- |
| 云端 3D 生成 / 绑定算力 | 混元 3D / Tripo3D / Replicate UniRig / AutoDL 按小时 GPU 租用生成 10~20 只原创王牌怪兽 | ¥300 ~ ¥1,000 |
| Unity Asset Store 精选特效/材质 | 高质量魔法阵、闪电、光束与二次元风格化 Shader 模板（省去手调粒子时间） | ¥200 ~ ¥1,200 |
| Phase 5 联机测试轻量云主机 | 2C4G 轻量应用服务器（部署 Go Gateway + Duel Worker 测试联机） | ¥100 ~ ¥800（半年） |
| **合计** | — | **¥600 ~ ¥3,000** |

### 3D 资产规模与人力杠杆参考
- **全手搓/全覆盖陷阱**：哪怕单只 AI 模型后处理仅需 4 小时，4,600 张卡也需要 18,400 小时（超过一个人干 9 年）。
- **Duelverse 聪明策略**：
  - **24 张原型卡**：2 只王牌怪兽走 Tier 1 英雄级精细打磨 + 4 只模板级 + 18 张全息立体卡（个人 **2 周**即可全套弄完）。
  - **未来扩展到 300 张热门卡池**：只需重点制作 **30 只热门王牌怪兽（Tier 1）** + **6 套通用骨架换皮（Tier 2）**，其余魔法陷阱及过渡怪兽统一走 **3D 全息投影卡（Tier 3）**，工作量完全在单人可控范围内！
