# 第十一章：Duelverse PC 基线到移动端（Android 优先）100% 功能复用迁移方案

> **文档定位与基线依据**：
> 本方案立足仓库当前可运行基线 **`9ebf6bc`**（`137` 个 `.cs` 文件共 `16,848` 行，其中客户端运行时 C# `11,747` 行、纯 C# 核心底座 `3,791` 行；`139` 项 `.NET` 单测、Go `-race`、Unity PlayMode 全绿），规划将游戏完整迁移至 **移动端优先（Android `arm64-v8a` 首发，预留 iOS 接口）**。
> **两大硬性约束**：
> 1. **100% 玩法与系统功能复用**：绝不通过砍功能来凑指标——单机快战、24 张《星界起源》原创卡规则、三级 3D 表现、攻宣蓄力与陷阱打断、三档倍速与跳过对齐、卡组构筑与 `.ydk` 导出、3D 怪兽图鉴、确定性 `.dvr` 3D 回放、BYOC 外挂卡包、高智商 WindBot AI、Go 权威联机、断线重连与信息迷雾**必须全部保留**；
> 2. **极限资源红线**：在主流中端 Android 手机（骁龙 778G 同级 / 6GB RAM / `arm64-v8a`）上达到 **Total PSS ≤ 512 MB**、**8 核归一化 CPU 占用 ≤ 20%**、**整机总磁盘占用 ≤ 1 GB**。

---

## 第一章：当前 PC 实现全景盘点与 100% 功能复用评估

### 1.1 代码资产结构与跨平台复用盘点（实测统计）

对仓库基线 `9ebf6bc` 的全量扫描统计如下，纯 C# 隔离架构使我们得以免重写地继承绝大部分核心资产：

| 目录 / 模块 | 文件数 | 代码行数 / 体积 | 移动端复用率 | 迁移策略与核心改动点 |
| :--- | :---: | :---: | :---: | :--- |
| `engine/Duelverse.Core` | 5 | 519 行 (84 KB) | **98%** | **直接复用**。保留权威状态、信息迷雾、SQLite 读取与 BYOC；增加 `DiskQuotaGuard` 512MB 上限检查与沙盒安全初始化 |
| `engine/Duelverse.Protocol` | 8 | 413 行 (104 KB) | **100%** | **零改动复用**。EDOPro v11.0 字节解包器完全平台无关 |
| `engine/Duelverse.EngineAdapter` | 15 | 2,135 行 (224 KB) | **92%** | **高度复用**。`OcgNative` / `OcgDuelHandle` P/Invoke 不动；新增 `InProcessWindBotAdapter` 取代子进程 `WindBotAdapter`；优化 `RemoteWebSocketAdapter` 切后台即刻重连 |
| `engine/Duelverse.WindBotWorker` | 4 | 724 行 (44 KB 源码) | **100% 逻辑复用** | 拆出 `WindBotSession` + `windbot-ignite/ExecutorBase` 转为纯 C# 库 `Duelverse.WindBotCore`，**消除 70MB `.NET 8` 运行时与 `Process.Start`** |
| `Assets/Game/Arena` | 2 | 110 行 | **85%** | `BoardLayoutConfig` 复用；`UiFontProvider` 改为 Android 系统 CJK 字体优先 + 可选子集字库 |
| `Assets/Game/VFX` | 5 | 475 行 (872 KB) | **80%** | 改造 `DuelVfx.cs` 走**单层对象池化 Shuriken**（≤ 600 粒子），移动端构建剔除 `VFX Graph` Compute 资产 |
| `Assets/Game/Presentation` | 14 | 2,458 行 (404 KB) | **88%** | `PresentationDirector` / `AttackPresentationController` 状态机零改；`Duelverse_ToonLit.shader` 改 `half` 精度；`AudioTrackExecutor` 改单声道缓存；退出场释放显存 |
| `Assets/Game/UI` | 14 | 2,504 行 | **72%** | 全部 UI 布局逻辑复用；接入 `SafeAreaFitter` + `MobilePointerInput` 重构 9 处键鼠脚本，删除每帧悬停射线 |
| `Assets/Game/App` | 18 | 2,409 行 | **78%** | 增加 `AndroidContentUnpacker`、`MobilePowerGovernance`、`OnApplicationPause` 处理，安卓禁用进程版 `FindWindBotWorker` |
| `content/` (`packs` + `shared`) | — | 432 KB | **100%** | **完全复用**。构建期打成 `content-bundle.zip` 首启解压至 `persistentDataPath` |
| `Assets/Game/Monsters/AstralGenesis` | — | 6.4 MB | **100% 形态降面** | 保持 6 只首发模型；经 Blender `--mobile` 压至 ≤ 12k/6k 面、≤ 48 骨 + **ASTC 压缩**（彻底剔除 5.1 MB `PoC/`） |
| `server/` (Go + DuelWorker) | — | 服务端独立部署 | **100%** | **直接服务移动端**。`rooms.go` 建议将重连宽限由 90s 升至 120s 以匹配手机切后台 |
| `Assets/Editor` (测试与构建) | 50 | 5,021 行 | 仅编辑期 | 不打入 APK；扩展 `DuelversePlayerBuilder.Android.cs` 负责 IL2CPP APK/AAB 构建 |

