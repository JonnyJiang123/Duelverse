# Duelverse — 开源全 3D 电影级演出卡牌决斗游戏（从 0 到 1 设计与实施全书）

> **用一句话讲清楚我们要做什么：**
> 复用已经过上万张卡牌验证的开源决斗规则引擎（Project Ignis `OCGCore`），用 **Unity 6 LTS + URP（Metal）** 从零打造一个**全 3D 怪兽实体化登场 + 《斗罗大陆：魂师对决》级别电影运镜技能演出**的策略卡牌游戏。
> **本仓库的所有设计、代码脚手架规范、命令与资产流水线，均严格按最低硬件门槛 —— MacBook Pro M1 Pro（16GB 统一内存 + 512GB SSD）验证可行，零基础开发者（小白）按本手册照着做即可从 0 到 1 跑通完整可玩作品。**

---

## 1. 为什么做 Duelverse？（与原初步设想的核心差异）

市面上已有的开源决斗模拟器（如 EDOPro、YGOPro）规则极全，但视觉还停留在"2D 平面卡片贴图碰碰车"；而《Master Duel》虽有精致特效，却依旧以 2D 立绘卡图为主且完全闭源。我们希望打破这一局限：

1. **硬核规则不重造轮子**：站在 `edo9300/ygopro-core`（OCGCore v11.0）和 Lua 卡牌脚本生态的肩膀上，避免用 3 年时间从头踩游戏王几千条连锁、时点、诱发、伤害步骤的规则深坑。
2. **全 3D 实体化与电影级战斗演出**：怪兽召唤不再是一张纸片拍在桌上，而是 3D 模型破阵降临；发动必杀技时自动切入 Cinemachine 特写镜头、VFX Graph GPU 粒子光束、音效与顿帧冲击。
3. **不搞重资产死胡同**：不幻想第一天就给 10,000 张卡全做独立 3D 模型，而是设计**三级视觉降级呈现（英雄专属 3D → 通用骨架模板 3D → 3D 立体全息投影卡）**，保证卡池 100% 永远可玩，核心王牌怪兽拥有顶级演出。
4. **全面适配 MacBook M1 Pro (16+512) 个人开发与 AI Coding**：我们通过深度源码验证，修正了原调研中 5 个会让小白在 M1 Pro 上直接卡死的工程暗坑（详见 [01-research-and-adr.md](docs/01-research-and-adr.md)）。

---

## 2. 完整文档导航（建议按顺序阅读）

