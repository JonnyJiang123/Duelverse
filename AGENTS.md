# AGENTS.md — Duelverse AI Coding 助手与开发者协作铁律

> **本文件的作用**：当你使用 Antigravity、Cursor、Claude Code、Codex 等 AI 编程工具在 Duelverse 仓库中写代码时，AI 必须无条件遵守以下边界、规范与工作流，确保游戏以 **移动端（Android `arm64-v8a` 首发，预留 iOS）** 为最终交付目标，**100% 复用既有完整玩法功能**，并严格守住 **内存 ≤ 512 MB、CPU ≤ 20%、磁盘 ≤ 1 GB** 的极限资源红线，同时保障 MacBook Pro M1 Pro (16GB+512GB) 个人开发环境稳健运行。

---

## 1. 核心架构红线（Absolute Rules）

### 1.1 严禁破坏程序集边界（Assembly Definition 依赖铁律）
Unity 工程与底层纯 C# 共享库必须按以下单向依赖层级组织，**禁止出现反向依赖或循环依赖**：

```text
Duelverse.Core            (纯 C#，严禁引用 UnityEngine / UnityEditor！)
  ↑
Duelverse.Protocol        (纯 C#，EDOPro v11.0 二进制解包与消息 DTO，严禁引用 UnityEngine！)
  ↑
Duelverse.WindBotCore     (纯 C#，进程内复用 WindBot-Ignite ExecutorBase，严禁引用 UnityEngine！)
  ↑
Duelverse.EngineAdapter   (纯 C#，`IDuelEngineAdapter`、`libocgcore` P/Invoke 与 `InProcessWindBotAdapter`，严禁引用 UnityEngine！)
  ↑
Duelverse.VFX / Arena / Presentation (可引用 UnityEngine、URP Mobile、Shuriken、Addressables、SafeArea)
  ↑
Duelverse.UI & Duelverse.App         (移动端触控界面、APK 解包与电源治理、场景入口、依赖注入装配)
```

- **为什么**：只要 `Core` / `Protocol` / `WindBotCore` / `EngineAdapter` 保持纯 C#，开发者就可以在 Mac M1 Pro 终端用 `dotnet test` 在 **2 秒内** 跑完 139+ 条规则、协议与 AI 单元测试，而不必每次等待 Unity 编译与真机部署，且 Android IL2CPP 与 Phase 5 服务端直接零改源码共用核心库。
- **AI 自检**：在编写 `Core`、`Protocol`、`WindBotCore`、`EngineAdapter` 目录下任何 `.cs` 文件时，顶部出现 `using UnityEngine;` 即属违规（唯一的例外是跨平台 AOT 条件编译 `#if UNITY_5_3_OR_NEWER` 下使用 `[AOT.MonoPInvokeCallback]`）。

### 1.2 严禁在表现层修改权威规则状态
- **任何 HP 扣减、卡牌位置移动、攻防数值变更、胜负判定，只能来自 `IDuelEngineAdapter` 吐出的权威事件或查询结果**。
- `PresentationDirector`（演出调度器）与 UI 只读取状态快照并播放动画；**点击跳过演出、切换倍速、或者 Android 切后台再恢复，绝对不能改变最终决斗盘面状态**。

### 1.3 协议版本铁律：仅对接 `edo9300/ygopro-core` v11.0
- 严禁从 `YGOProUnity_V2`、`YGOPro1` 或基于 Fluorohydride 老内核的开源项目中直接复制二进制消息解包代码！
- **差异关键点**：
  - 消息流采用 `[uint32 size][uint8 msg_type][payload]` 分帧；
  - `loc_info` 固定 10 字节：`controler(u8) + location(u8) + sequence(u32) + position(u32)`；
  - `OCG_CardData.race` 为 `uint64`；`peffect->description` 为 `uint64`；大部分列表计数为 `uint32`；
  - 唯独 `MSG_SELECT_BATTLECMD` 中可攻击怪兽的 `sequence` 为 `uint8`，紧跟 `uint8 direct_attackable`。
- 若遇到未解析的 `msg_type`，**必须按 `size` 跳过并记录 Warning 日志，不得抛出未捕获异常崩溃**。

