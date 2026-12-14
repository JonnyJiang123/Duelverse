# 第一章：前期深度调研、原方案排雷与架构决策 (ADR)

> **写给小白的话**：  
> 做手游最怕"第一天在电脑上跑得很开心，打包装进手机里却发现规则库加载不了、触控根本点不到、内存瞬间飙过 800 MB 被系统杀后台、发烫降频成幻灯片"。这一章就是把**上游开源生态实测、PC 转 Android 移动端 6 大工程暗坑、以及 7 份拍板架构决策 (ADR-001 ~ ADR-007)** 一次性讲透。读完这章，你会彻底明白为什么当前从 PC 基线（`9ebf6bc`）向 Android 手机端迁移可以实现 **100% 玩法复用与极限低资源占用**。

---

## 1.1 调研背景与双端工程基准

Duelverse 的核心定位始终明确：**硬核策略规则不重造轮子 + 全 3D 怪兽实体化登场 + 电影级运镜必杀演出**。在实际开发中，我们先在桌面端验证完了规则、协议、3D 演出与联机全链路（139 项 `.NET` 单测全绿），现正式确立**面向最终移动产品（Android 首发，预留 iOS 扩展）的双轨工程基准**：

1. **目标运行基准（Android 手机端硬红线）**：
   - 适配主流中端 64 位 Android 设备（骁龙 778G 同级、6GB RAM、Android 11–15、`arm64-v8a`）；
   - **运行内存 (Total PSS) ≤ 512 MB**（典型 320–400 MB）；
   - **整机归一化 CPU 占用 ≤ 20%**（`Raw% / Cores`，默认省电 30 FPS 档位，静止界面启用按需渲染）；
   - **磁盘总占用 ≤ 1 GB (1,024 MB)**（APK ≤ 80 MB；装机+解压+缓存 ≤ 350 MB；BYOC 与回放严格受 ≤ 512 MB 硬配额管控）。
2. **个人开发与编译基准（MacBook Pro M1 Pro 16+512）**：
   - 开发者无需高配台式机，一台 **MacBook Pro M1 Pro（16GB + 512GB）** 配合 Apple Command Line Tools（不装 35GB 完整 Xcode）与 Unity Android Build Support (SDK/NDK) + `adb`，即可完整完成纯 C# 回归、NDK 交叉编译、APK 打包与真机遥测。
3. **开箱开源合规**：仓库克隆即可按 MIT/CC0/AGPL-3.0 规范合法跑通完整对局，绝不打包侵权资产。

---

## 1.2 上游开源生态一手实测评估（移动端兼容视角）

| 项目名称 | 真实仓库 / 来源 | 核心能力 | 实际许可证 | 移动端技术栈与落地方案 | 复用结论与建议 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **OCGCore (Project Ignis)** | `github.com/edo9300/ygopro-core` | 决斗状态机 + Lua 虚拟机（MR5/Speed/Rush） | **AGPL-3.0-or-later**（含 MIT 原作头） | C++17 + 内置 Lua，NDK 交叉编译为 **`arm64-v8a` `libocgcore.so`（16KB 页对齐）** | **主引擎核心（100% 复用）**。P/Invoke 接口 `OcgNative.cs` 无需改名直接加载 `.so` |
| **OCGCore (Classic)** | `github.com/Fluorohydride/ygopro-core` | 经典 YGOPro 决斗规则核心 | **MIT** | 旧版 `create_duel` 接口 | **不直接采用**，仅作未来商业闭源 `IDuelEngineAdapter` 替换路线参考 |
| **CardScripts** | `github.com/ProjectIgnis/CardScripts` | `utility.lua` / `proc_synchro.lua` 与卡脚本生态 | **AGPL-3.0-or-later** | Lua，运行时随 `content-bundle.zip` 首启解压入 `persistentDataPath` | **100% 复用**，与 `OcgScriptReader` 回调直连 |
| **BabelCDB / SQLite** | `github.com/ProjectIgnis/BabelCDB` + SQLite 3.54.1 | `cards.cdb` 与客户端业务库存储结构 | SQLite 为 **Public Domain** | Android 7+ 禁止链接系统私有 `sqlite3`，须随包编译 **`libsqlite3.so` (`arm64-v8a`)** | **数据库结构与 `SqliteRepository` 100% 复用** |
| **WindBot-Ignite** | `github.com/ProjectIgnis/WindBot-Ignite` | EDOPro 协议高智商人机 AI | **AGPL-3.0-or-later** | PC 方案外挂 70MB `.NET 8` 子进程；**移动端改入纯 C# `Duelverse.WindBotCore` 编译进 IL2CPP** | **100% 保留进阶 AI 能力，同时消灭 70MB 包体与 W^X 禁令！** |
| **MDPro3** | `code.moenext.com/sherry_chaos/MDPro3` | Unity 6 现代 3D 决斗交互参考 | 代码开源 + 非开源资产 | 使用旧版 Fluorohydride 协议且重依赖商业资产 | **严禁搬运资产与旧协议代码**，仅借鉴移动端单指/盘面交互思维 |
| **Godot Duel Arena** | 开源 Godot 卡牌项目 | 规则状态机对比 | 开源 | 77 张卡写 1 万条单测仍未覆盖完整规则 | **反向印证**：移动端必须继续死守 `OCGCore` 开源规则底座 |

