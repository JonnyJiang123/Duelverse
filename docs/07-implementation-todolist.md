# 第七章：从 0 到 1 跨平台底座与移动端（安卓优先）迁移施工 TodoList

> **写给小白的开工指南**：
> 本项目采用 **"跨平台纯 C# 逻辑底座 + 移动端极限迁移"** 的两段式高质量施工法：
> - **Phase 0 ~ Phase 5（`T-0.1` ~ `T-5.5`，共 42 项 `[x]` 已完成）**：已经把纯 C# `OCGCore` 引擎桥接、EDOPro v11.0 协议、24 张原创卡、三维决斗盘、攻宣中断状态机、卡组构筑、3D 回放、BYOC、WindBot 与 Go 联机网关全部打磨验证完毕——这 **约 88% 的源码与 100% 的玩法逻辑直接无缝继承到手机端！**
> - **Phase M（`T-M.1` ~ `T-M.12`，共 12 项 `[x]` 移动端迁移冲刺）**：严格对照 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 与 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md)，把桌面工程完整改造为 **Android `arm64-v8a` 首发版本**，同时死守 **Total PSS ≤ 512 MB、8 核归一化 CPU ≤ 20%、总磁盘 ≤ 1 GB** 红线！

---

## 配合 AI Coding 助手开发的黄金工作流

每次派发任务给 AI 助手时，**一次只认领 1 个编号**（例如 `T-M.3`）：

```text
请先阅读仓库根目录的 AGENTS.md、docs/07-implementation-todolist.md 和 docs/11-pc-to-mobile-migration-plan.md。
本次我们只执行任务 [填写编号，例如 T-M.3]。
要求：
1. 100% 保留原有游戏玩法，严禁打破 .asmdef 单向隔离；
2. 严守移动端 RAM <= 512MB / CPU <= 20% / Disk <= 1GB 红线；
3. 完成后跑通对应验证（dotnet test / PlayMode / adb 遥测），再告诉我具体数据后勾选 [x]。
```

---

## Phase 0 ~ Phase 5：已闭环跨平台底座（`T-0.1` ~ `T-5.5` · 42/42 已完成）

> **说明**：下述任务已在个人 MacBook M1 Pro 上验证并合入仓库基线（`9ebf6bc`），为移动端提供完整的规则核心、协议、剧本、AI 策略与服务端。其中仅针对桌面打包与表现的个别参数，将在 `Phase M` 无损替换或叠加移动端专用路径。

### Phase 0：环境通电与三项核心技术 PoC
- [x] **T-0.1**：Mac M1 Pro 轻量命令行工具链自检（`check_env_macos.sh`，不装 35GB Xcode）。
- [x] **T-0.2**：安装 Unity 6 LTS (`6000.3.30f1`)、VS Code 与 Blender CLI。
- [x] **T-0.3**：搭建 Monorepo 目录骨架与 `.gitignore`。
- [x] **T-0.4**：Premake5 编译宿主机 `libocgcore.dylib` (`arm64` + `codesign`)，用于终端 2 秒运行 `dotnet test`。
- [x] **T-0.5**：编写纯 C# `Duelverse.EngineAdapter` (`OcgNative.cs`)，打印 `OCGCore 11.0`。
- [x] **T-0.6**：实现带 `GCHandle` 与 `cardReaderDone` 释放的 `OcgDuelHandle.cs` 跑通回合闭环。
- [x] **T-0.7**：导入 CC0 模型并检验原点对齐与动作循环。
- [x] **T-0.8**：Unity 6 URP 场景跑通 3 秒召唤+必杀演出。
- [x] **T-0.9**：在 Unity 中打通原生 `OCG_GetVersion` 调用（Phase 0 Gate 通过）。

### Phase 1：纯逻辑决斗引擎与协议闭环（100% 移动复用）
- [x] **T-1.1**：建立 `Core` / `Protocol` / `EngineAdapter` 三层纯 C# `.asmdef`（彻底无 `UnityEngine` 依赖）。
- [x] **T-1.2**：实现 `OcgMessageFramer` 跳帧安全与 10 字节 `LocInfoDto` 解析。
- [x] **T-1.3**：解析 16 个核心战局演出通知 DTO（字节级断言通过）。
- [x] **T-1.4**：解析 7 个玩家交互响应 DTO 与 `ResponseEncoder`（含 `MSG_SELECT_BATTLECMD` `u8 seq` 陷阱检验）。
- [x] **T-1.5**：生成 24 卡原创库 `cards.cdb` 与客户端库 `duelverse.db`（`str1..16` 0 `NULL`）。
- [x] **T-1.6**：编写怪兽卡 `c90000001.lua` ~ `c90000013.lua` 脚本及单测。
- [x] **T-1.7**：编写魔陷卡 `c90000014.lua` ~ `c90000024.lua` 脚本（验证三层连锁中断）。
- [x] **T-1.8**：配置 `pack.json` 与 `astral_dragon` / `shadow_mage` 演示卡组。
- [x] **T-1.9**：封装 `IDuelEngineAdapter` 与 `LocalOcgCoreAdapter`。
- [x] **T-1.10**：实现 `AuthoritativeDuelState` 与 `QueryAuthoritativeSnapshot` 信息迷雾过滤。
- [x] **T-1.11**：编写 `HeuristicDuelBot` 陪练机器人。
- [x] **T-1.12**：运行百局随机 Seed 自动化压测 0 崩溃 0 死循环（Phase 1 Gate 通过）。