### 1.4 移动端（Android `arm64-v8a` IL2CPP）与开发机原生安全铁律
1. **原生双库与 16KB 页对齐**：
   - C# 侧 `[DllImport("ocgcore")]` 与 `[DllImport("sqlite3")]` 在 Android 分别对应 `Assets/Plugins/Android/arm64-v8a/libocgcore.so` 与 `libsqlite3.so`（在 M1 Pro 开发机侧对应 `libocgcore.dylib` 与系统 `sqlite3`）。
   - **严禁 Android 尝试链接系统私有 `/system/lib64/libsqlite3.so`**（Android 7.0+ 会直接拒绝加载），必须随 APK 打包 Public Domain `sqlite3` 源码交叉编译的 `libsqlite3.so`。
   - Android 原生 `.so` 编译必须链接 `-Wl,-z,max-page-size=16384`（满足 Android 15+ 16KB 内存页强制要求）、使用静态 `c++_static`（避免与 Unity IL2CPP 冲突）、并经 `llvm-strip` 裁剪体积。
2. **IL2CPP AOT 与 `GCHandle` 安全规范**：
   - 传给 C++ 的 C# 委托（`OCG_DataReader`、`OCG_ScriptReader`、`OCG_LogHandler`、`OCG_DataReaderDone`）必须使用 `static` 方法 + `[AOT.MonoPInvokeCallback(typeof(...))]`、使用 `GCHandle.Alloc(this)` 定位会话并在 `Dispose()` 释放、静态字段持引用防 GC、在 `cardReaderDone` 释放 `Marshal.AllocHGlobal` 分配的 `setcodes`。
   - `OCG_DuelOptions.seed[4]` 绝对不能全为 `0`。
   - 必须维护 `Assets/AddressableAssetsData/link.xml`（及运行时程序集保活清单），防止 IL2CPP Managed Stripping Level = High 时裁掉反射或 JSON/Addressables 所需类型。
3. **Android 端禁令（防止运行时崩溃或包体膨胀）**：
   - **严禁在 Android 端调用 `Process.Start` 启动子进程**（Android 10+ W^X 与 SELinux 严格禁止从可写目录执行二进制，且会多出 70MB 冗余 `.NET` 运行时）；进阶 AI 必须在同进程内通过 `Duelverse.WindBotCore` + `InProcessWindBotAdapter` 运行。
   - **严禁在 Android 端用 `File.OpenRead` / `Directory.Exists` / `sqlite3_open_v2` 直接访问 `Application.streamingAssetsPath`**（Android 下它是 APK 内部 `jar:file://` 压缩流）；内置卡包必须由 `AndroidContentUnpacker` 解压至 `Application.persistentDataPath/builtin_content/` 后再以常规文件系统路径打开。
   - **严禁在交互脚本中硬编码依赖 `Mouse.current` 或 `Keyboard.current` 且缺少触摸替代路径**；所有界面必须接入 `SafeAreaFitter` 并支持单指/双指触控。

---

## 2. 版权与开源合规红线

1. **严禁写入或搬运侵权资产**：禁止从 `MDPro3`、Master Duel 拆包资源或网络图站抓取 Konami 原画、3D 模型、BGM、语音放入本仓库。所有内置资源必须为**原创或 CC0 / MIT / SIL OFL / Public Domain 开源许可资产**。
2. **卡片数据分离**：`content/packs/astral_genesis/` 仅存放原创 24 卡数据与脚本；外部卡包在桌面测试目录 `content/user_packs/` 或移动端 SAF 导入目录 `persistentDataPath/user_packs/` 加载，不随仓库或 APK 分发第三方卡库。
3. **AGPL-3.0 与双端合规**：`engine/ocgcore/` 与 `engine/windbot-ignite/` 采用 **AGPL-3.0-or-later**，Android APK/AAB 与服务端分发时必须保留 `THIRD_PARTY_NOTICES.md`、`notices/` 清单及 `libsqlite3.so`（Public Domain）归属，并履行相应源码提供义务（移动商业闭源路径仍通过 `IDuelEngineAdapter` 预留替换口）。

---

## 3. 运行时硬件性能红线与开发机预算

### 3.1 目标运行平台：Android 手机极限资源红线（Hard Budgets）

AI 在编写任何客户端代码、Shader、VFX、UI、打包配置或资产管线时，**必须在主流中端 Android 机（骁龙 778G / 6GB RAM / 64 位 Android 11+）守住以下绝对上限**：