> **总计复用率**：运行时 C# 代码 **~88% 直接或微调复用**（仅约 12% 属于输入/权限/资源解压/功耗等平台适配新代码），底层规则、协议、AI 策略与服务端实现 **接近 100% 复用**。

---

### 1.2 全功能 100% 对等迁移对照表（20 项全保留）

| 序号 | 核心功能模块 | PC 当前实现 | 移动端（Android）100% 复用落地方案 | 改动性质 |
| :---: | :--- | :--- | :--- | :---: |
| 1 | **主大厅与卡组切换** | `SessionFlowUi` + `LobbyMonsterPreview` (640×800 RT) | `SafeArea` 适配布局 + 单指旋转预览 + **384×480 16bit 按需渲染 RT** + 新增画质/服务器设置弹窗 | 轻度适配 |
| 2 | **301 FPS 本地 OCGCore 对局** | `libocgcore.dylib` + `LocalOcgCoreAdapter` | NDK 编译 16KB 页对齐 **`libocgcore.so`** + 同签名 P/Invoke + 默认 30FPS 省电（可选 60FPS） | 原生替换 |
| 3 | **24 张《星界起源》卡池与脚本** | `StreamingAssets/Duelverse/packs/` 直读 | 构建期打入 `content-bundle.zip` → 首启 `AndroidContentUnpacker` 解压至 `persistentDataPath` | 路径适配 |
| 4 | **SQLite 读写与用户卡组库** | 调系统 `sqlite3` / Win `sqlite3.dll` + `chmod` | 随包编译 Public Domain **`libsqlite3.so`** (16KB 对齐)，直接读写可写沙盒库 | 原生替换 |
| 5 | **手牌扇形操作与气泡菜单** | `HandFanCard` 悬停上浮 (`OnPointerEnter`) + 左键点击 | 取消悬停依赖；点击首次上浮亮边并弹出气泡菜单，**长按 0.35s 打开手牌详图**，支持横向滑动 | 交互升级 |
| 6 | **格位/祭品/墓地/表示选择** | `DuelSelectionController` `Mouse.current` 射线 | 改为 `MobilePointerInput` 按下世界坐标选格 + 大行高滑动多选面板 | 输入统一 |
| 7 | **战斗阶段 3D 攻击箭头** | `AttackArrowController` 仅鼠标拖拽 | 单指按住可攻怪兽拖出 3D 箭头，**差值/直攻文本上移 +120px 避免被手指遮挡** | 输入升级 |
| 8 | **左下悬浮卡牌详图窗** | `DuelHud.LateUpdate` 每帧检测鼠标位置射线 | **删除每帧检测**！改为点击场上卡/长按手牌弹出可折叠详情抽屉（节省 CPU 与零 GC） | 功耗+交互 |
| 9 | **连锁响应窗口 (`ChainResponseOverlay`)** | 窗口按钮 + 右键快速取消 | 拇指友好大按钮 + **监听 Android 系统返回键 (`Escape`) 取消**，无右键依赖 | 输入适配 |
| 10 | **三档倍速 & 跳过演出** | `PresentationControlOverlay`（存在无键盘不更新 Bug） | 修复 `Keyboard.current == null` 提前返回 Bug；改为安全区右上角纯触控胶囊 | Bug修复 |
| 11 | **三级 3D 怪兽视觉降级** | Hero / Template / Hologram + Addressables | 同工厂逻辑 + 移动端 12k/6k 面 + ASTC 压缩 + 退大厅强制 `Release` 控 PSS | 资产调优 |
| 12 | **攻宣蓄力与陷阱打断状态机** | `AttackPresentationController` (`ChargeHold` / `Aborted`) | 100% 逻辑复用，切后台自动平滑同步状态防止演出悬挂 | 零改复用 |
| 13 | **技能特写与粒子/音效演出** | `DuelVfx` 双层（Shuriken+VFX Graph）+ 每触发合成双声道 | **单层对象池化 Shuriken (≤ 600 粒子)** + **22kHz 单声道全局缓存 `AudioClip`** | 性能改造 |
| 14 | **Toon 着色器与溶解消散** | `Duelverse_ToonLit.shader` (float 精度 + 溶解门控) | 片段计算改 **`half` 精度**，关闭多余变体与软阴影，保留完美灼烧溶解效果 | 精度优化 |
| 15 | **卡组构筑器 & `.ydk` 导出** | 候选左键加/拖拽 + **`DeckDecrementOnRightClick` 右键减** | 保留触控拖拽 + 卡池加号键 + 已选卡牌点击弹出 `[-1 | 详情 | +1]` 浮条 | 交互升级 |
| 16 | **3D 怪兽图鉴实验室** | `1280×800` RT + 拖拽旋转 + **仅滚轮缩放** | `768×480` 16bit RT + 单指旋转 + **双指捏合缩放** + 右下 `[+]/[-]` 按钮 | 手势扩展 |
| 17 | **`.dvr` 确定性 3D 回放剧场** | `ReplaySessionController` + **右键/滚轮/WASD/ESC** | 顶部安全区紧凑条 + 单指环绕 + **双指捏合/平移** + `[复位视角]` 按钮 | 手势扩展 |
| 18 | **BYOC 外挂卡包热加载** | `content/user_packs/` 手动放目录 | 接入 Android SAF 导入 `.zip`/文件夹至 `persistentDataPath/user_packs/`，受 **512MB 配额拦截** | 存储守卫 |
| 19 | **进阶高智商 `WindBot` AI** | 70MB `Duelverse.WindBotWorker` 子进程 (`Process.Start`) | **重构为同进程纯 C# `Duelverse.WindBotCore` (`InProcessWindBotAdapter`)**，功能 100% 不减 | 架构降本 |
| 20 | **在线联机、重连与信息迷雾** | Go Gateway + `RemoteWebSocketAdapter` (90s 宽限) | `OnApplicationPause` 后台挂起恢复即刻 `RECONNECT` + 120s 宽限 + Wi-Fi/5G 切换续盘 | 弱网加固 |