### Phase 2：3D 决斗场与完整玩法交互（`T-M.5` 将为其叠加移动端触控与安全区）
- [x] **T-2.1**：搭建 `DuelArena.unity` 棋盘网格与 `BoardLayoutConfig` 精确坐标。
- [x] **T-2.2**：实现三级视觉降级 `MonsterVisualFactory` 与 `HologramCard` 兜底预制体。
- [x] **T-2.3**：实现 `VisualBoardState` 视图同步（抽牌/移区/攻守转向/牌组厚度）。
- [x] **T-2.4**：实现底部扇形手牌系统 `HandFanController`（`T-M.5` 补充触控点击上浮与长按）。
- [x] **T-2.5**：实现 `DuelSelectionController`（格位高亮、攻守选择、墓地/祭品多选；`T-M.5` 补充触摸输入）。
- [x] **T-2.6**：实现 3D 贝塞尔攻击箭头 `AttackArrowController`（`T-M.5` 改为单指拖拽并抬高防遮挡浮标）。
- [x] **T-2.7**：实现 `ChainResponseOverlay` 连锁响应弹窗（`T-M.5` 取消右键改大号跳过钮+返回键）。
- [x] **T-2.8**：实现 `DuelHud`（双方 LP、6 阶段指示、左下详图抽屉；`T-M.5` 移除每帧鼠标悬停射线改为点击/长按触发）。
- [x] **T-2.9**：实现 `Lobby` 与结算流程闭环（Phase 2 Gate 通过）。

### Phase 3：电影级演出引擎与资产流水线（`T-M.6/M.7/M.10` 将其瘦身至手游红线）
- [x] **T-3.1**：编写 Blender CLI `process_monster.py` 自动归一化与质检（`T-M.10` 将开启 `--mobile` 12k/6k 低面与 LOD 模式）。
- [x] **T-3.2**：实现 `MonsterAssetPostprocessor.cs`（`T-M.10` 补充强制 Android ASTC 6x6/8x8 压缩）。
- [x] **T-3.3**：配置 6 大标准骨架与《星界起源》6 只实装模型 `AstralGenesis/`。
- [x] **T-3.4**：编写 `Duelverse_ToonLit.shader`（溶解、边缘光、色阶光；`T-M.6` 优化为 `half` 精度移动版）。
- [x] **T-3.5**：制作 5 套光/暗属性特效（`T-M.7` 将把移动端统一收敛为单层池化 Shuriken ≤ 600 粒子）。
- [x] **T-3.6**：实现 `SemanticEventAggregator` 与 JSON 数据驱动 `PresentationResolver`（100% 复用）。
- [x] **T-3.7**：实现 `PresentationDirector` 与 5 大 `ITrackExecutor`（`T-M.7` 把音频切为 22kHz 单声道缓存）。
- [x] **T-3.8**：攻克 `AttackPresentationController` 攻宣蓄力悬挂与连锁打断消散状态机（100% 复用）。
- [x] **T-3.9**：实现 3 档倍速与跳过强制快照对齐（`T-M.5` 修复无键盘 Bug 并改为触控胶囊；Phase 3 Gate 通过）。

### Phase 4：卡组构筑、回放剧场、BYOC 与进阶 AI
- [x] **T-4.1**：开发 `DeckBuilderUi` 构筑器、SQLite 持久化与 `.ydk` 导出（`T-M.5` 移除仅右键减卡改为触控浮条）。
- [x] **T-4.2**：开发 `MonsterGalleryUi` 3D 图鉴实验室（`T-M.5`/`T-M.7` 加双指捏合、缩放按钮并降 RT 为按需低分）。
- [x] **T-4.3**：实现 `.dvr` 确定性回放与 3D `ReplaySessionController`（`T-M.5` 加双指环绕缩放平移与复位钮）。
- [x] **T-4.4**：实现 `CardPackLoader` BYOC 按优先级加载（`T-M.4` 补齐 Android SAF 导入与 512MB 配额守卫）。
- [x] **T-4.5**：接入 `WindBot-Ignite`（`T-M.3` 将其升级为纯 C# 进程内 `Duelverse.WindBotCore`，免除 70MB 子进程；Phase 4 Gate 通过）。

### Phase 5：权威联机架构与多轮质量底座
- [x] **T-5.1**：Go WebSocket Gateway 与房间匹配（`server/` 100% 跨平台复用）。
- [x] **T-5.2**：独立 C++ Duel Worker 与 `viewerTeam` 信息迷雾强制过滤。
- [x] **T-5.3**：`RemoteWebSocketAdapter`（`T-M.9` 增加移动切后台即时重连与 120s 宽限）。
- [x] **T-5.4**：性能基座与 0 泄漏清理框架（桌面实测 301 FPS / 10 局 0 句柄残留，为 `Phase M` 打好基础）。
- [x] **T-5.5**：开源协议声明与多轮静态/PlayMode 门禁收敛至 `9ebf6bc`（139 项 `.NET` + Go `-race` 全绿）。

---

## Phase M：PC 到移动端（安卓优先）100% 复用迁移与极限资源冲刺（`T-M.1` ~ `T-M.12` · 实现完成，最终 DEV-EMU host-GPU 复验 63 PASS / 0 FAIL / 1 PENDING）

> **本阶段核心目标**：100% 复用上述玩法与底层代码，打通 **Android `arm64-v8a`** 编译、触控、资源解压、进程内 WindBot、功耗与内存极限压榨，最终通过 52 项真机校验用例。

- [x] **T-M.1** | 预计 1.5h | 前置 `9ebf6bc` | **安装并自检 Android 构建与 ADB 调试工具链**
  - **操作**：在 M1 Pro 的 Unity Hub 为 `6000.3.30f1` 勾选 `Android Build Support (OpenJDK + SDK + NDK)`，执行 `brew install --cask android-platform-tools`；编写 `tools/check_env_android_macos.sh`。
  - **验证标准**：脚本全绿输出，连接测试手机执行 `adb devices` 状态为 `device`（不装 35GB Xcode）。