| 资源维度 | 硬性红线（Must Pass） | 推荐目标值 | 核心控制手段与违规拦截 |
| :--- | :--- | :--- | :--- |
| **运行内存 (Total PSS)** | **≤ 512 MB** | 320–400 MB（峰值 ≤ 460 MB） | 关闭 HDR、OS 字体优先、池化 Shuriken、进程内 WindBot、剥离 `PoC/`、退出场景即刻 `Addressables.Release` + `Resources.UnloadUnusedAssets`；10 局增长 **≤ +30 MB** |
| **CPU 占用（8 核归一化）** | **≤ 20%**（`Raw% / Cores` 均值） | 静止 ≤ 6%，局中 10%–15% | 默认 `targetFrameRate = 30`（可选 60 FPS 档）、静止界面 `OnDemandRendering`、禁用 `VFX Graph` Compute、禁用自动 PhysX (`SimulationMode.Script`)、无每帧 Hover 射线、切后台 3s 内 **≤ 1%** |
| **磁盘总占用** | **≤ 1 GB (1,024 MB)** | APK ≤ 80 MB；装机+运行态 ≤ 350 MB | 无 70MB WindBot 子进程、裁剪无用 Unity 模块、`ASTC` 压缩、可选子集字体；**BYOC + 回放 + 缓存执行 ≤ 512 MB 硬配额拦截** |
| **帧率与 Draw Calls** | 省电档 30 FPS（1% Low ≥ 25） / 流畅档 60 FPS（≥ 55）；**Batches ≤ 90** | 稳满 30/60 FPS；Batches 45–75 | URP `Mobile_RPAsset` SDR + `RenderScale 0.75–0.85` + `Shadow 512` 无软影 + `StoreActions=Discard` + SRP Batcher |
| **Hero (Tier 1) 怪兽三角面** | **≤ 12,000 Tris**（LOD1 ≤ 6,000） | 8,000–10,000 Tris | `process_monster.py --mobile` 强制 Decimate 与双级 LOD 校检拦截 |
| **Template (Tier 2) 怪兽三角面** | **≤ 6,000 Tris** | 3,500–5,500 Tris | 场上同屏最多 10 只怪兽，总面数控制在 **~65K Tris 以内** |
| **单怪兽骨骼与权重** | **≤ 48 根骨骼**，`skinWeights = 2` | 24–40 根 | 超过 48 骨骼移动端构建管线直接报错阻断 |
| **怪兽贴图分辨率与压缩** | BaseColor Tier1 ≤ 1024 / Tier2 ≤ 512；Normal/Mask ≤ **256×256**；**Android ASTC 6x6 / 8x8** | 512×512 ASTC 6x6 | `MonsterAssetPostprocessor.cs` 强制覆盖 Android 平台设置并禁用 `isReadable` |
| **粒子 VFX 上限** | 单特效 **≤ 600 粒子**；仅使用 **对象池化 Shuriken** | 150–400 粒子 | **Android 发布包严禁启用 `VFX Graph` Compute Shaders 与全屏半透明叠层** |
| **离屏 RenderTexture** | 大厅 `384×480` / 图鉴 `768×480`（16-bit 深度，**按需渲染**） | 非旋转静止期降频或暂停 | 退出即 `Release()`，严禁常驻 1280×800×24bit RT |
| **音频采样格式** | **22050 Hz 单声道（Mono）并全局缓存复用** | 按 ID 缓存复用 `AudioClip` | 严禁每次触发重新合成并销毁双声道临时 `AudioClip` |

### 3.2 个人开发主机红线：MacBook Pro M1 Pro (16GB + 512GB)
- **严禁安装 35GB 完整版 Xcode**：仅安装 Command Line Tools（~2.5GB）+ Unity 6 LTS `Android Build Support (OpenJDK + SDK + NDK)` + **Android Studio（共用 Unity 同一份 Android SDK，避免重复占盘）** + `brew install --cask android-platform-tools`（`adb`）。
- **严禁要求本地 CUDA / torch-cuda**：`asset-pipeline/` Python 代码在本地仅执行 Blender CLI 几何减面/LOD/贴图校验与云端 API 调用。
- **单 `.cs` 文件体量控制**：建议 **≤ 400 行**，禁止生成上千行"上帝类"。

### 3.3 本地 Android 测试与验证生态：基于 Android Studio + 官方 SDK/AVD 工具链
本机（MacBook Pro M1 Pro）已安装 **Android Studio（`/Applications/Android Studio.app`，2026.2）** 与 Unity Android SDK 生态。在未接入物理真机时，AI 进行 APK 剖解、自动化功能回归、性能诊断与 UI/弱网验证，应统一基于 **Android Studio 生态（Device Manager / AVD Emulator + `apkanalyzer` + `aapt2` + Android Profiler + Logcat + Device Explorer + `adb`）** 执行：