---

## 第二章：极限低占用资源预算拆解（RAM ≤ 512MB / CPU ≤ 20% / Disk ≤ 1GB）

### 2.1 运行内存预算拆解（目标 Total PSS ≤ 512 MB）

对照当前 PC 实测基线（[t9-performance.json](validation/t9-performance.json)：macOS 峰值驻留 `595 MiB (624 MB)`、Unity 内部分配仅 `110.5 MB`），移动端受限于系统本身只给中端游戏留约 500–700 MB 安全水位（超 512 MB 在 6GB 后台保活手机极易触发 OOM Kill）。下表将 **512 MB** 精准切分至 12 个运行子系统：

| 内存子系统 | PC 基线估算 | **Android 峰值目标** | **硬上限预算** | 精确削减策略与责任模块 |
| :--- | :---: | :---: | :---: | :--- |
| 1. Unity Runtime + IL2CPP 二进制映射 | ~110 MB | **68 MB** | 80 MB | 裁剪 `Packages/manifest.json` 12 个冗余内置包；开启 `Managed Stripping Level = High`；纯 arm64 单架构映射 |
| 2. C# 托管堆 (Mono/IL2CPP Boehm Heap) | ~45 MB | **28 MB** | 38 MB | 去除 `HandFan`/Hover 高频分配；对象池化 Shuriken 与 Audio；`Replay` 等采用轻量集合；增量 GC (`Incremental GC`) |
| 3. URP Render Pipeline & 帧缓冲 (VRAM/PSS) | ~75 MB (1080p HDR) | **24 MB** | 35 MB | **关闭 HDR** (FP16 → SDR RGBA8)；`RenderScale 0.80` (~720p)；Shadow 512 1 级；`StoreActions = Discard` 免回写 |
| 4. 怪兽与 UI 贴图资源 | ~65 MB | **38 MB** | 50 MB | **Android ASTC 6x6 / 8x8 硬件压缩**；Tier2 上限 512；Normal/Mask ≤ 256；`isReadable = false` |
| 5. 3D 网格与动画片段 (SkinnedMesh / Clips) | ~35 MB | **18 MB** | 25 MB | 剥离 5.1MB `PoC/` 测试模型；Tier1 ≤ 12k / Tier2 ≤ 6k；`Mesh Compression = Medium` + `Optimize Mesh` |
| 6. 着色器资产与 PSO 管线缓存 | ~48 MB | **18 MB** | 25 MB | **移动端移除 VFX Graph Shader**；`IPreprocessShaders` 剔除 Fog/ProbeVolume/Deferred/SSAO 死变体 |
| 7. UI 字体资源 (`UiFontProvider`) | ~28 MB (7.9MB OTF+动态缓存) | **12 MB** | 20 MB | **优先调用 Android 系统 `Noto Sans CJK` 共享字体页面**（无需自加载）；可选子集兜底限制 2048px 纹理集 |
| 8. 特效系统 (`VfxPool` Shuriken) | ~65 MB (VFX Graph Compute) | **8 MB** | 12 MB | **全量改为轻量池化 Shuriken**，单特效 ≤ 600 粒子，同场预热池上限 8 实例 |
| 9. 音频缓冲 (`AudioTrackExecutor` & DSP) | ~12 MB | **3 MB** | 5 MB | `22050 Hz` **单声道缓存**全部 ~9 个核心动作音效（总时长 < 6.5 秒 ≈ 280 KB PCM） |
| 10. OCGCore + Lua + SQLite + WindBotCore | ~78 MB (含 60MB 外置 .NET8 WindBot) | **22 MB** | 32 MB | **`WindBotCore` 并入宿主进程节省 60 MB**；`libocgcore.so` + Lua VM + SQLite 页缓存严格控在 20MB 内 |
| 11. 离屏 RenderTexture (大厅/图鉴) | ~16 MB (1280×800×24bit) | **2.5 MB** | 4 MB | 大厅 `384×480`、图鉴 `768×480`、`16-bit depth`、退出立即 `Release()` |
| 12. Vulkan/GLES 驱动 & Android OS 开销 | ~47 MB | **95 MB** | 134 MB | Vulkan 驱动分配与 Android SurfaceFlinger 共享图形缓冲预留充足余量 |
| **合计 (Total PSS)** | **624 MB 峰值** | **~336 MB 典型** | **460 MB 峰值 (硬红线 ≤ 512 MB)** | 保留 **≥ 52 MB (10%) 安全缓冲空间** 应对 6 怪同场大招峰值！ |