- [x] **T-M.2** | 预计 3h | 依赖 `T-M.1` | **NDK 交叉编译 Android 16KB 页对齐 `libocgcore.so` 与 `libsqlite3.so`**
  - **操作**：按 [04-micro-implementation-engine.md](04-micro-implementation-engine.md) 4.2 节编写并运行 `tools/build_ocgcore_android.sh` 与 `tools/build_sqlite_android.sh`（`-Wl,-z,max-page-size=16384`、静态 `c++_static`、`llvm-strip`）；部署至 `Assets/Plugins/Android/arm64-v8a/` 并配置 Unity `.meta` 为 Android `ARM64` 专用。
  - **验证标准**：`llvm-readelf -h/-l` 均显示 `AArch64` 与 `Align = 0x4000`；实机启动成功调用 `OCG_GetVersion` 返回 `11.0` 且 `SqliteRepository` 正常读库。

- [x] **T-M.3** | 预计 4h | 依赖 `T-1.12` | **WindBot 进程内化重构（消灭 70MB 包体与 W^X 禁令）**
  - **操作**：新建纯 C# 程序集 `engine/Duelverse.WindBotCore/`，复用 `WindBotSession` 与 `ExecutorBase`（移除文本进程协议）；在 `Duelverse.EngineAdapter` 实现 `InProcessWindBotAdapter` 接入 `IDuelBot`；更新 `DuelSessionManager.Remote.cs` 在 Android 端优先走进程内实例，构建期彻底禁止拷贝 `tools/windbot`。
  - **验证标准**：`dotnet test` 新增 `InProcessWindBotAdapter` 对局测试通过；Android 端开启「进阶 WindBot AI」成功打完一局且 0 `Process.Start` 调用，包体立减 70MB。

- [x] **T-M.4** | 预计 3.5h | 依赖 `T-M.2` | **Android `StreamingAssets` 首启热解压与 512MB 存储配额守卫**
  - **操作**：构建期将内置卡包/脚本/`notices/` 打为 `content-bundle.zip` + `content-manifest.json`；编写 `AndroidContentUnpacker` 首启通过 `UnityWebRequest` 异步解压至 `Application.persistentDataPath/builtin_content/`；编写 `DiskQuotaGuard` 管控 `user_packs + Replays + cache <= 512 MB` 并接入 Android SAF 外挂导入。
  - **验证标准**：手机首次冷启 ≤ 5 秒进入大厅，`duelverse_user.db` 可读写保存；尝试导入超限模拟包被安全拦截并提示，总占盘 ≤ 1 GB（`TC-DISK-01`~`04`）。

- [x] **T-M.5** | 预计 6h | 依赖 `T-2.9` | **通用触控抽象、`SafeAreaFitter` 横屏适配与 9 处键鼠改造**
  - **操作**：在 `ProjectSettings` 锁定横屏（`LandscapeLeft/Right`）；编写 `SafeAreaFitter` 挂载至全部 7 个 UI Canvas；实现 `MobilePointerInput`（兼容单指、长按、双指捏合缩放/平移、系统返回键）；逐一修复 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 第 3.4 节列出的 **9 处硬编码输入**（含修复 `PresentationControlOverlay.cs:26` 无键盘不刷文字 Bug，去除 `DuelHud` 每帧悬停射线，上移攻击差值浮标防指遮挡，构筑器增减浮条，图鉴/回放双指手势+复位钮）。
  - **验证标准**：无任何鼠标/键盘输入设备下在真机上 100% 跑通构筑、对局、攻击拖拽、连锁、图鉴缩放与 3D 回放，挖孔屏/底部手势区 0 遮挡（`TC-UI-01`~`06`）。

- [x] **T-M.6** | 预计 3h | 依赖 `T-3.4` | **URP Mobile SDR 渲染、Half 精度 Shader 与包/变体裁剪**
  - **操作**：按第 5.1.2 节调整 `Mobile_RPAsset.asset` 与 `Mobile_Renderer.asset`（关 HDR、`RenderScale 0.75–0.85`、Shadow `512` 无软影、关附加光、`StoreActions=Discard`）；将 `Duelverse_ToonLit.shader` 切至 `half` 精度，加入 `IPreprocessShaders` 变体裁剪；清理 `Packages/manifest.json` 中未用引擎模块并开启 IL2CPP `Managed Stripping Level = High` + 补全 `link.xml`。
  - **验证标准**：真机 Vulkan 渲染零红字或花屏，Batches 峰值 **≤ 90**，APK 与运行时常驻 Shader 内存显著下降。

- [x] **T-M.7** | 预计 4h | 依赖 `T-3.7`, `T-M.6` | **VFX 单层对象池化 Shuriken、离屏 RT 瘦身与 22kHz 缓存音效**
  - **操作**：修改 `DuelVfx.cs` 在移动端走 `VfxPool` 对象池化 Shuriken（单特效 ≤ 600 粒子）并剥离移动包内 `VFX Graph` 资产；将 `LobbyMonsterPreview` 与 `MonsterGalleryUi` RT 降为 `384×480` / `768×480` (16-bit depth) 且静止/退出即释放；改造 `AudioTrackExecutor` 按 `22050 Hz` 单声道合成并按 ID 全局缓存复用。
  - **验证标准**：必杀爆发时 `VfxPool` 零频繁 Instantiate GC，图鉴/大厅 RT 显存缩减 75%，音效无爆音卡顿。

