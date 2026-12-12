# 第六章：质量保障、M1 Pro 性能红线与全阶段验收标准

> **写给小白的话**：  
> 开发游戏最忌讳"感觉好像能跑了就往下写"。**每一关不打勾过关，千万别进下一关！**  
> 这一章告诉你：怎么在不动手点鼠标的情况下，靠一条终端命令在 3 秒内查出 100 局决斗有没有死锁、画面在 MacBook M1 Pro 上达不达标、每个 Phase 做完到底要验收什么才算真正过关。

---

## 6.1 四层自动化测试金字塔

| 测试层级 | 运行位置与工具 | 执行耗时 | 覆盖目标与怎么验证 |
| :--- | :--- | :---: | :--- |
| **L1：纯 C# 单元与协议测试** | 终端运行 `dotnet test` (NUnit) | **< 2 秒** | 逐字节校验 `OcgMessageFramer` 帧分割、10 字节 `LocInfoDto` 解析、`MSG_SELECT_BATTLECMD` 的 `uint8 sequence`、P/Invoke `cardReaderDone` 无内存泄漏、信息迷雾过滤 |
| **L2：规则与 EDOPro 对照黄金测试** | `dotnet test` + 固定 Seed 对局脚本 | **< 5 秒** | 24 张原创卡逐卡核心效果断言；特定脚本在相同 Seed 与操作序列下与同版本 EDOPro / OCGCore 输出 **LP 与盘面哈希完全一致** |
| **L3：无人值守百局高压随机对局** | `HeuristicDuelBot` vs `HeuristicDuelBot` | **< 15 秒** | 连续模拟 100 局（含随机插入 `ForceSkipNow()` 状态校验），**必须 0 崩溃、0 `MSG_RETRY` 死循环、0 回合超限卡死**，且演出快进后的视觉盘面与权威快照 **100% 相等** |
| **L4：Unity PlayMode 端到端冒烟测试** | Unity Test Runner (`PlayMode`) | **< 60 秒** | 自动启动决斗场景 → 召唤 `90000001` 星辉剑龙 → 触发攻击宣言与 `90000021` 陷阱打断 → 验证粒子挂载点与无 Console Error |

---

## 6.2 MacBook Pro M1 Pro (16GB + 512GB) 量化性能基准与红线

在 **MacBook Pro M1 Pro (16GB RAM + 512GB SSD，macOS 原生 ARM64)** 实机测量以下指标：

| 验收指标 | 硬性及格线（Must Pass） | 推荐优秀线 | 测量工具与方法 |
| :--- | :--- | :--- | :--- |
| **独立客户端帧率（1080p）** | **平均 ≥ 60 FPS**（1% Low ≥ 45 FPS） | 全程稳定 60 FPS | Build 独立 `.app` 运行 1080p，使用 Unity Profiler / Metal HUD (`MTL_HUD_ENABLED=1`) 实测 |
| **单帧 CPU+GPU 耗时** | **≤ 16.6 ms**（含粒子大招爆发瞬间） | ≤ 12.0 ms | Unity Profiler -> Timeline View（开启 Deep Profile 只在排查时用） |
| **战场同屏 Draw Calls / Batches** | **≤ 200 Batches**（开 SRP Batcher） | ≤ 120 Batches | Unity Game 窗口 `Stats` 面板 & Frame Debugger |
| **客户端运行时总内存** | **≤ 3.0 GB** | ≤ 2.2 GB | macOS「活动监视器 (Activity Monitor)」查看进程 `Memory` 列 |
| **连续 10 局内存泄漏检查** | 退回大厅释放后，内存增长 **≤ +150 MB** | 回到基线 ±50 MB | 打完第 1 局与第 10 局退回大厅后分别记录占用对比（校验 `Addressables.Release` 与 `OCG_DestroyDuel` 生效） |
| **Unity Editor 常驻内存** | **≤ 8.0 GB**（防止 16GB 电脑交换卡死） | ≤ 6.0 GB | 活动监视器检查运行 Editor + PlayMode 时 `Memory Pressure` 维持绿色 |
| **全工程工具链磁盘占用** | **≤ 35 GB**（含 `Library/` 缓存） | ≤ 28 GB | `du -sh ~/dev/projects/Duelverse` + 工具体积统计 |
| **Blender 单模型自动清洗耗时** | **≤ 15 秒 / 只** | ≤ 5 秒 / 只 | 运行 `process_monster.py` 计时输出 |