---

### 2.2 CPU 占用预算与降耗设计（目标 8 核归一化 ≤ 20%）

#### 标准化计算口径（防止“单核 100% 误看成 12.5%”或“直接加和看成 160%”）
在 Linux/Android `top` 命令中，`%CPU` 常显示单核满分 100%、8 核满载 800% 的叠加值；用户及测试规范关心的整机 CPU 占比统一定义为**8 核归一化占空比**：
$$\text{Normalized CPU\%} = \frac{\text{topRawCpu\%}}{\text{LogicalCoreCount (8)}} \quad (\text{亦与 } \texttt{dumpsys cpuinfo}\text{ 百分比口径直接一致})$$

在骁龙 778G（4×A78 + 4×A55，8 核）上的 CPU 分场景预算及核心削峰机制：

| 游戏场景状态 | 渲染 / 刷新策略 | 归一化 CPU 预算 | 峰值允许阈值 | 关键降耗技术手段 |
| :--- | :--- | :---: | :---: | :--- |
| **退回桌面 / 来电后台** | `OnApplicationPause(true)` 停主循环渲染与 WebSocket 心跳 | **≤ 0.5%** | **≤ 1.0%** | 仅保留极简 OS 生命周期等待 |
| **主大厅 / 构筑 / 图鉴静止态** | `OnDemandRendering.renderFrameInterval = 2`（实际渲染 15 FPS） | **4% – 6%** | ≤ 8% | 无人拖动/未播动画时不提交高频率场景渲染；RT 暂停更新 |
| **对局中·己方长考/待命** | 30 FPS 基础节拍 + `Physics.simulationMode = Script` | **6% – 10%** | ≤ 12% | 0 刚体场景彻底关闭每帧 PhysX 步进；消除桌面端残留的每帧 Hover 射线；`HandFan` 仅脏标记刷新 |
| **对局中·正常出牌/召唤/攻击** | 默认 **30 FPS**（`targetFrameRate = 30`，`vSyncCount = 0`） | **11% – 15%** | **≤ 18%** | `WindBotCore` 单次决策 < 25ms 且放在分帧协程执行；VFX/Audio 池化零堆分配；骨骼双权重蒙皮 (`skinWeights=2`) |
| **极限压力（6 怪 + 必杀 + 连锁爆发）** | 30 FPS + SRP Batcher (`Batches ≤ 90`) + 无 VFX Compute | **15% – 18%** | **≤ 20.0%** | 禁用主线程 `Resources.UnloadUnusedAssets` 在战斗中触发，移到回大厅时机；开启 `Incremental GC` (2ms 时间片) |
| *(可选设置)* **流畅高帧档 (60 FPS)** | 玩家手动在设置开启，供旗舰机（骁龙 8 系）体验 | 18% – 28%（豁免功耗档） | — | 发版默认档死守 **30 FPS 省电模式** 以满足通用中端机 **≤ 20%** 硬红线 |

---

### 2.3 磁盘占用预算与配额守卫（目标总磁盘 ≤ 1 GB）

先看当前 PC 版打包实况的问题根源：`Builds/release-macos-arm64` 为 `222 MB`，其中 **`tools/windbot` 就占了 70 MB**，完整字库 `NotoSansSC-Regular.otf` 占 **`7.9 MB`**，未清理的测试目录 `PoC/` 占 **`5.1 MB`**！移动端通过彻底清剿这三大体积毒瘤，将装机与全部运行磁盘死死锁在 **1 GB（1,024 MB）以内**：

| 磁盘存储项 | PC 基线参考 | **Android APK / 沙盒目标** | **硬性上限** | 压缩、裁剪与配额管控方式 |
| :--- | :---: | :---: | :---: | :--- |
| **安装包本体 (`base.apk` / `.aab`)** | 222 MB (macOS .app) | **52 – 72 MB (APK)** / **45 – 62 MB (AAB)** | **≤ 80 MB** | 移除 70MB WindBot 独立运行时；剔除 5.1MB `PoC/`；去掉 12 个无用 Unity 模块；可选 1.4MB 字体子集或 OS 字体 |
| **解包安装原生代码 (`lib/` & OAT)** | 随 .app | **38 – 55 MB** | ≤ 80 MB | 纯单架构 `arm64-v8a`（不编 `armeabi-v7a`），`libocgcore.so` (~1.2MB stripped) + `libsqlite3.so` (~0.9MB) + `libil2cpp.so` (High Stripping) |
| **首启解压内置内容 (`builtin_content/`)** | 432 KB | **~500 KB** | ≤ 5 MB | `cards.cdb` + `duelverse.db` + 24 Lua + JSON + `ignis/`（首启自动从 `content-bundle.zip` 解出，且清理旧临时包） |
| **Addressables 怪兽缓存 (`ASTC`)** | 11.5 MB (`Assets/Game/Monsters`) | **3.5 – 6.0 MB** | ≤ 15 MB | 6 只首发模型降面至 ≤ 12k/6k + ASTC 6x6 贴图压缩，彻底剥离 `PoC/` |
| **Unity Shader 缓存 & 玩家数据** | 若干 MB | **10 – 25 MB** | ≤ 40 MB | `duelverse_user.db` + `.dvr` 回放（按每局 20 KB 计算，留 100 局上限仅 **2 MB**！） |
| **BYOC 外挂卡包 + 缓存配额 (`user_packs/`)** | 无限制 | 按需导入（默认 0 MB） | **≤ 512 MB（硬配额拦截）** | `DiskQuotaGuard` 写入前实算 `user_packs + Replays + cache`，超 512 MB 或手机剩余空间 < 1 GB 时弹窗阻止并建议清理 |
| **整机总磁盘占盘合计** | 222 MB+（未封顶） | **装机+常用 ~120 – 160 MB** | **≤ 1,024 MB (1 GB)** | `安装(~160MB) + BYOC硬顶(512MB) + 系统缓存冗余 <= 750 MB`，**数学上保证永远不超过 1 GB** |