| 文档路径 | 核心内容 | 适合谁/何时读 | 预计阅读 |
| :--- | :--- | :--- | :--- |
| [AGENTS.md](AGENTS.md) | **AI Coding 助手协作铁律**：模块依赖禁令、协议版本红线、M1 Pro 性能红线与单任务推进规范 | 使用 Cursor / Claude / Codex / Antigravity 辅助编码前必读 | 10 分钟 |
| [docs/01-research-and-adr.md](docs/01-research-and-adr.md) | **前期深度调研与架构决策 (ADR)**：上游开源项目实测评估、原方案 5 大工程暗坑与根治方案、6 份 ADR、个人预算模型 | 立项开工前必读，彻底理解"为什么这样选型" | 25 分钟 |
| [docs/02-product-and-prototype.md](docs/02-product-and-prototype.md) | **产品功能设计与逐屏原型**：MVP~V2.0 功能矩阵、决斗主循环、6 大页面 ASCII 线框图、**原创 24 张开源新手卡包《星界起源》及 2 套演示卡组** | 产品策划、做 UI 和配演示卡组前必读 | 30 分钟 |
| [docs/03-macro-architecture.md](docs/03-macro-architecture.md) | **宏观技术架构与扩展设计**：6 层系统架构、单机→联机两阶段演进、规则态与演出态双轨解耦、`.asmdef` 隔离图、5 大扩展插槽、信息迷雾防作弊 | 搭仓库骨架、写核心接口前必读 | 25 分钟 |
| [docs/04-micro-implementation-engine.md](docs/04-micro-implementation-engine.md) | **微观实现（上）：规则引擎、协议与数据层**：M1 Pro 环境搭建、`libocgcore.dylib` arm64 编译脚本、C# P/Invoke 生产级桥接代码、v11.0 二进制解包、SQLite DDL 与 Lua 卡脚本示例 | Phase 0 ~ Phase 1 编码核心参考书 | 45 分钟 |
| [docs/05-micro-implementation-3d-presentation.md](docs/05-micro-implementation-3d-presentation.md) | **微观实现（下）：3D 场景、演出引擎、资产管线与联机**：决斗盘空间坐标、URP Metal 配置、`PresentationDirector` 攻宣中断状态机、Blender CLI 自动质检脚本、AI 对战与 Go 联机 | Phase 2 ~ Phase 5 编码与做 3D 资产核心参考书 | 45 分钟 |
| [docs/06-qa-and-acceptance.md](docs/06-qa-and-acceptance.md) | **质量保障与验收标准**：四层测试金字塔、M1 Pro 量化性能红线（60FPS / <3GB 内存）、Phase 0~5 逐阶段 Gate 准出清单、开源合规审查表 | 每个阶段收尾与验收时逐条打勾 | 20 分钟 |
| [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md) | **从 0 到 1 保姆级 TodoList**：涵盖 Phase 0 ~ Phase 5 共 42 条精细可执行任务（含前置条件、完成标志、小白避坑与 AI Prompt 模板） | **日常施工总台账**，每做完一条勾一条 | 按天执行 |

---

## 3. 最低硬件基准与资源总预算（MacBook Pro M1 Pro 16+512）

本方案把 **MacBook Pro 14"/16" M1 Pro（16GB 统一内存 + 512GB SSD，macOS Apple Silicon `arm64`）** 定为硬性下限验证环境。只要你的电脑不低于这个配置，就能完整走完所有开发、调试、打包流程：

| 资源项 | 预算上限 | 说明与防爆盘策略 |
| :--- | :--- | :--- |
| **开发工具链总磁盘** | **约 28 GB ~ 35 GB** | Unity Hub + Unity 6 LTS (~11GB) + Xcode Command Line Tools (~2.5GB，**切勿安装 35GB 完整版 Xcode**) + Blender LTS (~0.9GB) + VS Code & .NET SDK (~2GB) + 仓库与 Unity `Library/` 缓存 (~10–15GB) |
| **16GB 统一内存分配** | **运行时留足 2.5GB 安全余量** | macOS 系统 (~4.5GB) + Unity 6 Editor (~4.5GB) + VS Code & 终端 (~2.0GB) + 浏览器/文档 (~2.5GB)。**不在本地部署 24GB 显存需求的 AI 3D 大模型** |
| **3D 客户端运行指标** | **1080p 60 FPS / 内存 < 3 GB** | 独立包运行时内存控制 < 3GB，Draw Calls < 200，场上单只英雄级怪兽 ≤ 25,000 三角面，贴图上限 1024×1024 ASTC/DXT 压缩 |
| **前期资金预算** | **¥0 起（可选 ¥500~¥3,000）** | Phase 0~1 全程使用免费开源软件与 CC0 3D 资源（¥0）；Phase 3 引入独创高精怪兽时可使用云端 AI 3D 免费额度或按小时租卡 |

---

## 4. 最终收敛技术栈总表（附 5 大核心修正对照）

相比原调研对话中的初步草稿，我们在查验上游源码与 macOS Apple Silicon 实情后做了以下 **5 项关键修正**：