---

## 1.3 PC 转 Android 移动端 6 大致命工程暗坑与根治方案

经过对当前仓库 16,848 行代码与 Android 运行机制的逐行审计，单纯把 PC 版切换到 Android 打包会踩中以下 **6 个直接导致闪退、无声死锁或资源超标的暗坑**：

### 暗坑 1：Android 原生双库缺失 + 系统 `sqlite3` 私有拦截 + 16KB 页对齐
- **问题现场**：当前仓库只在 `Assets/Plugins/macOS/` 放了 `libocgcore.dylib`、`tools/native/windows/x64/` 放了 `ocgcore.dll` 与 `sqlite3.dll`。在 Android 7.0+ 上，系统禁止应用通过 `[DllImport("sqlite3")]` 加载 `/system/lib64/libsqlite3.so`（会抛出 `DllNotFoundException`）；此外 Google Play / Android 15 起强制 64 位原生库满足 **16KB ELF 内存页对齐**。
- **根治方案**：在 M1 Pro 上利用 Unity 自带的 Android NDK (`clang` / `clang++`) 交叉编译 `arm64-v8a` 架构的 **`libocgcore.so`**（链接静态 `c++_static`）和基于 SQLite 3.54.1 amalgamation 的 **`libsqlite3.so`**，链接参数强制附加 **`-Wl,-z,max-page-size=16384`** 并 `llvm-strip`，部署到 `Assets/Plugins/Android/arm64-v8a/`。C# `OcgNative.cs`、`SqliteRepository.cs`、`DeckRepository.cs` 几乎零改动即可通过 IL2CPP AOT 与 `GCHandle` 安全调用。

### 暗坑 2：WindBot 外置子进程在 Android 10+ 被 W^X 拦截且浪费 70MB
- **问题现场**：当前 PC 方案（`WindBotAdapter.cs:35` + `DuelSessionManager.Remote.cs:19-57`）通过 `Process.Start` 拉起独立可执行程序 `Duelverse.WindBotWorker`，附带自包含 `.NET 8` 运行时占用 **70 MB**。在 Android 10+（API 29+）上，SELinux 与 W^X（Write XOR Execute）策略严格禁止从应用可写目录执行二进制文件，且手机打包带一个 70MB 的冗余 `.NET 8` 运行时会直接拖垮磁盘和内存红线。
- **根治方案**：利用 `engine/Duelverse.WindBotWorker/` 本身仅依赖纯 C# `WindBotSession` + `ExecutorBase` 的特性，抽离出零系统进程依赖的 **`engine/Duelverse.WindBotCore/`** 纯 C# 类库与 **`InProcessWindBotAdapter`**（直接实现 `IDuelBot`），在 Android 端由 Unity IL2CPP 同进程同步调用。**100% 保留进阶 AI，立省 70 MB 安装包空间与 ~60 MB 内存！**

### 暗坑 3：Android `StreamingAssets` 为 `jar:file://` 压缩流，SQLite 与 `CardPackLoader` 无法直读
- **问题现场**：`ContentCatalogService.cs:22` 使用 `Path.Combine(Application.streamingAssetsPath, "Duelverse")` 直接做 `Directory.Exists`、`SqliteRepository`（POSIX/C `fopen` 路径）和 Lua 文件读取。在 Android APK 中，`StreamingAssets` 位于 ZIP 内部（`jar:file:///.../base.apk!/assets`），底层 C 函数 `sqlite3_open_v2` 根本打不开。
- **根治方案**：构建脚本在打包前将内置 `packs/astral_genesis`、`shared/ignis` 与 `notices` 压缩为 `StreamingAssets/Duelverse/content-bundle.zip`（仅 ~250–350 KB）并附 `content-manifest.json`。手机首次冷启（或版本变更）时，由 `AndroidContentUnpacker` 通过 `UnityWebRequest` 流式读取并解压至 `Application.persistentDataPath/builtin_content/`，后续所有 C# 与 C++ 逻辑直接操作真实可读写沙盒路径。

