# 第六章：质量保障、移动端性能与资源红线及全阶段验收标准

> **写给小白的话**：  
> 移动端比 PC 更娇贵：**内存超过 512 MB 随时可能被 Android 系统后台查杀，CPU 常态破 20% 手机十分钟就开始发烫降帧，安装包+数据突破 1 GB 玩家根本不愿留在手机上**。  
> 这一章定义完整的五层测试金字塔、Android 实机量化红线、Phase 0–5 已验证跨平台底座状态，以及专属于移动端发布的 **`Phase M Gate`** 准出清单。详细可执行测试数据标准请配合 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md) 使用。

---

## 6.1 五层自动化测试与真机遥测金字塔

| 测试层级 | 运行位置与工具 | 执行耗时 | 覆盖目标与验证内容 |
| :--- | :--- | :---: | :--- |
| **L1：纯 C# 单元与协议测试** | M1 Pro 运行 `dotnet test engine/Duelverse.sln` | **< 2 秒** | 逐字节校验 v11.0 分帧、10 字节 `LocInfoDto`、P/Invoke `cardReaderDone` 无泄漏、信息迷雾过滤、以及新增 **`Duelverse.WindBotCore` 进程内 AI** 与 **`DiskQuotaGuard`** 单测 |
| **L2：规则与百局对抗回归** | `dotnet test` + `HeuristicDuelBot` / `WindBotCore` | **< 15 秒** | 24 张原创卡逐卡断言；百局随机 Seed 自动对局 0 崩溃、0 `MSG_RETRY` 死循环 |
| **L3：Go 联机与权限隔离测试** | `cd server && go vet ./... && go test -race ./...` | **< 5 秒** | 房间匹配、256 帧断线补发、`viewerTeam` 信息迷雾脱敏、并发安全 |
| **L4：Unity PlayMode 冒烟（触控与低耗）** | Unity Test Runner (`Android` / `Editor` 模拟分辨率) | **< 60 秒** | `SafeAreaFitter` 挖孔适配、全触控（无鼠标/键盘输入）流程、池化 Shuriken VFX、30/60 FPS 与 `OnDemandRendering` |
| **L5：Android 真机 ADB 遥测与长稳** | `tools/verify_android_adb.sh` 连接真实 Android 手机 | **3~30 分钟** | 实测 `dumpsys meminfo` (PSS ≤ 512 MB)、`top -b` (归一化 CPU ≤ 20%)、磁盘占盘 (`≤ 1 GB`)、`readelf` 16KB 页对齐与 30 分钟散热 |

---

## 6.2 Android 手机端量化资源与性能红线（Hard Must-Pass Budgets）

在**基准中端机（高通骁龙 778G 同级 / 6GB RAM / Android 11–15 / `arm64-v8a` / 20:9 挖孔横屏）**上，经 `adb` 独立采集以下全部指标，**任意一项超标即判定当次发版构建失败**：