- **统一工具链与预置 AVD 基线**：
  - **IDE**：`/Applications/Android Studio.app`（`2026.2`）
  - **统一 `ANDROID_SDK_ROOT`（与 Unity 6 LTS 共用同一份 SDK，避免 512GB 硬盘重复下载）**：
    `/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/SDK`
    （内含 `emulator` v37.3.10、`cmdline-tools/21.0` 下的 `avdmanager` / `sdkmanager` / `apkanalyzer` / `lint`、`platform-tools/adb`、`build-tools/36.0.0` 下的 `aapt2` / `apksigner` / `zipalign`，以及 `system-images/android-35/google_apis_ps16k/arm64-v8a`；Android Studio 的 SDK 路径应统一指向该目录）。
  - **已预置官方 Android 15 (API 35) 16KB 页 `arm64-v8a` AVD（`~/.android/avd/`）**：
    - `Duelverse_API35_16K`（主测试机）：`8 核 / 6 GB RAM / 1080×2400 (20:9) @ 420 DPI / 原生 16KB 内存页`，直接对齐目标中端机基线与 Android 15 16KB 强制要求；
    - `Duelverse_API35_16K_B`（副测试机）：同规格第二台 AVD，用于 Phase 5 双客户端联机对战与 60s 切后台/弱网重连验证。
- **标准功能测试与验证闭环（Android Studio 生态）**：
  1. **虚拟设备启动与生命周期（Device Manager / `emulator` + `avdmanager`）**：
     - 启动必须显式使用 `-gpu host`（Apple Silicon Metal 硬件加速，避免 SwiftShader 软渲染污染 FPS/CPU 采样）：
       ```bash
       export ANDROID_SDK_ROOT="/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/SDK"
       "$ANDROID_SDK_ROOT/emulator/emulator" -avd Duelverse_API35_16K -gpu host -no-boot-anim -no-snapshot-save &
       adb wait-for-device && adb shell 'while [[ "$(getprop sys.boot_completed)" != "1" ]]; do sleep 1; done'
       ```
     - 核验 ABI 与 16KB 页：`adb shell getprop ro.product.cpu.abi`（`arm64-v8a`）与 `adb shell getconf PAGESIZE`（`16384`）。
     - 双端联机按需并行启动 `Duelverse_API35_16K_B`（如 `-port 5556`）并配合 `adb -s <serial> reverse tcp:8080 tcp:8080`。
     - 测完立即关闭以释放 16GB 宿主机内存：`adb -s <serial> emu kill`（避免与 Unity Editor 长期并存多台 6GB AVD）。
  2. **静态产物剖析（APK Analyzer / `apkanalyzer` / `aapt2` / NDK `llvm-readelf`）**：
     - 使用 Android Studio **APK Analyzer** 或 `"$ANDROID_SDK_ROOT/cmdline-tools/21.0/bin/apkanalyzer"` 核查 APK ≤ 80 MB、DEX/Assets 占比及零桌面/测试残余（无 `.NET 8` 运行时、`tools/windbot`、`PoC`）；
     - 使用 `"$ANDROID_SDK_ROOT/build-tools/36.0.0/aapt2" dump badging <apk>` 核验包名 `com.duelverse.game`、`arm64-v8a`、`sensorLandscape` 与最小权限；
     - 使用 NDK `llvm-readelf -l` 核验 `libocgcore.so` 与 `libsqlite3.so` 全 LOAD 段 `Align = 0x4000`。
  3. **自动化功能与资源门禁（`adb` + `tools/verify_android_adb.sh`）**：
     - 运行 `tools/verify_android_adb.sh --device <serial>` 覆盖 10 局自动回归、30 分钟长稳、Vulkan (`-force-vulkan`) 与 GLES3 (`-force-gles3`) 一致性、离线模式（`--flight-mode`）、`am send-trim-memory RUNNING_CRITICAL`、卸载零残留（`--uninstall-check`）以及 `adb shell wm size/density` 多比例（20:9 / 16:9 / 4:3）与挖孔屏 SafeArea 验证。
  4. **Android Studio 深度诊断与交互巡检**：
     - **Android Profiler**（CPU / Memory / Native Allocations / Energy）：定位 PSS 峰值、IL2CPP/原生内存泄漏与帧耗；
     - **Logcat**：按 `package:com.duelverse.game` / `tag:Unity` 实时核验 0 Fatal/ANR/Error；
     - **Device Explorer**：核对 `/data/user/0/com.duelverse.game` 与 `Android/data/com.duelverse.game/files/builtin_content/` 首启热解压、`duelverse_user.db` 及 `DiskQuotaGuard` 512MB 配额；
     - **Running Devices / Layout Inspector**：实机交互触控、旋转、系统返回键与 SAF 外挂卡包选择器验证。