### 暗坑 4：9 处硬编码鼠标/键盘输入与 0 处刘海屏安全区适配
- **问题现场**：源码核查发现 9 处核心交互仅响应桌面输入（如 `AttackArrowController.cs:75` 仅读 `Mouse.current`、`ChainResponseOverlay.cs:78` 仅右键取消、`DeckBuilderUi.cs:292` 仅右键减卡、`MonsterGalleryInput.cs:18` 仅滚轮缩放、`ReplaySessionController.cs:225` 用右键+WASD+ESC），更有 **`PresentationControlOverlay.cs:26` 的真实阻塞 Bug**：`if (bridge == null || Keyboard.current == null) return;` 导致没有外接键盘的手机上连右上角速度文字都不会刷新！此外，11 个 UI Canvas 无一接入 `Screen.safeArea`，挖孔屏和底部手势条会直接遮挡 `己方 LP` 与手牌。
- **根治方案**：引入统一触控与输入抽象 **`MobilePointerInput`** + 通用 **`SafeAreaFitter`**，锁定横屏（`LandscapeLeft / LandscapeRight`），并将悬停、右键、滚轮、快捷键 100% 映射为符合手游直觉的点击/长按/单指拖拽/双指捏合与触控按钮。

### 暗坑 5：VFX Graph Compute 与 HDR 高刷在手机端爆内存、冲破 20% CPU
- **问题现场**：`DuelVfx.cs:22-28` 在创建 `DuelVfxFallback`（Shuriken）基础上又强制叠加 `VisualEffect`（VFX Graph GPU 粒子）；`Mobile_RPAsset.asset` 当前开启 `HDR (m_SupportsHDR: 1)`、`1024` 阴影与附加光；且游戏全局未限帧（高刷手机会跑满 90–120 FPS）、无刚体场景每帧还在跑 PhysX、`Lobby/Gallery` 常驻 `1280×800×24bit` RT、默认字体直接加载 `7.9 MB` 完整 `NotoSansSC-Regular.otf`。桌面测试虽稳 301 FPS，但在手机上极易突破 **512 MB PSS** 与 **20% CPU** 红线并严重发热。
- **根治方案**：在移动端构建管线自动启用 **`Pooled Shuriken` 单层特效（≤ 600 粒子）** 并剥离 VFX Graph Compute 资产；URP 切 SDR、`RenderScale 0.75–0.85`、`Shadow 512`、`StoreActions=Discard`；新增 **`MobilePowerGovernance`**（默认 30 FPS 省电模式，可选 60 FPS；静止界面 `OnDemandRendering`；`Physics.simulationMode = Script`；Android 系统 CJK 字体优先；22kHz 单声道缓存音效；削减无用内置 Unity 模块）。

### 暗坑 6：3D AI 算力与 512GB 个人开发机防爆盘（继承并延续）
- **根治方案**：继续严禁在 16GB M1 Pro 上跑本地 CUDA 大模型（使用 CC0 或云端 AI 生模 + M1 Pro 本地 Blender CLI `--mobile` 脚本把 Tier 1 压至 ≤ 12,000 面、Tier 2 ≤ 6,000 面、ASTC 压缩）；**严禁安装 35GB 完整 Xcode**，M1 Pro 上只装 Command Line Tools + Unity Android Build Support (SDK/NDK) + `adb`。

---

## 1.4 七份正式架构决策记录（ADR-001 ~ ADR-007）

### ADR-001：游戏客户端引擎与渲染配置 —— Unity 6 LTS + URP Mobile (`Vulkan / OpenGL ES 3.2`)
- **决策**：继续使用 **Unity 6 LTS (`6000.3.30f1`) + Universal Render Pipeline (URP Mobile)**，Android 构建目标锁定 **`IL2CPP + ARM64 (arm64-v8a)`**，图形 API 优选 **Vulkan**（回退 OpenGL ES 3.2）。
- **理由**：现有 16,848 行工程已在 Unity 6 LTS 上打磨完备；切换 URP Mobile SDR 配置可最大化利用手机端 Tile-Based GPU（TBDR）的 `StoreActionsOptimization = Discard` 带宽优势，相比 UE5 更易守住 512 MB 内存与 80 MB 安装包红线。

### ADR-002：决斗规则核心与抽象层 —— `edo9300/ygopro-core` v11.0 (`libocgcore.so`) + `IDuelEngineAdapter`
- **决策**：规则核心继续锁定 **`edo9300/ygopro-core` v11.0（AGPL-3.0-or-later）**，Android 端通过 NDK 编译为 `arm64-v8a`（**16KB 页对齐**）`libocgcore.so`；外挂公有领域 `libsqlite3.so`。上层全部通过 **`IDuelEngineAdapter`** 访问，确保 139+ 纯 C# 单测与服务端逻辑 100% 共用。