| 验收指标 | 硬性及格红线（Must Pass） | 推荐优秀目标 | `adb` 权威测量工具与公式 |
| :--- | :--- | :--- | :--- |
| **整机运行内存 (Total PSS)** | **≤ 512 MB (524,288 KB)** | **320–400 MB**（峰值 ≤ 460 MB） | `adb shell dumpsys meminfo com.duelverse.game` 读取 `TOTAL PSS`（决斗爆发峰值、图鉴进出后） |
| **10 局连续对局内存增长** | 第 10 局退大厅相比第 1 局增长 **≤ +30 MB** | ≤ +15 MB | 验证 `Addressables.Release`、池化 VFX 归还与 `UnloadUnusedAssets` 生效 |
| **CPU 占用（8 核归一化）** | 60s 均值 **≤ 20.0%**；单核心尖峰不长期卡死 | 静止 ≤ 6%；局中 **10%–15%** | `adb shell top -b -n 60 -d 1 -p <pid>` 读取 `%CPU / 核心数(8)`，核对 `dumpsys cpuinfo` |
| **切后台/息屏驻留功耗** | 退后台 3 秒后归一化 CPU **≤ 1.0%** | ≤ 0.3% | `OnApplicationPause(true)` 停渲染并暂停心跳 |
| **总磁盘占用（含包体+数据+BYOC）** | **≤ 1,024 MB (1 GB)** | 装机+日常运行 **≤ 350 MB** | APK ≤ 80 MB；`pm path` + `du -sh /sdcard/Android/data/...` + `/data/user/0/...`；BYOC 配额锁死 ≤ 512 MB |
| **帧率与稳定性（省电默认档）** | 30 FPS 档平均 ≥ 29 FPS（1% Low ≥ 25） | 全程满 30 FPS；切换 60 FPS 档 ≥ 55 FPS | `adb shell dumpsys gfxinfo com.duelverse.game framestats`，`Janky frames < 3%` |
| **战场同屏 Draw Calls / Batches** | **≤ 90 Batches** | 45–75 Batches | Unity Profiler / Frame Debugger（开启 SRP Batcher 与 Discard） |
| **冷启动、ANR 与温控** | 首启解压+进大厅 **≤ 5.0 秒**；0 ANR/Crash；30 分钟电池 **≤ 42°C** | 冷启 ≤ 3.5 秒；≤ 39.5°C | `adb logcat`、`am start -W`、`adb shell dumpsys battery` |

### 6.2.1 个人开发主机简明预算（MacBook Pro M1 Pro 16+512）
- M1 Pro 主机继续严守：**不安装 35GB 完整版 Xcode**（只装 Command Line Tools + Unity Android Build Support SDK/NDK + `adb`），工具链总盘占用 ≤ 38 GB，Blender 单模型减面耗时 ≤ 15 秒。

---

## 6.3 全阶段 Gate 准出标准

### Phase 0 ~ Phase 5（跨平台规则、表现与联机底座 —— 已验收闭环）

> 说明：以下 `P0-G1` ~ `P5-G4` 是在 `9ebf6bc` 基线上已完成的底层引擎、纯 C# 协议、3D 演出状态机、全套功能与 Go 联机底座验收记录，**构成移动端 100% 功能复用的底层基石**。

#### Phase 0 Gate（技术可行性 PoC 准出）
- [x] **P0-G1**：轻量开发环境工具链全绿（不装 35GB Xcode），可用空间 ≥ 40GB。
- [x] **P0-G2**：`edo9300/ygopro-core` v11.0 源码原生编译签名通过。
- [x] **P0-G3**：纯 C# P/Invoke 控制台跑通创建对局、抽牌、召唤、攻击与销毁（无 `setcodes` 泄漏）。
- [x] **P0-G4**：Unity 6 LTS 验证 3D 怪兽召唤与必杀演出流畅运转。

#### Phase 1 Gate（纯逻辑引擎与协议闭环准出）
- [x] **P1-G1**：`Duelverse.Core` / `Protocol` / `EngineAdapter` 零 `UnityEngine` 引用，`dotnet test` 139+ 项全绿。
- [x] **P1-G2**：24 张《星界起源》原创卡 SQLite（0 `NULL`）与 Lua 脚本单测全部通过。
- [x] **P1-G3**：`HeuristicDuelBot` 百局自动化对抗 0 崩溃、0 死锁。
- [x] **P1-G4**：`QueryAuthoritativeSnapshot(viewerTeam)` 验证对手手牌与盖卡 `code == 0`。

#### Phase 2 ~ Phase 4 Gate（完整单机玩法、演出状态机与生态工具 —— 100% 复用底座）
- [x] **P2-G1 ~ G3**：大厅→3D 决斗盘完整打完一局、手牌/格位/攻击箭头/连锁/HUD 完整联动。
- [x] **P3-G1 ~ G4**：攻宣 `ChargeHold` 被 `90000021` 连锁中断消散、三档倍速与 50 次跳过一致对齐、JSON 数据驱动与 Blender CLI 通过。
- [x] **P4-G1 ~ G4**：卡组构筑器（`duelverse.db`/`.ydk`）、`.dvr` 确定性回放剧场、BYOC 外挂卡包、3D 怪兽图鉴、`WindBot-Ignite` 高智商 AI 全部打通。