> **小技巧：在 Mac 上一键开启苹果官方 Metal 性能悬浮窗（不装任何额外插件）**：  
> `MTL_HUD_ENABLED=1 open client/UnityProject/Builds/release-macos-arm64/Duelverse.app` —— 屏幕右上角会直接显示实时 FPS、帧耗时和 GPU 占用！

---

## 6.3 Phase 0 ~ Phase 5 逐阶段 Gate 准出标准（必须打勾放行）

### Phase 0 Gate（技术可行性 PoC 准出）
- [x] **P0-G1**：`tools/check_env_macos.sh` 全绿通过，硬盘剩余空间 ≥ 40GB。
- [x] **P0-G2**：`libocgcore.dylib` 编译成功，`lipo -info` 显示 `arm64`，`codesign --verify` 通过。
- [x] **P0-G3**：纯 C# 控制台成功跑通 1 回合闭环（`OCG_CreateDuel` → 抽 5 张 → 召唤怪兽 → 攻击扣血 → `OCG_DestroyDuel` 零报错、无泄漏）。
- [x] **P0-G4**：Unity 6 LTS 空工程导入 1 只 CC0 怪兽模型，通过 Timeline + Cinemachine + URP VFX Graph 播完 1 次 3 秒召唤与必杀演出，在 1080p 达到 60 FPS。

### Phase 1 Gate（纯逻辑引擎与协议闭环准出）
- [x] **P1-G1**：`Duelverse.Core` / `Protocol` / `EngineAdapter` 完全零 `UnityEngine` 引用，`dotnet build` 0 警告报错。
- [x] **P1-G2**：24 张《星界起源》原创卡 SQLite 与 Lua 脚本全部通过单卡机制单元测试。
- [x] **P1-G3**：`HeuristicDuelBot` 跑完 **100 局连续自动化对抗**，0 崩溃、0 死锁、0 内存泄漏。
- [x] **P1-G4**：`QueryAuthoritativeSnapshot(viewerTeam)` 单元测试证明**对手手牌与盖放卡 `code == 0`**。

### Phase 2 Gate（3D 决斗场完整可玩准出）
- [x] **P2-G1**：能够从主大厅点 2 下进入 3D 决斗盘，完整与 AI 打完一局直到 `MSG_WIN` 弹出胜负面板。
- [x] **P2-G2**：手牌悬停、高亮合法操作牌、点格召唤、攻守切换、战斗箭头指示、连锁响应弹窗 100% 可靠工作。
- [x] **P2-G3**：场上同时出现 Tier 1 / Tier 2 3D 怪兽与 Tier 3 全息卡，且鼠标移过墓地/除外可正常弹窗查看卡牌详情。

### Phase 3 Gate（电影级演出与资产管线准出）
- [x] **P3-G1**：验证核心矛盾场景——星辉剑龙攻击宣言进入 `ChargeHold` 蓄力，对手发动 `90000021` 星界雷击陷阱后，**蓄力立即中断、能量消散、攻击怪兽破碎送墓**。
- [x] **P3-G2**：支持 `1x` / `2x` / `极速` 三档切换及 `Space` 一键跳过，连续 50 次在动画播到一半按跳过，**跳过后血量与盘面状态 100% 匹配权威快照**。
- [x] **P3-G3**：新增 1 只怪兽与对应演出 JSON 后，**不修改一行 C# 核心代码**即可在游戏中正常登场并播放新必杀。
- [x] **P3-G4**：`process_monster.py` 成功将测试模型处理并生成 `passed: true` 的校验 JSON。