---

## 第三章：八大技术模块逐文件代码迁移蓝图

> 本章对应 [07-implementation-todolist.md](07-implementation-todolist.md) 中的 `T-M.1` ~ `T-M.11`，每一项均精确锚定当前仓库源码位置与改造方式。

### 3.1 原生库交叉编译与 16KB 页对齐 (`T-M.2`)
- **影响文件**：
  - `[保留不变]` [OcgNative.cs](../engine/Duelverse.EngineAdapter/OcgNative.cs)（`L112`: `LibName = "ocgcore"`）、[SqliteRepository.cs](../engine/Duelverse.Core/SqliteRepository.cs)（`L79`: `Library = "sqlite3"`）、[DeckRepository.cs](../engine/Duelverse.Core/DeckRepository.cs)（`L238`: `Library = "sqlite3"`）。
  - `[新增]` `tools/build_ocgcore_android.sh`、`tools/build_sqlite_android.sh`、`Assets/Plugins/Android/arm64-v8a/libocgcore.so` & `libsqlite3.so`。
- **实现细节**：
  1. 从 Unity 6000.3.30f1 自带 NDK（`PlaybackEngines/AndroidPlayer/NDK`）调用 `aarch64-linux-android26-clang` / `clang++`。
  2. 编译参数必须含 `-O2 -fPIC -fvisibility=hidden`、`c++_static`（通过 `-static-libstdc++` 静态编入，避免依赖设备侧动态标准库），链接强制加入 **`-Wl,-z,max-page-size=16384 -Wl,--gc-sections`** 并执行 `llvm-strip --strip-unneeded`。
  3. SQLite 源码来自 Public Domain `sqlite-amalgamation-3540100`，编成 `libsqlite3.so`，规避 Android 7.0+ 私有库限制。
  4. Unity `.meta` 中将 `Assets/Plugins/Android/arm64-v8a/*.so` 严格设为仅限 `Android + ARM64` 启用；保留 `Assets/Plugins/macOS/libocgcore.dylib` 仅供 Editor/Host 测试。

### 3.2 WindBot 进程内化重构 (`T-M.3`)
- **影响文件**：
  - `[抽取复用]` [WindBotSession.cs](../engine/Duelverse.WindBotWorker/WindBotSession.cs)（302 行）、`engine/windbot-ignite/ExecutorBase/Game/**/*.cs`、`YGOSharp.OCGWrapper.Enums/**/*.cs`。
  - `[保留桌面]` [WindBotAdapter.cs](../engine/Duelverse.EngineAdapter/WindBotAdapter.cs)（`L35-56` `Process.Start`，桌面测试仍可用，Android 编译条件剔除或降级）。
  - `[新增]` `engine/Duelverse.WindBotCore/Duelverse.WindBotCore.csproj` & `.asmdef`、`engine/Duelverse.EngineAdapter/InProcessWindBotAdapter.cs`。
  - `[修改]` [DuelSessionManager.Remote.cs](../client/UnityProject/Assets/Game/App/DuelSessionManager.Remote.cs)（`L19-57` `CreateBot`）、[DuelversePlayerBuilder.cs](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs)（`L152-162` Android 分支跳过拷贝 `tools/windbot`）。
- **设计方案**：
  - `InProcessWindBotAdapter` 直接持有 `WindBotSession` 实例，构造时从沙盒路径打开 `cards.cdb`（通过 `libsqlite3.so` 只读加载 ~24 张卡元数据到内存）；
  - `Decide(DuelPrompt prompt, AuthoritativeDuelState state)` 直接在内存转换 DTO → `WireRequest`（或直接重载内存版 `Decide(DuelPrompt, AuthoritativeDuelState)`），彻底绕过 Base64 序列化、管道 I/O 与子进程启动；
  - `DuelSessionManager.Update()` 原为同步调用 `bot.Decide`；若检测到 WindBot 单帧偶发耗时 > 12ms，可配合独立任务/异步队列调度以保护 30 FPS 主线程平滑（需加只读状态快照锁，确保 `localOcgCoreAdapter` 仅在主线程调用）。

### 3.3 `StreamingAssets` 热解压、SAF BYOC 与存储配额 (`T-M.4`)
- **影响文件**：
  - `[修改]` [ContentCatalogService.cs](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs)（`L20-29` `FindContentRoot`、`L58-98` `EnsureUserDatabase` 仅对桌面保留 `libc` `chmod`）、[DuelSessionManager.cs](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs)（`L96` `Start` 改为等待解压协程就绪后再 `ShowLobbyHome`）。
  - `[新增]` `Assets/Game/App/AndroidContentUnpacker.cs`、`engine/Duelverse.Core/DiskQuotaGuard.cs`。
