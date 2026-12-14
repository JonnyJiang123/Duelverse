# Duelverse — 开源全 3D 电影级演出移动端卡牌决斗游戏（从 0 到 1 设计、实施与迁移全书）

> **用一句话讲清楚我们要做什么：**
> 复用经过上万张卡牌验证的开源决斗规则引擎（Project Ignis `OCGCore` v11.0），用 **Unity 6 LTS + URP Mobile（Vulkan / OpenGL ES 3.2）+ Android `arm64-v8a` IL2CPP** 打造一款**全 3D 怪兽实体化登场 + 电影级运镜必杀演出**的开源移动端策略卡牌游戏（**Android 首发，预留 iOS 扩展**）。
> **本仓库文档覆盖从 0 到 1 的全套架构，以及基于当前 PC 可运行基线（`9ebf6bc`）向 Android 移动端 100% 功能复用迁移的完整方案与验证数据集；全部开发与交叉编译仍严格可在个人 MacBook Pro M1 Pro（16GB+512GB）上免费跑通。**

---

## 1. 为什么做 Duelverse？（移动端核心竞争力与极简架构）

市面上成熟的开源决斗模拟器虽然规则极全，但移动端普遍仍以“2D 贴图碰撞”或老旧协议为主；而商业大作完全闭源且包体动辄数 GB。Duelverse 面向中端手机实现了四大突破：

1. **硬核规则 100% 开源复用**：站在 `edo9300/ygopro-core`（OCGCore v11.0）与 `WindBot-Ignite` 的肩膀上，用 NDK 编译的 `libocgcore.so` 与进程内纯 C# `Duelverse.WindBotCore` 直接编入移动端原生包，零删减保留 MR5 全部复杂规则与高智商 AI。
2. **全 3D 实体化与可中断电影演出**：怪兽召唤破阵降临，必杀技带运镜、粒子爆发、音效与顿帧；攻宣蓄力支持被对手陷阱即时连锁打断消散，并配触控三档倍速与一键跳过。
3. **三级降级保底 100% 卡池可玩**：`Tier 1 英雄专属 3D` → `Tier 2 骨架模板 3D` → `Tier 3 3D 全息立体卡`，同时支持 Android SAF 导入外部卡包（BYOC）而不内置侵权资源。
4. **极限轻量化手游级优化（512MB / 20% / 1GB）**：从 PC 的通用高配冗余做彻底瘦身——消灭 70MB WindBot 子进程、全量池化 Shuriken 特效替代 VFX Compute、SDR+ASTC+半精度 Toon Shader、`30 FPS` 默认省电与静态 `OnDemandRendering`，让重度 3D 卡牌决斗在中端手机上也能保持超低功耗与极小体积。

---

## 2. 完整文档导航（建议按顺序阅读）