#### Phase 5 Gate（联机与迷雾底座）
- [x] **P5-G1 ~ G3**：Go WebSocket Gateway + `DuelWorker` 匹配、断线重连恢复与 `viewerTeam` 抓包信息迷雾全通。

---

### Phase M Gate（PC → Android 移动端迁移与极限资源准出标准 · 必检放行）

> 只有在干净 Git 提交上完成本阶段全部 Gate 并经 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md) 全部 52 条用例复验后，**Duelverse 移动版才具备正式签发 Release APK/AAB 资格**：

- [ ] **M-G1（原生与包体合法性）**：Android `arm64-v8a` 的 `libocgcore.so` 与 `libsqlite3.so` 完成编译与 16KB ELF 页对齐校验；APK 中彻底移除 `.NET 8` 运行时与 `PoC/` 测试资产，**APK ≤ 80 MB**（AAB ≤ 65 MB）。
- [ ] **M-G2（进程内 AI 与热解压）**：`Duelverse.WindBotCore` 在 Android IL2CPP 真机同进程内完成完整人机对局（0 `Process.Start` 调用）；APK 首启异步解压 `content-bundle.zip` 成功写入并可修改 `duelverse_user.db`；SAF BYOC 与回放严格受 **≤ 512 MB 硬配额拦截**。
- [ ] **M-G3（100% 触控交互与全屏适配）**：在 16:9 / 20:9 挖孔屏 / 21:9 全面屏上，6 大界面均通过 `SafeAreaFitter` 不被刘海与手势条遮挡；无鼠标键盘依赖下 100% 跑通构筑、图鉴双指缩放、战斗单指拖拽攻击（防指遮挡）、长按查详图、三档触控调速跳过与 3D 回放。
- [ ] **M-G4（内存极限红线 ≤ 512 MB）**：中端 Android 真机实测大厅、构筑器、图鉴、高潮战斗爆发 **Total PSS 均 ≤ 512 MB**（峰值 ≤ 460 MB），10 局连续对局返回大厅后增长 **≤ +30 MB**，低内存 `OnLowMemory` 响应正常。
- [ ] **M-G5（CPU 与功耗极限红线 ≤ 20%）**：30 FPS 默认省电档下，60s 持续对局 8 核归一化 **CPU 均值 ≤ 20%**（静止 ≤ 6%，对局 10%–15%，退后台 ≤ 1%），30 分钟持续对战电池温度 **≤ 42°C**，无 ANR 或散热雪崩。
- [ ] **M-G6（磁盘 ≤ 1 GB 与真机联机）**：装机 + 运行 + 缓存 **总占用 ≤ 1 GB**；真机手机在 15s/60s 切后台与 Wi-Fi ↔ 5G 切换后联机对局 100% 无损续盘，信息迷雾零泄露。

---

## 6.4 移动端开源发版与合规自检清单

- [ ] 根目录及 APK 内部 `notices/` 完整包含 `LICENSE`（AGPL-3.0-or-later）、`THIRD_PARTY_NOTICES.md`、`ocgcore`、`WindBot-Ignite`、SQLite（Public Domain）与可选字体 SIL OFL 1.1 文本。
- [ ] APK/AAB 二进制扫描（`unzip -l`）确认**无任何 `.NET 8` 独立运行时、无 `PoC/` 资产、无 `*_DoNotShip` / `.log` 垃圾**。
- [ ] 全部 `lib/arm64-v8a/*.so` 经 `llvm-readelf -l` 确认 `Align = 0x4000`（16KB 页对齐），满足 Android 15+ 强校验。
- [ ] 从 Clean Clone 在 M1 Pro 开发机按 `README.md` 步骤可无报错编出并通过真机 `verify_android_adb.sh`。