- **关键机制**：
  1. 构建阶段把内置内容打成 `StreamingAssets/Duelverse/content-bundle.zip` 与 `content-manifest.json`（含版本号与 SHA256）。
  2. App 启动展示轻量化「资源校验中…」提示（通常 < 150ms），若 `persistentDataPath/builtin_content/content-manifest.json` 校验一致直接跳过；首次启动通过 `UnityWebRequest.Get` 读取 `content-bundle.zip` 到内存并 `ZipArchive` 原子写入临时目录后重命名为 `builtin_content/`。
  3. `FindContentRoot()` 在 `#if UNITY_ANDROID && !UNITY_EDITOR` 下直接返回 `Path.Combine(Application.persistentDataPath, "builtin_content")`。
  4. **BYOC 与空间保护 (`DiskQuotaGuard`)**：玩家在“导入外挂卡包”点击呼出 Android SAF 文件选择器选定 `.zip` 卡包或目录时，先检查解压后总占用满足 `user_packs + Replays + cache <= 512 MB` 且 `AvailableStorage >= 1 GB`（`StatFs` / `AndroidJavaObject`），防止用户误导入巨大外部卡图包拖垮整机 1 GB 红线。

### 3.4 统一触控抽象、`SafeAreaFitter` 与 9 处键鼠改造 (`T-M.5`)

**全仓触控适配总表（已逐行核验，不漏任何一处）**：

| # | 文件路径与精确行号 | 原桌面实现痛点 | 移动端全触控改造实现 |
| :-: | :--- | :--- | :--- |
| 1 | `PresentationControlOverlay.cs:26-35` | **`Keyboard.current == null` 直接 `return`** 导致手机端速度状态字不刷新 + `"跳过 Space"` | 移除 `Keyboard.current == null` 早退；速度文本更新解耦于键盘检测，文案改为 `"跳过 ⏭"`，按钮高度扩至 64px 并置安全区右上 |
| 2 | `AttackArrowController.cs:75-83` | 仅读取 `Mouse.current.leftButton` 与 `position` | 统一调用 `MobilePointerInput.TryGetPrimaryPress/Move/Release`（`Touchscreen` 优先，Editor 兼容 `Mouse`）；差值提示文本世界坐标抬高避开手指遮挡 |
| 3 | `DuelSelectionController.cs:73-75` | 仅在 `Mouse.current.leftButton.wasPressedThisFrame` 发射线 | 替换为 `MobilePointerInput.TryGetTapScreenPos`，命中青色 `ZoneChoice` 格位完成选格；面板列表支持纵向惯性滑动 |
| 4 | `DuelHud.cs:70-82` | `LateUpdate` 每帧检查 `Mouse.current` 并做 `Physics.RaycastNonAlloc` | **彻底关闭每帧射线轮询（降 CPU）**！改为监听单指 Tap 命中场上卡牌 / 手牌长按 `0.35s` 时主动触发一次详情读取，面板右侧增加 `[×]` 关闭钮 |
| 5 | `HandFanCard.cs:18-20` & `HandFanController.cs` | 依赖 `OnPointerEnter/Exit` 上浮，只认 `InputButton.Left` | 取消悬停依赖：触控轻点即上浮 + 弹上方操作气泡（二次点空白收起）；实现 `IPointerDownHandler`/`IPointerUpHandler` 计时 0.35s 触发 `hud.HoverHand` 看详图 |
| 6 | `ChainResponseOverlay.cs:78` | 依赖 `Mouse.current.rightButton.wasPressedThisFrame` 取消 | 保留显式大按钮 `[不发动 / 跳过]`；监听 Android 返回键（Input System 映射 `Keyboard.escapeKey` / Android Back）执行 `Cancel()` |
| 7 | `DeckBuilderUi.cs:292-301` | `DeckDecrementOnRightClick` 仅响应右键删卡；按钮区偏小 | 点击候选卡池 `+` 加 1；点击卡组行内卡牌弹出浮条 **`[-1 移出]` `[查看]` `[+1 复制]`**（保留原有 `DeckCardDragSource` 触控拖拽） |
| 8 | `MonsterGalleryInput.cs:13-21` | `OnDrag` + `OnScroll`（仅鼠标滚轮缩近拉远） | 保留单指 `IDragHandler` 旋转；`Update()` 检测双指 `Touchscreen` 距离变化 `PinchDelta` 控制缩放，并加页面右下 `[+]` / `[-]` 按钮 |
| 9 | `ReplaySessionController.cs:225-244` | `FreeCameraController` 强依赖 `Mouse.current.rightButton` + `scroll` + `WASD` + `ESC` | 自由视角开启后：单指拖动改变 `yaw/pitch`，**双指捏合改变 `distance`**，双指同向滑动平移 `pivot`，底部提供 **`[复位默认机位]`** 触控钮 |