| 文档路径 | 核心内容 | 适合谁/何时读 |
| :--- | :--- | :--- |
| [AGENTS.md](AGENTS.md) | **AI Coding 助手与开发者铁律**：`.asmdef` 单向隔离、v11.0 协议、Android P/Invoke 与 16KB 页规范、**512MB/20%/1GB 移动端红线** | 使用 AI 编程或改动任何代码前必读 |
| [docs/01-research-and-adr.md](docs/01-research-and-adr.md) | **前期深度调研与架构决策 (ADR-001~007)**：上游开源评估、移动端 6 大工程暗坑排雷、手机端低占用极限决策 | 立项开工、理解移动端技术选型原因 |
| [docs/02-product-and-prototype.md](docs/02-product-and-prototype.md) | **移动端产品功能与横屏触控原型**：MVP~V2.0 矩阵、决斗主循环、**6 大移动端横屏（含刘海/安全区）交互线框图**、24 张原创卡《星界起源》 | 做 UI 交互重构与手势适配前必读 |
| [docs/03-macro-architecture.md](docs/03-macro-architecture.md) | **宏观技术架构与扩展设计**：移动端六层架构、单机→联机演进、双轨防中断解耦、`.asmdef` 隔离图、5 大扩展插槽、信息迷雾 | 搭模块边界、核对依赖方向前必读 |
| [docs/04-micro-implementation-engine.md](docs/04-micro-implementation-engine.md) | **微观实现（上）：Android NDK 编译、P/Invoke、协议与数据库**：M1 Pro 开发环境、NDK 编译 `libocgcore.so` & `libsqlite3.so`（16KB 页对齐）、IL2CPP 桥接、v11.0 二进制表、DDL 与 Lua 脚本 | 编译底层 `.so` 与接入引擎/协议必读 |
| [docs/05-micro-implementation-3d-presentation.md](docs/05-micro-implementation-3d-presentation.md) | **微观实现（下）：URP Mobile 决斗场、演出状态机、低面资产管线与进程内 AI**：720p–900p URP SDR 参数、池化 Shuriken VFX、Blender CLI 移动端减面、进程内 WindBot、手机弱网联机 | 调优画面、特效、模型与 AI 联机必读 |
| [docs/06-qa-and-acceptance.md](docs/06-qa-and-acceptance.md) | **质量保障与移动端验收标准**：五层测试金字塔、**RAM ≤ 512MB / CPU ≤ 20% / Disk ≤ 1GB 量化红线**、Phase 0–5 与 Phase M Gate 准出清单、APK/AAB 合规审查 | 阶段收尾与真机 ADB 验收打勾 |
| [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md) | **从 0 到 1 及移动端迁移 TodoList**：涵盖已完成的跨平台基座 `T-0.1~T-5.5`（42 项）与移动端迁移冲刺 **`T-M.1~T-M.12`（12 项）** | 日常施工总台账 |
| [docs/11-pc-to-mobile-migration-plan.md](docs/11-pc-to-mobile-migration-plan.md) | **⭐ PC 到移动端 100% 功能复用迁移方案**：现有 16,848 行代码盘点、20 项功能对等方案、8 大技术模块逐文件改动蓝图、内存/CPU/磁盘三账精确拆解与四阶段里程碑 | **当前 PC→Android 落地施工唯一核心蓝图** |
| [docs/12-mobile-verification-test-cases.md](docs/12-mobile-verification-test-cases.md) | **⭐ 移动端迁移验证数据与 52 条可执行测试用例集**：测试机矩阵、ADB 遥测口径、功能/内存/CPU/磁盘/触控/生命周期 7 大套件、PC vs Mobile 量化对比与发版门禁 `M-CHK-01~10` | **移动端真机测试与压测放行执行手册** |
| [docs/08-acceptance-audit-and-remediation.md](docs/08-acceptance-audit-and-remediation.md) / [09](docs/09-remediation-acceptance-audit.md) / [10](docs/10-r3-acceptance-audit.md) | **PC 基线阶段历史验收与整改归档**：记录本仓库底层引擎、规则、3D 演出与联机基座演进过程的历史实测报告 | 仅作历史演变参考 |

---

## 3. 运行时极低资源预算与个人开发主机基准

### 3.1 手机端（Android 首发）硬性运行指标

以 **主流中端 Android 手机（骁龙 778G 同级、6GB RAM、Android 11–15、64 位 `arm64-v8a`）** 为基准验证目标：

| 指标项 | 硬性不可突破上限 | 推荐日常目标 | 核心实现保障 |
| :--- | :--- | :--- | :--- |
| **运行内存 (Total PSS)** | **≤ 512 MB** | **320–400 MB**（峰值 ≤ 460 MB） | URP SDR、ASTC 6x6/8x8 贴图、OS 字体优先、单层池化 Shuriken、进程内 WindBot、退大厅即刻释放 Addressables；10 局增长 **≤ +30 MB** |
| **CPU 占用（8 核归一化）** | **≤ 20%**（`Raw% / Cores`） | 静止 ≤ 6%，对局 10%–15% | 默认 **30 FPS 省电模式**（设置可切 60 FPS）、静态 UI 启用 `OnDemandRendering`、禁用自动物理步进与 VFX Compute、切后台 **≤ 1%** |
| **总磁盘占用** | **≤ 1 GB (1,024 MB)** | APK ≤ 80 MB；装机+运行 ≤ 350 MB | 剥离 70MB WindBot 独立运行时与 `PoC/` 资产，Android NDK `.so` 裁剪；内置 BYOC + 回放 + 缓存强制 **≤ 512 MB 硬配额** |
| **渲染批次与加载** | **Batches ≤ 90**；冷启 ≤ 5 秒 | Batches 45–75 | URP `StoreActions=Discard`、Shader 变体裁剪、SRP Batcher 启用 |

### 3.2 个人开发与编译工作站基准（MacBook Pro M1 Pro 16+512）