| 模块 | 原调研草案 | **Duelverse 最终实操方案（修正后）** | 为什么必须这样改？ |
| :--- | :--- | :--- | :--- |
| **规则引擎编译与加载** | `OCGCore.dll`（Windows 视角） | `edo9300/ygopro-core` v11.0 + **Premake5 编译 `libocgcore.dylib` (`arm64`) + `codesign` 自签名** | 原方案没写 Premake5 构建链路和 macOS arm64 的 `MonoPInvokeCallback` / `GCHandle` 规范，M1 Pro 上直接加载 `.dll` 会直接报错崩溃 |
| **决斗协议版本** | 混提 MDPro3 / YGOProUnity 与 EDOPro | **严格锁定 `edo9300` v11.0 协议**（定长分帧、`uint32` count、`uint64` race/desc） | 老 YGOPro（Fluorohydride，如 YGOProUnity）使用 8-bit 协议且结构体布局不同，照抄其 C# 解包代码会内存错位 |
| **3D 怪兽 AI 生成** | 本地跑 TRELLIS.2（要求 24GB NVIDIA GPU） | **Phase 0–1 用 CC0 模型；Phase 2–3 用云端 API（混元 3D/Tripo/Replicate UniRig）+ M1 Pro 本地 Blender CLI 自动化质检** | 16GB 统一内存的 Mac M1 Pro 没有 CUDA，本地硬跑 24GB 模型必定 OOM 内存溢出卡死 |
| **版权与开源合规** | 仅提示注意游戏王 IP，未配开源卡池 | **内置 100% 原创开源 24 卡包《星界起源》 + BYOC 外挂卡包加载 + `IDuelEngineAdapter` 抽象层** | 既保证仓库克隆即可合法运行不侵权，又明确标注 `edo9300/ygopro-core` 为 **AGPL-3.0-or-later**（而非 MIT） |
| **IDE 与构建环境** | 默认 Windows 开发习惯 | **VS Code + C# Dev Kit + .NET 8/9 SDK (`osx-arm64`) + `xcode-select --install`** | 比完整版 Xcode 省出 32GB 固态空间，对 16GB 内存更加友好 |

---

## 5. 从 0 到 1 实施路线图（24 周渐进式闭环）

```mermaid
flowchart LR
    P0["Phase 0: 环境通电与三项 PoC<br/>(第1-3周: dylib + C#控制台 + 1只3D演出)"] --> P1["Phase 1: 纯逻辑引擎闭环<br/>(第4-7周: 协议解包 + 24张原创卡 + 100局单测)"]
    P1 --> P2["Phase 2: 3D决斗场可玩版<br/>(第8-12周: URP盘面 + 交互 + 完整打完1局)"]
    P2 --> P3["Phase 3: 电影演出与资产管线<br/>(第13-17周: 攻宣中断状态机 + Blender CLI)"]
    P3 --> P4["Phase 4: 卡组/回放/WindBot<br/>(第18-21周: 卡组编辑 + .dvr回放 + BYOC卡包)"]
    P4 --> P5["Phase 5: 联机与开源发版<br/>(第22-24周: Go网关 + DuelWorker + 60FPS调优)"]
```

---

## 6. 开源合规与版权红线声明

1. **规则引擎与脚本许可证**：`edo9300/ygopro-core`（OCGCore）与 `ProjectIgnis/CardScripts` 采用 **GNU Affero General Public License v3.0 or later (AGPL-3.0-or-later)**。若项目直接分发或通过网络服务向用户提供基于该引擎的对战功能，需履行 AGPL-3.0 源码公开义务（如需商业闭源，详见 [01-research-and-adr.md](docs/01-research-and-adr.md) 中的 `IDuelEngineAdapter` 替换方案）。
2. **严禁打包受版权保护的第三方资产**：本开源仓库**绝不包含**任何 Konami 官方卡牌卡图、Master Duel 抽取模型/贴图/音效或任何闭源商业游戏资源。
3. **内置演示内容完全原创**：内置《星界起源 / Astral Genesis》24 张卡牌数据、Lua 效果脚本及搭配 CC0 3D 资产均可供任何开发者自由学习、修改和再分发。

---

## 7. 现在从哪里开始？（小白第一天行动指南）