- **度量与真机签署边界**：
  - 所有 AVD（`DEV-EMU`）验收报告必须如实标注设备型号、核数、`pageSizeBytes`、`graphicsApi` 与 `isEmulator: true`，**严禁将模拟器结果冒充物理真机（`DEV-BASE` / `DEV-HIGH`）签署**；
  - 高刷 60 FPS 档（`TC-CPU-07`）与真实机身热节流/真实低内存回收，最终发版前仍须在物理真机按 [docs/12-mobile-verification-test-cases.md](docs/12-mobile-verification-test-cases.md) 补齐签署。

---

## 4. 代码风格与目录归属约定

- **仓库根结构**：
  - `client/UnityProject/`：Unity 6 LTS 客户端工程（主目标 `Android arm64-v8a`，兼保留 `macOS` Editor 与桌面开发支持）
    - `Assets/Plugins/Android/arm64-v8a/`：Android 交叉编译产出的 `libocgcore.so` 与 `libsqlite3.so`
    - `Assets/Game/UI/` / `Presentation/` / `VFX/` / `App/`：触控与 `SafeArea` 适配层、池化 Shuriken VFX、APK 解包与 `MobilePowerGovernance`
  - `engine/ocgcore/`：`edo9300/ygopro-core` 子模块源码（不直接手改上游源码，除非打独立 patch）
  - `engine/Duelverse.Core/`、`Duelverse.Protocol/`、`Duelverse.WindBotCore/`、`Duelverse.EngineAdapter/`：纯 C# 共享库与 NUnit 测试（同时供 Unity Android IL2CPP、`dotnet test` 与 Phase 5 服务端共用）
  - `content/packs/astral_genesis/`：内置 24 卡 SQLite、Lua 脚本、演出 JSON（构建时随 `content-bundle.zip` 打包供移动首启解压）
  - `asset-pipeline/`：Python + Blender CLI 移动端减面、LOD 与贴图校验流水线
  - `server/`：Phase 5 Go Gateway + C++ Duel Worker（支持手机通过 `adb reverse` 或公网/局域网连入，含移动端 120s 重连宽限）
  - `tools/`：环境检查、Android NDK 交叉编译（`build_ocgcore_android.sh` / `build_sqlite_android.sh`）、macOS 原生测试编译及真机遥测脚本（`verify_android_adb.sh`）
- **JSON 与配置文件**：全部使用 **UTF-8 无 BOM**、2 空格缩进、明确字段版本 `"schemaVersion": 1`。
- **SQLite 数据库兼容性**：向兼容表 `texts` 插入数据时，`str1` 到 `str16` 必须填充空字符串 `""`，**严禁插入 `NULL`**。

---

## 5. AI Coding 标准工作流（每次修改必须遵守）

1. **先认领 Todo 编号**：每次开始开发前，先对照 [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md)（移动端迁移任务 `T-M.1`–`T-M.12`）与 [docs/11-pc-to-mobile-migration-plan.md](docs/11-pc-to-mobile-migration-plan.md) 明确本次聚焦任务，一次只改 1~2 个模块。
2. **先读接口再动手**：先阅读 `docs/03-macro-architecture.md` 和相关已有接口文件，确认不引入跨层依赖、不引入仅限桌面的硬编码输入/路径假定。
3. **修改后必跑验证**：
   - 修改纯 C# 逻辑（`Core` / `Protocol` / `WindBotCore` / `EngineAdapter`）→ 必须运行 `dotnet test engine/Duelverse.sln` 且全部通过；
   - 修改 `server/` → 必须运行 `cd server && go vet ./... && go test -race ./...`；
   - 修改 `asset-pipeline/` → 必须用移动端预设（`--mobile`）跑通 Blender CLI 校验；
   - 修改 Unity 移动端脚本/渲染/UI/打包 → 运行 Unity PlayMode 并**基于 Android Studio 生态（见 §3.3：以 `-gpu host` 启动 `Duelverse_API35_16K`，配合 `tools/verify_android_adb.sh --device <serial>` 与 Android Studio Profiler / Logcat / APK Analyzer 复验，测完执行 `adb -s <serial> emu kill` 释放内存）**，对照 [docs/12-mobile-verification-test-cases.md](docs/12-mobile-verification-test-cases.md) 复验 **Total PSS ≤ 512 MB、归一化 CPU ≤ 20%、总磁盘 ≤ 1 GB、16KB 页对齐与 0 Console Error**。
4. **更新状态与总结**：完成验收标准后，在 `docs/07-implementation-todolist.md` 对应条目勾选 `[x]` 并记录实测数据。