| 资源项 | 预算上限 | 说明与防爆盘策略 |
| :--- | :--- | :--- |
| **开发工具链总磁盘** | **约 34 GB ~ 38 GB** | Unity Hub + Unity 6 LTS + **`Android Build Support (OpenJDK + SDK + NDK)`** (~14GB) + `xcode-select` (~2.5GB，**严禁装 35GB Xcode**) + `android-platform-tools` (`adb`) + Blender LTS (~0.9GB) + VS Code & .NET 8 SDK (~2GB) + 仓库与 `Library/` 缓存 (~10GB) |
| **16GB 统一内存分配** | **留足 ≥ 2GB 余量** | macOS (~4.5GB) + Unity 6 Editor (~4.5GB) + VS Code & 终端 (~2.0GB)；不在本地运行重型 AI 3D 模型 |
| **前期资金预算** | **¥0 起（可选 ¥500~¥3,000）** | 开源工具链 + CC0 资产 + 本地 APK 真机调试全程 ¥0；仅 Phase 3 云端生模或 Phase 5 云测服按需付费 |

---

## 4. 技术栈总表（PC 基线 → Android 移动端收敛）

| 模块 | 已验证 PC 基线组件 | **移动端（Android 优先）最终落地方案** | 复用率 & 收益 |
| :--- | :--- | :--- | :--- |
| **规则引擎与数据** | `libocgcore.dylib` + 系统 `sqlite3` + `OcgNative.cs` | NDK 编译 `arm64-v8a` **`libocgcore.so` + `libsqlite3.so`**（含 **16KB 页对齐**） | **P/Invoke 桥接与 139+ 单元测试 100% 复用** |
| **协议与权威状态** | `Duelverse.Protocol` / `Duelverse.Core` | 纯 C# 代码 **零改直接编入 IL2CPP**；新增首启 `content-bundle.zip` 热解压 | **98%–100% 复用**，绕开 Android `jar://` 只读限制 |
| **高智商人机 AI** | 70MB 外部进程 `Duelverse.WindBotWorker` | 重构为纯 C# 进程内库 **`Duelverse.WindBotCore` (`InProcessWindBotAdapter`)** | **100% 复用 ExecutorBase，立省 70MB 包体与 ~60MB 内存** |
| **3D 渲染与特效** | URP PC HDR + VFX Graph Compute + 双层粒子 | **URP Mobile SDR + `Mobile_RPAsset`** + 半精度 `ToonLit` + **单层对象池化 Shuriken (≤ 600 粒子)** | 保留全部演出语义与中断机制，**省去 40–65MB 内存与高 GPU 功耗** |
| **交互与屏幕适配** | 键鼠 (`Mouse.current` / 右键 / WASD / Hover) | **统一触控层 `MobilePointerInput` + `SafeAreaFitter` + 横屏锁定** + 长按/点击详情、双指捏合与环绕 | **保留 100% 6 大界面与交互功能** |
| **字体与音视频** | 7.9MB 整包字体 + 1280×800 RT + 每次现算销毁立体声 Clip | **Android 系统 CJK 字体优先**（+ 可选 1.4MB 子集）+ 按需低分 RT + **22kHz 单声道缓存音效** | 字体内存与音频内存及 GC 大幅下降 75%+ |
| **省电与网络治理** | 无上限 FPS / 固定桌面物理 / 桌面断线逻辑 | **`MobilePowerGovernance`**：默认 30 FPS（可选 60）、静态降渲染、禁用自动 PhysX、切后台休眠 & 120s 重连 | **将整机归一化 CPU 牢牢压在 ≤ 20% 红线内** |

---

## 5. 从 0 到 1 与移动端迁移总路线图

```mermaid
flowchart LR
    P04["Phase 0~4 (已完成基座)\nOCGCore v11 + 24原创卡 + 3D演出 + 图鉴/构筑/回放/BYOC/WindBot"] --> P5["Phase 5 (已完成联机底座)\nGo Gateway + DuelWorker + 信息迷雾 + 139单测"]
    P5 --> M1["Phase M-1: 原生与AI基座\n(.so 16KB对齐 + 进程内WindBot + APK解压)"]
    M1 --> M2["Phase M-2: 触控交互与UI\n(SafeArea + 9处键鼠→全触控适配)"]
    M2 --> M3["Phase M-3: 极限低占用调优\n(URP Mobile/ASTC/池化VFX/字体/30FPS降耗)"]
    M3 --> M4["Phase M-4: 真机ADB验证放行\n(512MB / 20%CPU / 1GB盘 52项用例通关)"]
```