1. 打开 [docs/01-research-and-adr.md](docs/01-research-and-adr.md) 花 20 分钟搞懂技术底座与避坑原理。
2. 翻开 [docs/04-micro-implementation-engine.md](docs/04-micro-implementation-engine.md) 第 4.1 节，在你的 MacBook M1 Pro 上安装工具链。
3. 打开 [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md)，从 **`T-0.1`** 开始，一步一个脚印把第一块里程碑敲出来！

## 8. 从 Clean Clone 构建与验证

以下步骤以 Apple Silicon macOS 为构建主机。Unity 必须安装 **6000.3.30f1**、**Mac Build Support (Mono/IL2CPP)** 和 **Windows Build Support (Mono)**。仓库锁定两个 Git 子模块，因此首次克隆必须递归拉取。

```sh
# 第一次准备开发机
brew install premake mingw-w64 python@3.12
xcode-select --install
~/.unity/bin/unity preflight

# 从全新目录取得完整源码
git clone --recurse-submodules <repository-url> Duelverse-clean
cd Duelverse-clean
tools/check_env_macos.sh
```

`.NET 8 SDK`、Go 1.24+、Unity CLI 与 Unity 6000.3.30f1 应先由各自主安装器安装。`.NET` 和 Go 各自只用于对应项目，不要求把 Unity Editor 加入 `PATH`。

先构建本机原生决斗内核与两个自包含 worker，再运行源码层回归：

```sh
tools/build_ocgcore_macos.sh
tools/build_windbot_macos.sh
tools/build_duel_worker_macos.sh
dotnet test engine/Duelverse.sln
(
  cd server
  go test -race ./...
  go vet ./...
)
```

构建正式 macOS Apple Silicon 玩家包：

```sh
export DUELVERSE_PLAYER_TARGET=macos-arm64
export DUELVERSE_PLAYER_OUTPUT="$PWD/client/UnityProject/Builds/release-macos-arm64/Duelverse.app"
~/.unity/bin/unity build client/UnityProject \
  --target StandaloneOSX \
  --execute-method DuelversePlayerBuilder.Build \
  --output "$DUELVERSE_PLAYER_OUTPUT" \
  --allow-dirty-build \
  --no-provenance \
  --timeout 1800
```

跨主机构建 Windows x64 原生模块和 worker：

```sh
tools/build_ocgcore_windows.sh
tools/build_windbot_windows.sh
tools/build_duel_worker_windows.sh
export DUELVERSE_PLAYER_TARGET=windows-x64
export DUELVERSE_PLAYER_OUTPUT="$PWD/client/UnityProject/Builds/release-windows-x64/Duelverse.exe"
~/.unity/bin/unity build client/UnityProject \
  --target StandaloneWindows64 \
  --execute-method DuelversePlayerBuilder.Build \
  --output "$DUELVERSE_PLAYER_OUTPUT" \
  --allow-dirty-build \
  --no-provenance \
  --timeout 1800
```

Player Builder 使用非 Development 模式。macOS 包会运行 `lipo -thin arm64` 与 ad-hoc `codesign --verify --deep --strict`；Windows 包会附带 `UnityPlayer.dll`、`ocgcore.dll` 和 `sqlite3.dll`。正式构建完成后应检查：

```sh
lipo -archs "client/UnityProject/Builds/release-macos-arm64/Duelverse.app/Contents/MacOS/Duelverse"
codesign --verify --deep --strict client/UnityProject/Builds/release-macos-arm64/Duelverse.app
file client/UnityProject/Builds/release-windows-x64/Duelverse.exe
file client/UnityProject/Builds/release-windows-x64/ocgcore.dll
file client/UnityProject/Builds/release-windows-x64/sqlite3.dll
```

在线服务在单独终端启动：

```sh
(
  cd server
  go run ./cmd/gateway
)
```

Asset pipeline 仍按 [docs/05-micro-implementation-3d-presentation.md](docs/05-micro-implementation-3d-presentation.md) 使用 Blender CLI 执行。生成目录、Unity `Library/`、原生 DLL/Dylib、worker publish 与本机玩家包均由 `.gitignore` 排除，不能作为 Clean Clone 的隐式依赖。