### Phase 4 Gate（周边功能闭环准出）
- [x] **P4-G1**：卡组构筑器可新建、编辑、校验同名卡上限并保存至 `duelverse.db`。
- [x] **P4-G2**：每局自动生成 `.dvr` 回放文件，在回放剧场重放相同对局时最终 LP 与回合数与原局 **100% 相同**。
- [x] **P4-G3**：放入测试外挂卡包到 `content/user_packs/`，重启客户端即可识别并使用新卡。
- [x] **P4-G4**：3D 怪兽实验室可独立点播所有动作、打开挂点线框辅助线预览。

### Phase 5 Gate（联机与开源发版准出）
- [x] **P5-G1**：两个独立客户端窗口通过本地/测试 Go WebSocket Gateway 匹配开打并完成整局。
- [x] **P5-G2**：对局中途直接杀掉客户端 A 进程并重启重连，能恢复全部公开盘面与当前操作窗口。
- [x] **P5-G3**：抓包检测发给客户端 A 的 WebSocket 二进制流，确认**绝不含有**客户端 B 未公开手牌或盖卡的 ID。
- [x] **P5-G4**：macOS Standalone `.app` 实机 1080p 满足本文 6.2 节全部 M1 Pro 性能红线。

---

## 6.4 开源发版与合规自检清单

- [x] 根目录已包含正确许可证文件（`LICENSE` 声明 AGPL-3.0-or-later，如核心依赖 `edo9300/ygopro-core`）及 `THIRD_PARTY_NOTICES.md` 列出所有上游版权归属。
- [x] 仓库全盘扫描未包含任何 Konami 卡图、Master Duel 拆包资源或闭源商用音效/贴图。
- [x] `.gitignore` 正确排除了 `client/UnityProject/Library/`、`Temp/`、`Obj/`、`Builds/`、`content/user_packs/` 与大型临时模型文件。
- [x] Clean Clone 测试：把仓库克隆到一个全新临时目录，仅执行本仓库 `README.md` 与 `docs/07-implementation-todolist.md` 步骤即可 100% 跑通。

> **T9 二轮整改复验（2026-12-12 最终）**：二轮审计 19 项问题已全部闭环，`R2-CHK-01` ~ `R2-CHK-08` 全绿。`.NET` 测试 **138/138** 通过，Go `vet` 与 `test -race` 通过；Unity PlayMode 覆盖图鉴、构筑器、HUD、视觉盘、回放、大厅、Addressables、音频、VFX、Toon 与联机生命周期。macOS 10 局实测 **301.32 FPS / 1% Low 91.94 / Batches 166 / 峰值约 595 MiB / 十局增长 8.36 MiB / Error 0 / Warning 0**，见 [t9-performance.json](validation/t9-performance.json)。Windows x64 当前包经 **Linux amd64 + Wine 9.0** 实跑完整本地 OCGCore 对局，大厅与决斗盘中文清晰可读；真双进程联机与 `kill -9` 重连由两份正式 macOS Player 打满一局验证（`resumed=1`、`last-sequence=184`），取消匹配与杀 Gateway 的中文断线提示由 `-remoteLifecycleCheck` 实测。本机无原生 Windows 真机，原生 Windows 双端联机仍未执行，详见 [t9-release-gate.md](validation/t9-release-gate.md)。
> **R3 三轮整改复验（2026-12-12）**：三轮审计的 4 项 P0、6 项 P1、4 项 P2 已完成源码整改；当前工作区 `.NET` **139/139**、Go `vet`/`-race`、Unity 图鉴/构筑/HUD/战场/VFX/Toon/回放/音频门禁全绿。逐项证据与最终放行前置条件见 [r3-remediation-gate.md](validation/r3-remediation-gate.md)。双端正式包仍须在干净提交后重建并复跑包内/Wine 门禁，旧 T9 包不作为 R3 放行依据。