---

## 6. 开源合规与版权红线声明

1. **规则引擎与 AI 许可证**：`edo9300/ygopro-core`（OCGCore）与 `ProjectIgnis/CardScripts` / `WindBot-Ignite` 采用 **AGPL-3.0-or-later**。Android APK/AAB 与服务端向用户提供对局时，须完整保留 `THIRD_PARTY_NOTICES.md`、`notices/` 清单及源码获取声明。
2. **原生 SQLite 许可证**：Android 随包分发的 `libsqlite3.so` 由 SQLite 3.54.1 Public Domain 源码编译，无额外专利/传染约束。
3. **严禁打包侵权资产**：仓库与安装包**绝不包含** Konami 官方卡图、Master Duel 模型/音效；外部第三方卡池仅通过用户本地 BYOC 导入，不随 APK 分发。

---

## 7. 现在从哪里开始？

1. **若你要理解为什么这样设计与移动端预算拆解**：先读 [docs/01-research-and-adr.md](docs/01-research-and-adr.md) 与 [docs/11-pc-to-mobile-migration-plan.md](docs/11-pc-to-mobile-migration-plan.md)。
2. **若你要在 MacBook M1 Pro 上准备 Android 构建与真机调试环境**：按 [docs/04-micro-implementation-engine.md](docs/04-micro-implementation-engine.md) 第 4.1–4.2 节安装 Android 工具链与编译 `.so`。
3. **若你要立即动手推进当前仓库的 PC→Android 迁移**：打开 [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md)，从 **`T-M.1`** 开始按序执行，并用 [docs/12-mobile-verification-test-cases.md](docs/12-mobile-verification-test-cases.md) 逐项真机验证！

---

## 8. 从 Clean Clone 构建与验证（Android 首选 + 本地回归）

以下以 Apple Silicon macOS（M1 Pro）作为构建主机，目标设备为 **Android `arm64-v8a` 手机**（推荐同时安装 Android Build Support、NDK 与 `adb`）：

```sh
# 1. 准备开发与交叉编译环境（切勿装 35GB Xcode）
xcode-select --install
brew install premake git git-lfs sqlite python@3.12 mingw-w64 android-platform-tools
# 通过 Unity Hub 为 6000.3.30f1 安装: Android Build Support (OpenJDK + Android SDK & NDK)

# 2. 克隆完整源码（含 ocgcore 与 windbot-ignite 子模块）并检查环境
git clone --recurse-submodules <repository-url> Duelverse-clean
cd Duelverse-clean
tools/check_env_android_macos.sh

# 3. 编译纯 C# 回归所需的宿主原生库并运行 139+ 单元测试 & Go 服务端测试
tools/build_ocgcore_macos.sh
dotnet test engine/Duelverse.sln
(
  cd server
  go test -race ./...
  go vet ./...
)

# 4. 交叉编译 Android arm64-v8a 双原生库（含 16KB 页对齐校验）
tools/build_ocgcore_android.sh
tools/build_sqlite_android.sh
readelf -h client/UnityProject/Assets/Plugins/Android/arm64-v8a/libocgcore.so | grep AArch64

# 5. 构建 Android 正式 Release APK（IL2CPP ARM64）并装机遥测验证
export DUELVERSE_PLAYER_TARGET=android-arm64
export DUELVERSE_PLAYER_OUTPUT="$PWD/client/UnityProject/Builds/release-android-arm64/Duelverse.apk"
~/.unity/bin/unity build client/UnityProject \
  --target Android \
  --execute-method DuelversePlayerBuilder.BuildAndroid \
  --output "$DUELVERSE_PLAYER_OUTPUT" \
  --timeout 1800

adb install -r "$DUELVERSE_PLAYER_OUTPUT"
tools/verify_android_adb.sh com.duelverse.game 180
```

> **本地网关联机调试补充**：若用手机通过 USB 线直连 M1 Pro 本地 Go Gateway，在单独终端启动服务端并执行端口转发即可：
> ```sh
> (cd server && go run ./cmd/gateway -addr 127.0.0.1:8080)
> adb reverse tcp:8080 tcp:8080
> ```
> 若需临时验证桌面编辑器（PlayMode），可沿用 `tools/build_ocgcore_macos.sh`；构建前请确保工作区为干净 Git 提交。