### ADR-003：3D 资产与渲染降级策略 —— 三级视觉呈现 + 移动端低面 ASTC 资产管线
- **决策**：维持 `Tier 1 英雄专属 / Tier 2 骨架模板 / Tier 3 3D 全息立体卡` 三级架构，保障 100% 卡池随时可玩；移动端 `process_monster.py --mobile` 强制限制 Tier 1 ≤ 12,000 面（含 LOD1 ≤ 6,000）、Tier 2 ≤ 6,000 面、骨骼 ≤ 48、贴图使用 **ASTC 6x6 / 8x8**。

### ADR-004：核心运行模式 —— 离散 Command/Event 驱动 + 规则态与演出态双轨分离
- **决策**：保留客户端 **`AuthoritativeDuelState` + `VisualBoardState` + `PresentationDirector`** 双轨解耦设计。这不仅解决攻击宣言连锁中断问题，还让移动端遭遇来电、锁屏或切后台再切回时，只需一行 `SynchronizeAfterStep()` 即可 100% 无缝对齐真实牌局，绝不会卡死。

### ADR-005：开源内容与移动端存储策略 —— 内置 24 卡热解压 + SAF BYOC（≤ 512 MB 配额）
- **决策**：内置 24 张完全原创卡牌《星界起源》在打包期压缩为 `content-bundle.zip`，首启异步解压入沙盒目录；用户外部卡包通过 Android SAF（存储访问框架）选择器拷贝或解压至 `persistentDataPath/user_packs/`，受 **512 MB 存储硬配额守护**，从根源上保证总磁盘占用 ≤ 1 GB。

### ADR-006：单机→联机平滑演进 —— 同进程 `InProcessWindBotAdapter` + 移动弱网 `RemoteWebSocketAdapter`
- **决策**：单机本地直连 `libocgcore.so` 与同进程 `Duelverse.WindBotCore`（彻底淘汰 PC 70MB 外部进程方案）；联机阶段启用同一接口的 `RemoteWebSocketAdapter` 对接 Go WebSocket Gateway + C++ Duel Worker，并针对手机 Wi-Fi ↔ 5G 切换与切后台场景将服务端重连宽限拓展至 120 秒、客户端实现后台恢复即刻重连。

### ADR-007：移动端极限低占用资源治理 —— `512 MB PSS / 20% CPU / 1 GB Disk` 硬看门狗
- **决策**：在客户端设立 **`MobilePowerGovernance`** 与 **`DiskQuotaGuard`** 两道运行时治理守门员：
  1. **CPU ≤ 20%**：默认采用 **30 FPS 省电刷新率**（设置页提供 60 FPS 流畅切换），静态界面（大厅/选卡/等待对方思考）触发 `OnDemandRendering` 降半渲染；关闭无刚体场景自动物理步进；VFX 走单层对象池化 Shuriken；
  2. **RAM ≤ 512 MB**：关闭 HDR，缩小/按需刷新离屏 RT，OS 字体优先 + 子集兜底，22kHz 单声道缓存音频，每次退出对局/图鉴主动 `Addressables.Release` + `Resources.UnloadUnusedAssets()`；
  3. **Disk ≤ 1 GB**：安装包与初始数据控制在 ~250–350 MB，对回放与 BYOC 卡包实施 ≤ 512 MB 配额上限。

---

## 1.5 个人开发与验证预算评估（M1 Pro + Android 真机）

### 方案 A：¥0 极致零成本完整闭环（强烈推荐）
| 开支项目 | 实际工具与资源 | 费用 |
| :--- | :--- | :--- |
| 游戏引擎与打包工具 | Unity 6 LTS Personal + Android Build Support (OpenJDK/SDK/NDK) + `adb` | **¥0** |
| 规则核心与数据库 | `edo9300/ygopro-core` + Lua + SQLite 3.54.1 Public Domain | **¥0** |
| AI 陪练 | 纯 C# 自研 `HeuristicDuelBot` + 进程内 `Duelverse.WindBotCore` | **¥0** |
| 3D 模型与动画 | Quaternius CC0 怪兽模型 + Blender CLI 移动端自动化减面 | **¥0** |
| 真机部署与遥测 | 一台日常使用的 Android 手机 + USB 数据线 + `tools/verify_android_adb.sh` | **¥0** |

### 方案 B：¥500 ~ ¥3,000 进阶美术与公网联机测试
| 开支项目 | 用途说明 | 估算费用 |
| :--- | :--- | :--- |
| 云端 AI 3D 资产扩充 | 混元 3D / Tripo3D 等生成更多原创英雄怪兽，再用 M1 Pro Blender CLI 压进 ≤ 12k 面 | ¥300 ~ ¥1,000 |
| 轻量化云测试服 | 2C4G 轻量云主机部署 Go Gateway + Duel Worker 测试跨手机公网 Wi-Fi/5G 联机 | ¥100 ~ ¥800（半年） |