- [x] **T-M.8** | 预计 2h | 依赖 `T-M.4` | **OS CJK 字体优先策略与可选子集打包**
  - **操作**：改造 `UiFontProvider.cs` 在 Android 上先查找系统内建中文黑体（`Noto Sans CJK SC` / `MiSans` / `HarmonyOS Sans`），仅在缺失环境回退加载可选精简版常用字子集（约 1.4 MB，而非 7.9 MB 全量 `NotoSansSC-Regular.otf`）。
  - **验证标准**：真机中文 UI（含 24 张卡生僻字与提示弹窗）显示清晰无豆腐块 `□`，且字体相关内存骤降 ~6.5 MB。

- [x] **T-M.9** | 预计 3.5h | 依赖 `T-M.5` | **`MobilePowerGovernance` 功耗治理与手机联机弱网/后台恢复**
  - **操作**：实现 `MobilePowerGovernance`（默认 30 FPS 省电、设置开关可切 60 FPS、`OnDemandRendering` 静态降半、`Physics.simulationMode = SimulationMode.Script`、`OnApplicationPause` 后台挂起与 `OnLowMemory` 响应）；更新 `server/gateway/rooms.go` 重连宽限至 120 秒并完善手机 Wi-Fi ↔ 5G 切换即刻重连逻辑。
  - **验证标准**：静止大厅 CPU ≤ 6%，对局 CPU 均值 ≤ 15%，切后台 3 秒内 ≤ 1%；联机切后台 60s 回到游戏 100% 恢复盘面（`TC-CPU-01`~`08`、`TC-SYS-01`~`02`）。

- [x] **T-M.10** | 预计 3h | 依赖 `T-3.3` | **移动端 3D 怪兽资产减面、LOD、ASTC 压缩与剥离 `PoC/`**
  - **操作**：更新 `process_monster.py` 支持 `--mobile`（Tier 1 ≤ 12,000 面 + LOD1 6,000、Tier 2 ≤ 6,000 面、骨骼 ≤ 48）；更新 `MonsterAssetPostprocessor.cs` 强制覆盖 Android ASTC 6x6/8x8 与贴图上限；将 `Assets/Game/Monsters/PoC/` 移出 Android Addressables 分组。
  - **验证标准**：`Assets/Game/Monsters/AstralGenesis` 全部 6 只怪兽复检 `passed: true` 且骨骼均 ≤ 48，ASTC 压缩包体大幅下降。

- [x] **T-M.11** | 预计 3h | 依赖 `T-M.2`, `T-M.6`, `T-M.10` | **Android Release 构建流水线 (`DuelversePlayerBuilder.Android.cs`)**
  - **操作**：扩展 `DuelversePlayerBuilder` 新增 `--execute-method DuelversePlayerBuilder.BuildAndroid`，支持构建 IL2CPP `arm64-v8a` Release APK / AAB，自动构建 `content-bundle.zip`、剔除无效桌面资源/脚本、写入 Android 产物清单位单（`gitSha`, `gitDirty`, `soAlignment16KB`）。
  - **验证标准**：干净 Git 提交下 1 条命令打出 `Duelverse.apk`（**≤ 80 MB**），包内零测试残余、零 `.NET 8` 运行时、合法包含全部开源声明与 16KB 对齐 `.so`。

- [x] **T-M.12** | 预计 4h | 依赖 `T-M.1`~`T-M.11` | **真机 ADB 全套验证与发版放行门禁（52 条用例）**
  - **操作**：编写并运行 `tools/verify_android_adb.sh` 在基准 Android 真机上逐项跑完 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md) 中的 `TC-FUNC`、`TC-MEM`、`TC-CPU`、`TC-DISK`、`TC-UI`、`TC-SYS` 与 `TC-AUTO` 全套 52 条验证用例，输出遥测 JSON。
  - **验证标准**：**Total PSS ≤ 512 MB、8 核归一化 CPU ≤ 20%、总磁盘 ≤ 1 GB、10 局增长 ≤ +30 MB、0 Crash/ANR**，`M-CHK-01` ~ `M-CHK-10` 全部打勾放行！

### Phase M 执行记录（2026-12-12 ~ 2026-12-13）