- **全屏安全区 (`SafeAreaFitter`)**：编写 40 行轻量脚本自动读取 `Screen.safeArea` 转为锚点 `anchorMin / anchorMax`，挂载到全部 UI Canvas 根节点（`SessionFlowUi`, `DuelHud`, `HandFanController`, `DuelActionPanel`, `DuelSelectionController`, `ChainResponseOverlay`, `DeckBuilderUi`, `MonsterGalleryUi`, `ReplayTheatreUi`, `ReplaySessionController`, `PresentationControlOverlay`），并在 `ProjectSettings.asset` 锁定横屏（`defaultInterfaceOrientation: AutoRotation`, `allowedAutorotateToPortrait: 0`, `allowedAutorotateToLandscapeLeft/Right: 1`）。

### 3.5 渲染管线、Half-Toon、池化 VFX 与单声道音频 (`T-M.6`, `T-M.7`)
1. **URP `Mobile_RPAsset.asset` & `Mobile_Renderer.asset`**：
   - `m_SupportsHDR: 0`、`m_MSAA: 1`、`m_RenderScale: 0.8`、`m_MainLightShadowmapResolution: 512`、`m_ShadowDistance: 24`、`m_SoftShadowsSupported: 0`、`m_AdditionalLightsRenderingMode: 0`、`m_StoreActionsOptimization: 1 (Discard)`；
   - `QualitySettings.asset` 的 `Mobile` 档位设 `skinWeights: 2`（双骨骼权重，省一半蒙皮 ALU）、`lodBias: 1`、`antiAliasing: 0`。
2. **`Duelverse_ToonLit.shader` 轻量化**：
   - 片元函数内向量、颜色、法线与溶解计算统一由 `float` 迁移为 **`half` / `half3` / `half4`**（保留核心 `_Dissolve > 0.001` 门控与发光边算法不变）；
   - 通过 `Editor/MobileShaderStripper.cs`（实现 `IPreprocessShaders`）剔除不使用的雾效变体、ProbeVolume 变体、AdditionalLightShadows 与 Deferred 变体。
3. **对象池化 Shuriken (`DuelVfx.cs` & `VfxPool`)**：
   - 现状 `DuelVfx.cs:11-29` 同时跑 `DuelVfxFallback` + `VisualEffect` 且 `VfxTrackExecutor` 每次 `Instantiate/Destroy`；
   - 迁移方案：在 `#if UNITY_ANDROID || DUELVERSE_MOBILE_VFX` 路径彻底跳过 `Resources.Load<VisualEffectAsset>`（且打包脚本不把 `VFX Graph` `.vfx` 资产打入 Android 构建），只实例化或从 `VfxPool` 租借预先预热的 Shuriken 特效（**粒子上限 ≤ 600**），结束调用 `StopEffect(true)` 归还对象池！
4. **离屏 RenderTexture 与 22kHz 单声道缓存音效**：
   - `LobbyMonsterPreview.cs:45`：RT 尺寸由 `640×800×24bit` 调整为 `384×480×16bit`（`camera.enabled = false`，拖动滑屏或每 3 帧手动 `.Render()` 一次）；
   - `MonsterGalleryUi.Layout.cs:90`：RT 尺寸由 `1280×800×24bit` 调整为 `768×480×16bit`，关闭图鉴立刻 `Destroy` 与 `Release()`；
   - `PresentationTrackExecutors.cs:164-305`：`AudioTrackExecutor.Synthesize` 改写为生成单声道 `float[length]`（移除冗余 `right` 与声道交错数组 `data`），并维护 `Dictionary<string, AudioClip>` 全局缓存与 4 路 `AudioSource` 池，彻底消灭运行时重复合成的 CPU 与内存分配！

### 3.6 字体低内存策略 (`T-M.8`)
- `[修改]` [UiFontProvider.cs](../client/UnityProject/Assets/Game/Arena/UiFontProvider.cs)（`L12-38`）：
  - 当前 PC 构建无条件首选加载 `7.9 MB` 完整 `NotoSansSC-Regular.otf` 并随包常驻内存；
  - 移动端在 `#if UNITY_ANDROID && !UNITY_EDITOR` 下**反转优先级**：先调用 `Font.CreateDynamicFontFromOSFont(AndroidOsFallbackNames, 24)`（优先命中 `"Noto Sans CJK SC"`, `"Source Han Sans SC"`, `"MiSans"`, `"HarmonyOS Sans SC"`, `"Droid Sans Fallback"`，直接零盘占、零字库资产内存加载系统字体页面！）；
  - 仅在极端无 CJK 系统字体的海外机型才按需异步加载可选 **1.4 MB 子集版** `NotoSansSC-Subset.otf`（包含游戏全部内置文本 + GB2312 一级汉字 ~3,800 字，保留 `NotoSansSC-OFL.txt` 版权许可）。

### 3.7 功耗治理、物理停步与移动弱网 (`T-M.9`)
- `[新增]` `Assets/Game/App/MobilePowerGovernance.cs`（挂载于常驻 `DuelSessionManager`）：
  - 启动默认应用 `PlayerPrefs` 帧率模式：**`PowerSave (30 FPS)`**（`Application.targetFrameRate = 30; QualitySettings.vSyncCount = 0;`）或 **`Smooth (60 FPS)`**；
  - 执行 `Physics.simulationMode = SimulationMode.Script` 与 `Time.fixedDeltaTime = 0.05f`（仅当代码显式发射线前若刚改过 Transform 调用 `Physics.SyncTransforms()`，零常驻物理 CPU 步进！）；
  - 暴露 `EnterStaticUiMode()` / `EnterActivePresentationMode()` 切换 `UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 2`（静态界面每 2 个 VSync 渲染 1 帧即 15 FPS）与 `1`（全 30 FPS 播放必杀或拖箭头）；
  - `OnApplicationPause(bool paused)`：切后台立刻 `AudioListener.pause = true`、`Time.timeScale = 0`（单机）或跳过当前 연출（联机）、释放非必要缓存；切回前台恢复帧率并在联机模式下触发 `RemoteWebSocketAdapter.ReconnectImmediately()`；
  - `Application.lowMemory` 回调：立刻释放闲置音频与非当前池化特效并调用 `Resources.UnloadUnusedAssets()`，守护 PSS 不破 512 MB。

### 3.8 模块裁剪、IL2CPP 保活、构建脚本与 iOS 预留 (`T-M.10`, `T-M.11`)
1. **`Packages/manifest.json` 裁剪**：移除未使用的 `com.unity.ai.navigation`、`com.unity.visualscripting`、`com.unity.collab-proxy`、以及内置模块 `terrain`、`terrainphysics`、`vehicles`、`vr`、`xr`、`video`、`wind`、`cloth`、`tilemap`、`physics2d`、`vectorgraphics`、`webgl`，可减少 ~8–12 MB `libil2cpp.so` / `libunity.so` 体积与引擎初始化内存。
2. **`link.xml` 与 `AndroidManifest.xml`**：保留 Addressables、`DataContract` DTO 与 `OcgNative` 托管结构；`AndroidManifest.xml` 声明 `android:screenOrientation="sensorLandscape"`、`uses-feature vulkan`（required=false 允许回退 GLES3）、`INTERNET` / `ACCESS_NETWORK_STATE`、禁止不必要的敏感权限（无需相机/定位/电话权限！）。
3. **`DuelversePlayerBuilder.Android.cs`**：新增 `BuildAndroid` 入口（同时支持生成测试 `.apk` 与上架 `.aab`），校验工作区干净、调用 `BuildContentBundleZip()`、确保排除 `PoC/` 和 `tools/windbot`、打包时按 Android ASTC 切目标构建 Addressables，并校验 APK 内 `lib/arm64-v8a/libocgcore.so` 与 `libsqlite3.so` 存在且符合 16KB 页对齐。
4. **未来 iOS 扩展预留口**：由于全部逻辑均为纯 C#、图形走 URP + Shuriken、P/Invoke 已采用 `[AOT.MonoPInvokeCallback]`，未来迁移 iOS 只需补充静态编译的 `libocgcore.a` / `libsqlite3.a`（`[DllImport("__Internal")]`）与 Xcode Sign 流程，工作量 < 3 人天。

---

## 第四章：四里程碑实施路线图与风险回滚开关

```mermaid
flowchart TD
    M0["基线锁定: 9ebf6bc (139项.NET与全套PC底座就绪)"] --> M1
    M1["Milestone M1: 原生库与核心剥离 (~1.5天)\nT-M.1环境 + T-M.2 .so(16KB对齐) + T-M.3 WindBotCore + T-M.4 APK热解压/配额"] --> M2
    M2["Milestone M2: 全触控与UI安全区 (~1.5天)\nT-M.5 SafeAreaFitter + MobilePointerInput + 9处键鼠全改造 + 锁横屏"] --> M3
    M3["Milestone M3: 极限低占用调优 (~1.5天)\nT-M.6 URP SDR/裁剪 + T-M.7 池化VFX/22kHz音频/RT + T-M.8 OS字体 + T-M.9 30FPS省电 + T-M.10 低面ASTC"] --> M4
    M4["Milestone M4: Android出包与52项真机放行 (~1.0天)\nT-M.11 APK构建 + T-M.12 verify_android_adb.sh (PSS<=512MB/CPU<=20%/Disk<=1GB)"]
```

### 4.1 关键风险与一键回滚编译开关（保证平滑渐进交付）

| 风险点 | 安全兜底与回滚开关 |
| :--- | :--- |
| **个别低端/旧安卓机 Vulkan 驱动花屏或黑屏** | 在 `PlayerSettings` 按顺序配置 **`Vulkan` → `OpenGLES3`** 双 API；同时提供设置内「渲染兼容模式」或 `adb` 启动参数强制回退 OpenGL ES 3.2 |
| **极端海外精简系统 ROM 缺内置中文字体** | `UiFontProvider` 自动捕获系统字体无 CJK 字形后立即回退到随包 1.4MB SIL OFL 子集，保证永不出现 `□` |
| **WindBot 复杂局面耗时超 1 帧预算 (33ms)** | `DuelSessionManager` 在移动端的 `InProcessWindBotAdapter` 调度支持切换回轻量 `HeuristicDuelBot` 作为安全模式开关，也可拆分为异步微任务不卡 UI 动画 |
| **桌面研发迭代速度退化** | M1 Pro 宿主继续保留 `.dylib` + `dotnet test`（2 秒回归）与 Editor `PlayMode`；上述移动平台特性优先利用 `#if UNITY_ANDROID && !UNITY_EDITOR` 或运行时平台探测，确保不影响日常高速迭代 |