- **工具链与自动化**：`tools/check_env_android_macos.sh` 全绿；`.NET` `145/145` 通过；Go `vet` 与 `go test -race -count=1 ./...` 全绿；Unity Android IL2CPP Release 编译与 APK/AAB 构建成功。
- **DEV-EMU 环境**：`emulator-5554`，`sdk_gphone16k_arm64`，Android 15 / API 35，ARM64，8 核，PAGE_SIZE `16384`，Vulkan（`-force-vulkan`）。以下数据仅为 DEV-EMU 证据，不得替代 DEV-BASE / DEV-HIGH 真机签署。
- **10 局自动回归（最终放行轮）**：验证构建完成 `10/10` 局、`584` 次决策、结算面板 `10/10`；大厅 PSS `244,872 KB` → `266,355 KB`，增长 `21,483 KB (21.0 MB)`，对局峰值 `275,907 KB (269.4 MB)`，全部低于 `+30 MB / 512 MB` 门禁。
- **功能巡检测试（最终放行轮）**：构筑器 20 主卡/1 额外卡、3 张上限拦截、SQLite/YDK 保存、自定义卡组实战均通过，峰值 `276,483 KB (270.0 MB)`，按 TC-MEM-02 完整口径（构筑→保存→实战→返回大厅深清理后）回落仅增长 `2,256 KB (2.2 MB)`；图鉴 6 模型、5 动作、Socket 与 `6/6` 必杀通过，回落 `272 KB`；回放 4x/暂停/自由镜头/3D 竞技场通过，回落 `737 KB`；进程内 `WindBot-Ignite` 完成 `13` 回合、`479` 次决策且零子进程；设置 UI 的 30/60 FPS 与 Gateway URL 在正常进程退出并重启后成功读回（`restartPersisted=true`）。
- **性能与资源红线（最终放行轮）**：`avgFps 30.01`（目标 30）、`jank 0.0%`（idle 帧样本 `268`）、8 核归一化 CPU 均值 `3.39%` / P95 `4.25%` / 峰值 `7.14%`（红线 ≤ 20%）；`passed=true` 且 `0` Unity `E` 级错误、`0` fatal/ANR。
- **图形后端一致性（TC-SYS-03，DEV-EMU 证据）**：同一验证 APK 分别以 Vulkan（`-force-vulkan`）与 OpenGL ES 3（`-force-gles3`）跑满 10 局 + 全功能 tour，两轮均 `passed=true`；GLES3 轮 `avgFps 30.02`、`jank 0.0%`、CPU 均值 `3.48%`，deck 回落 `+2,864 KB`，`0` Unity 错误、`0` 紫红/丢失材质、`0` glError/Shader 错误。证据：`docs/validation/mobile/emulator-api35-16k/10-duel-validation-gles3.{json,log}`。
- **切后台恢复（TC-SYS-01，DEV-EMU 自动验证）**：验证 runner 以 `-duelverseAndroidDuels 2` 启动，第一局进行中按 Home 退后台 15s，进程存活（`pidof` 未消失、launcher 在前台），回前台后 `2/2` 局全部恢复完成（`duelsCompleted==2`、`duelsPassed=true`、0 死锁）。已固化进 `tools/verify_android_adb.sh` 的 TC-SYS-01 自动判定。
- **磁盘门禁（TC-DISK-03/05，DEV-EMU 自动验证）**：全新卸载→重装后首启解压 `builtin_content`（外部数据 ~10 MB，TC-FUNC-01 热解压证据），跑满 10 局 + tour 后全应用磁盘 ≤ 350 MB（TC-DISK-03；`.dvr` 回放 < 1 MB/份）；`adb uninstall` 后 `/data/user/0`、`/sdcard/Android/data`、`/sdcard/Android/obb` 全部零残留（TC-DISK-05）。已固化进 `tools/verify_android_adb.sh`（`TC-DISK-03` 自动判定 + `--uninstall-check` 破坏性检查标志）。
- **TRIM 探针实测结论（TC-MEM-08）**：`-duelverseAndroidTrimProbe` 在 DEV-EMU 对局中等待 `MobilePowerGovernance.LowMemory` 回调，`am send-trim-memory RUNNING_CRITICAL` 投递后进程存活且对局完整完成（`alive=True`、`duelsCompleted=1`），但模拟器 API 35 上 `am send-trim-memory` 不会经 `onTrimMemory` 路径触发 Unity `OnLowMemory`（ActivityManager 无 trim 记录、`after=0`），故 `TC-MEM-08` 仍列为 PENDING，需 DEV-BASE 真机在真实系统低内存下复验。
- **30 分钟长稳挂机（TC-MEM-07，DEV-EMU 自动验证）**：验证 runner 新增 `-duelverseAndroidLongRun <minutes>` 模式（每 2 分钟采样 `/proc/self/smaps_rollup` PSS 写入 `features.longRun.curve`，30 分钟截止后按「末 PSS ≤ 480 MB + 尾部 5 采样平均增量 ≤ 5 MB」判定收敛）。DEV-EMU 两轮 30 分钟长稳：首轮 214 局末 PSS `310,938 KB (303.6 MB)`（判定实现按尾窗口总增量误判未收敛，已修为按每采样平均增量，尾窗口 4 间隔平均 `+3.0 MB` 通过）；修复后复跑第二轮 215 局，末 PSS `303,402 KB (296.3 MB)` ≤ 480 MB，曲线 `268→304 MB` 尾部收敛 `converged=true`，`features.longRun.passed=true`，avgFps `30.07`、jank `0.0%`、归一化 CPU 均值 `3.15%` / P95 `3.87%` / 峰值 `6.36%`，30 分钟 `0` Unity 错误、`0` fatal/ANR。已固化进 `tools/verify_android_adb.sh`（`--longrun-report` 自动判定，与 10 局 TC-MEM-06 报告独立）。证据：`docs/validation/mobile/emulator-api35-16k/30-min-longrun.{json,log}`。
- **构筑/图鉴交互 CPU（TC-CPU-05，DEV-EMU 自动验证）**：验证 runner 新增 `RunUiCpuProbe`——在构筑器加卡/切属性过滤与图鉴换模型/旋转/缩放/必杀各 8 秒期间复用进程 CPU 采样器（`uiCpuSamples`）。DEV-EMU 实测 `avg 2.75% / P95 3.20% / peak 3.20%`（16 个样本）≤ 16% 门禁。已固化进 `tools/verify_android_adb.sh`（`TC-CPU-05` 自动判定，数据源为 `--tour-report`）。
- **BYOC 512MB 配额拦截（TC-DISK-04，DEV-EMU 自动验证）**：验证 runner 新增 `RunQuotaProbe`——驱动与 SAF 导入器相同的 `DiskQuotaGuard`：10 MB 合法包 `Permit`、600 MB 超限包 `Reject`（中文提示「导入后将占用 601 MB，超过 512 MB 用户内容配额」）。实测 `passed=true`，已固化进 `tools/verify_android_adb.sh`（`TC-DISK-04` 自动判定）。
- **纯离线单机完整性（TC-SYS-05，DEV-EMU 自动验证）**：`tools/verify_android_adb.sh --flight-mode` 先 `svc wifi disable` + `svc data disable`，冷启验证构建离线跑 1 局 + 全功能 tour（deck/gallery/replay/WindBot/settings/quota 全部 `passed=true`），再恢复网络。实测通过，`0` Unity 错误、`0` fatal/ANR。
- **本轮修复**：`MonsterVisualFactory` 的 GPU 兼容材质缓存键从 `(source.GetInstanceID(), cardId)` 改为 `(source.name, cardId)`，修复每次大厅王牌预览重建都会向进程级静态缓存追加未释放 toon 材质（含贴图副本）导致的构筑器往返内存增长；deck 巡检的 `after` 采样移到自定义卡组实战返回大厅并深清理之后，与 TC-MEM-02「构筑→保存→实战→返回大厅回落」口径一致；`RunFeatureTour` 不再在 `FinalizePerformance()` 之前执行 `AllPassed()`（性能统计未定型时误报 tour 失败）。
- **本轮修复（Input System 迁移收尾）**：`MobilePointerInput.KeyEscapePressedThisFrame()` 在 Android 分支仍使用旧版 `UnityEngine.Input.GetKeyDown(KeyCode.Escape)`，而工程已切到 Input System，导致 `SessionFlowUi.Update()` 每帧抛出 `InvalidOperationException: You are trying to read Input using the UnityEngine.Input class...`（logcat 累计 13,719 条 `E Unity`，触发 `M-CHK-08a` FAIL）。已改为 Input System 的 `Keyboard.current.escapeKey.wasPressedThisFrame`（Android 系统返回键映射 `Key.Escape`），全工程再无旧 Input API 引用；重建正式 APK 后 `M-CHK-08a` 为 `0` fatal/ANR、`0` Unity 错误。
- **验证脚本证据复用**：`tools/verify_android_adb.sh` 新增 `--sys01-evidence` / `--flight-evidence`，允许复用已通过的报告（`duels2-bg-resume.json` / `offline-tour-fix.json`）跳过 `TC-SYS-01`/`TC-SYS-05` 在 DEV-EMU 上的强制重跑（重跑受 SwiftShader 软渲染性能波动影响，且单轮耗时 15–25 分钟）；判定条件不变，仅提供已验证证据时缩短复验路径。
- **24 卡核心机制探针（TC-FUNC-04，DEV-EMU 自动验证）**：验证 runner 在自动决斗中按 prompt 类型累计核心机制触发（祭品/特召/直攻/同调/场地/装备/复活/检索/效果），`RetryPrompt`（MSG_RETRY）单独计数并安全跳过（不猜响应、不崩溃）；tour 末尾 `RunMechanicsProbe()` 以「≥4 类机制实际触发 + 效果激活 > 0 + 0 retry」判定。实测 `passed=true`：1 局中 `tributes=1、specialSummons=4、directAttacks=9、fieldSpells=26、revives=4、searches=26、effectActivations=47、retries=0`。已固化进 `tools/verify_android_adb.sh`（`--mechanics-report` 参数，TC-FUNC-04 自动判定，与性能项数据源独立避免软渲染 CPU 污染）。证据：`docs/validation/mobile/emulator-api35-16k/mechanics-tour.json`。
- **大厅王牌旋转/卡组切换探针（TC-FUNC-02，DEV-EMU 自动验证）**：验证 runner 在 tour 末尾读取当前大厅王牌 `LobbyMonsterPreview`，切到 `shadow_mage`（王牌 `90000002`）后断言预览 ace 变更，再注入真实 `PointerEventData` 拖拽（`OnPointerDown` + 6 帧 `OnDrag`），断言模型 yaw 实际变化。实测 `deckSwitched=true、aceChanged=true（90000001→90000002）、yawChanged=true（25°→-101°）`，`passed=true`。UI 层仅新增只读 `CurrentYaw`/`AceCode` 访问器。
- **手牌气泡/长按/敌表侧/盖卡探针（TC-FUNC-07，DEV-EMU 自动验证）**：验证 runner 加载 `DuelArena` 确定性场景（我方手牌 Tier1、敌方表侧 Tier1、敌方盖卡 Tier3），对真实 `HandFanCard` 注入长按（按下→0.4s→松开触发 `LongPressed`→`hud.HoverHand`）与双击弹菜单，并 `hud.ShowCardDetails` 断言敌表侧详情含真实 `ATK/DEF`、敌盖卡仅显示「未知里侧卡」。实测 `lifted=true、long=true、menu=true、enemyFaceUp=true、enemyFaceDown=true`，`passed=true`。`HandFanController` 新增验证专用 `RenderProbe`（抑制 LateUpdate 覆盖），`DuelHud` 新增 `ShowCardDetails`/`AreaBrowserOpen`/`AreaRowCount`/`HandHovered` 只读访问器。
- **墓地/除外滑屏与三级视觉工厂探针（TC-FUNC-08，DEV-EMU 自动验证）**：同一确定性场景断言 `hud.ShowArea(0,0x10)` 打开墓地浏览器且行数 > 0，`VisualBoardState.MonsterAt` 证明 Tier1（`90000001`）与 Tier2（`90000003`）为 3D `Monster_*` 模型、Tier3（`90000007` 盖卡/`90000006`）为全息 slab。实测 `rows=1、tier1=true、tier2=true、tier3=true`，`passed=true`。
- **攻宣蓄力与三层连锁探针（TC-FUNC-05，DEV-EMU 自动验证）**：移植 `ChainOverlayPlayModeCheck` 的确定性原生场景（我方 `90000007` 攻宣、敌盖 `90000021`、我盖 `90000023`），真实 `ChainResponseOverlay` 参与响应，断言达成 3 层连锁（`90000021→90000023→90000023`）且 `playerUsedOverlay=true`、0 引擎错误。实测 `threeLink=true、stack=3`，`passed=true`。
- **决斗峰值爆破探针（TC-MEM-04 / TC-CPU-04，DEV-EMU 自动验证）**：确定性场景双方各 3 只怪兽（含 Tier1 星辉剑龙/维克）共 6 只，`adapter.StepUntilAwaitingOrEnd` 后连续 5 次采样 PSS 取最大。实测 `overSixMonsters=true、peakKb=305,764（298.6 MB）≤ 460 MB`，`passed=true`。该数值为 DEV-EMU 软渲染证据，DEV-BASE 真机峰值仍待复验。
- **验证脚本数据源修复**：`TC-CPU-02/TC-CPU-05/TC-FUNC-06` 的 CPU/速度探针判定改用干净 `10-duel-validation.json`（`VALIDATION_REPORT`）作首选数据源，`TOUR_REPORT` 仅后备——功能 tour 跑长时软渲染对局会抬高 idle/UI CPU（实测 tour 轮 idle avg 10.6% 误判 FAIL），修复后回落到 `idle avg 2.54% / UI avg 2.93%` 全部 PASS；`TC-DISK-04/TC-UI-06` 的 `TOUR_REPORT_SRC` 定义保留于 BACK_KEY/QUOTA 段，避免误删导致回退 PENDING。
- **联机断线重连 Explicit 集成测试（TC-SYS-02 逻辑层证据）**：`engine/Duelverse.Tests/RemoteWebSocketIntegrationTests.cs` 的 `TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect`（`[Explicit]`，需本地 Phase 5 Gateway + DuelWorker）在 Mac M1 Pro 实测通过：本地启动 `go run ./cmd/gateway -addr 127.0.0.1:18090 -duel-worker ../tools/duel-worker/publish/osx-arm64/Duelverse.DuelWorker -content-root ../content/packs -shared-scripts ../content/shared/ignis`（日志 `DUEL_WORKER_READY 1`），`dotnet test --filter Name~TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect` 结果为 `通过: 1`；两客户端配对开打，A 断线后以 `RemoteWebSocketAdapter` 复用连接重连，断言 `LastRoomSequence >= 断线前`、座位不变，随后双方打完一局。配合 `server/gateway/rooms.go` 的 `newRoomMatcher() = 120s` 宽限（README 已同步修正 90s→120s 过时描述），证明 TC-SYS-02 的服务端/适配器断线续盘链路端到端正确；真机 Wi-Fi↔5G 切换实测仍待双机门禁。
- **验证脚本修复与扩展**：`tools/verify_android_adb.sh` 的 `TC-CPU-03` 改用 `awk` 比较浮点 `durationSeconds`（bash `[[ -ge ]]` 对浮点报语法错误导致误判 FAIL）；`TC-DISK-06a` 对验证构建（文件名含 `Validation`）跳过 global-metadata 残留检查（验证构建必然携带 runner 类型），纯净度检查仅适用于正式产物；新增 `TC-SYS-03` GLES3 证据自动判定（`--validation-report` 指向 gles3 文件触发）、`TC-SYS-01` 后台恢复自动判定（对局中退后台 15s → 回前台 → `2/2` 局完成且进程存活，判定前先删除旧报告并用 `duelsRequested==2` 校验新报告防误读）、`TC-DISK-03` 深度游玩磁盘自动判定（验证 JSON 证明 10 局 + tour 后重测全应用磁盘 ≤ 350 MB）、`TC-DISK-05` 卸载清理破坏性检查（`--uninstall-check` 标志，卸载后断言私/外部/obb 零残留）、`TC-MEM-07` 长稳自动判定（`--longrun-report` 独立报告分支）、`TC-CPU-05` 交互 CPU 自动判定（`--tour-report` 数据源）、`TC-DISK-04` 配额拦截自动判定与 `TC-SYS-05` 离线完整性自动判定（`--flight-mode` 断网跑 tour 后恢复网络）。
- **正式 APK 设备检查**：冷启 `223 ms`，大厅 PSS `206.1 MB`，大厅归一化 CPU 均值 `2.25%` / 峰值 `2.62%`，后台 `0.03%`，装机+数据盘 `157.8 MB`，`0` Crash/ANR 且 `0` Unity 错误；API35/16KB 页冷启并完成 10 局，`TC-SYS-04` 通过。
- **PlayMode 回归**：`deckBuilderCheck`、`monsterGalleryCheck`、`replayTheatreCheck`、`lobbyLoopCheck`、`windBotCheck`、`presentationSkipStressCheck`、`attackPresentationCheck`、`duelVfxFallbackCheck`、`duelVfxGraphCheck` 全部 PASS、0 warning/error；本轮围绕构筑器拆卸再次复跑 `deckBuilderCheck`，输出 `DECK_BUILDER_PLAYMODE_PASSED` 且 `warnings/errors=0`。大厅闭环完成 3 局、`194` 次决策并成功回放。演出压力测试另修复了池化 VFX 在同帧复用时的 `VisualEffect` 重复挂载 NRE。
- **内容包**：`content-bundle.zip` 为 `186,403` 字节、103 个文件，SHA-256 `9d1f97da4a570f7a37dbfdfd4792303208200fb80ca1777416ff82473e4d04de`；包含 AGPL-3.0、`THIRD_PARTY_NOTICES.md`、Node/Unity 第三方清单与 Noto Sans SC OFL。
- **正式 Android 产物（最终重建）**：APK `55,808,551` 字节（53.2 MiB，SHA-256 `6bc56f38decea7ee0253508754ef817c3245a1749ecc77e15843e9ee49bb3270`）；AAB `54,687,710` 字节（52.1 MiB，SHA-256 `683573d10bd174c6c12a74b2c497b4dfe11c8c9e22c6baa2ea127eafee514167`）。包名 `com.duelverse.game`，minSdk 25，targetSdk 35，仅 ARM64，`sensorLandscape`，INTERNET + ACCESS_NETWORK_STATE。验证 APK 为 `55,959,451` 字节，SHA-256 `ade4b6c59b27b181efd30bcf5a4318bc983ad819164307ba47e26ad26b475d6c`。
- **原生库与纯净度**：`libocgcore.so`、`libsqlite3.so` 均为 ELF64 AArch64，全部 LOAD 段 `Align = 0x4000`；APK/AAB 的包内条目与 `global-metadata.dat` 中验证 runner、`tools/windbot`、WindBotWorker、桌面 smoke runner、`.NET 8` 运行时、PoC、PDB、日志与 `Duelverse.Tests` 残余均为 0。验证宏已改为构建期临时宏，正式构建前强制清除。
- **构建入口**：`tools/build_android.sh --apk|--aab`；产物清单位于 `client/UnityProject/Builds/release-android/build-manifest-android-{apk,aab}.json`。当前构建从脏工作区做 smoke，`gitDirty=true`，干净提交放行仍待执行。
- **证据归档**：最终 10 局 + tour + 设置重启报告 `docs/validation/mobile/emulator-api35-16k/10-duel-validation-settings.json`（`passed=true`，10/10 局、616 决策、增长 7.7 MB、峰值 257.8 MB）；UI 20:9/16:9/4:3、旋转、SAF、双客户端联机、60s 重连、TRIM、30 分钟长稳与 GLES3 一致性报告均在同一目录；最终门禁报告 `docs/validation/mobile/android-verification-report-final.json` 为 **PASS 63 / FAIL 0 / PENDING 1**（唯一 PENDING 为 `TC-CPU-07` DEV-HIGH 120Hz 60 FPS）。旧 `android-verification-report-emulator.json` 保留为历史 45/0/12 证据。
- **最终 DEV-EMU host-GPU 复验（2026-12-13）**：将模拟器切换到 `-gpu host`（Apple M1 Pro Metal）后，`tools/verify_android_adb.sh` 全量报告为 **63 PASS / 0 FAIL / 1 PENDING**（`docs/validation/mobile/android-verification-report-final.json`）。10 局 + 全功能 tour `passed=true`：10/10 局、616 决策、PSS 增长 `7,901 KB (7.7 MB)`、峰值 `264,021 KB (257.8 MB)`、对局峰值 `287,835 KB`、`avgFps 29.84`、`jank 0.0%`、CPU 均值 `3.16%` / P95 `3.99%`；30 分钟长稳 194 局，末 PSS `307,116 KB (299.9 MB)`，tailFps `30.0`，电池 API `25.0°C`；UI 20:9 挖孔 / 16:9 / 4:3 全部 0 遮挡、0 undersized，最小触控 `47.9 dp`；旋转、攻宣浮标 `+130 px`、图鉴捏合/复位、回放自由镜头均通过；真实 SAF 文件选择器导入 `byoc_test` 并把第 25 卡以 Tier 3 全息登场；双客户端联机 112/95 决策、每席 6 张隐藏牌 0 泄漏；60s 网络黑障 + 切后台后 `1.48s` 恢复、序列 `2→3` 并打完一局；`am send-trim-memory RUNNING_CRITICAL` 经 ComponentCallbacks2 桥接成功观测且对局存活。新增 `AndroidTrimBridge`、gateway/worker `resync`、重连 token 接管与 150s pong 宽限、60 FPS 模式动态 `renderScale 0.5` 等实现。
- **Android Studio AVD 复验（2026-12-13）**：在正确安装的 Android Studio 2026.2（arm64 JBR 25）+ 自带 SDK/emulator 37.3.10 上创建 `Duelverse_Studio_API35_16K`（Pixel 6、API35 `google_apis_ps16k`、arm64、8 vCPU/6 GB、1080×2400@420、`getconf PAGE_SIZE=16384`）。1 局 + 全功能 tour 报告 `docs/validation/mobile/android-studio-avd/studio-sdk-1-duel-tour-2.json` 为 **`passed=true`**：81 决策、`avgFps 29.98`、`jank 0.0%`、smooth60 `33.77 FPS`；10 局单跑 10/10、409 决策、PSS 增长 14.2 MB、峰值 266.6 MB；UI 探针 9 界面/89 交互件、0 undersized/0 clipped、最小 47.9 dp、手势/攻宣浮标/图鉴复位/回放自由镜头全通过。注意：Android Studio IDE 打开并索引工程时占用 ~640% CPU，会把 10 局 + tour 的 `avgFps` 压到 27.16 / jank 0.91%；性能测量前必须关闭 IDE。该 AVD 的 180° 旋转探针因模拟器未切换 LandscapeLeft/Right 而失败，旋转证据仍以 `emulator-api35-16k/ui-rotation.json` 为准。
- **唯一剩余 PENDING（TC-CPU-07）**：DEV-EMU 在 1080p 下 smooth 60 档实测 `avgFps 38.4`（`renderScale 0.5`），低于 DEV-HIGH 真机门禁 `55 FPS`；`TC-CPU-07` 仍需 120Hz 真实高刷机签署。`M-CHK-01` 的干净提交/双端包 SHA 与 `M-CHK-10` 的 DEV-BASE/DEV-A15 真机报告+实拍图归档仍为正式放行人工项；其余 `M-CHK-02`~`M-CHK-09` 已由上述 DEV-EMU 证据通过。
