# 第十章：T9 二轮整改后三轮实机开盒复验审计与终极优化方案（PC 历史基线归档）

> [!NOTE]
> **历史阶段归档与移动端战略转向说明（2026-12-12）**：
> 本章记录的是项目转入移动端前夕对 T9 PC 双端包进行的第三轮开盒复验，章中所列 14 项问题后续已于提交 `68535c8` / `2ea6e57` / `9ebf6bc` 在源码中逐项修复（`139/139` `.NET`、Go `-race` 与全套 PlayMode 门禁通过，详见 [r3-remediation-gate.md](validation/r3-remediation-gate.md)）。
> **当前项目已正式转向以移动端（Android 首发）作为最终交付载体**，所有已沉淀的跨平台规则、协议、演出与联机能力将 100% 复用于移动端改造，执行标准切换至 **RAM ≤ 512 MB、CPU ≤ 20%、Disk ≤ 1 GB**；请直接对照 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 与 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md) 推进手机端迁移与验证。

> **文档定位**：
> 本文档针对团队基于 [09-remediation-acceptance-audit.md](09-remediation-acceptance-audit.md) 提出的 19 项问题完成 T9 整改并出具 [t9-release-gate.md](validation/t9-release-gate.md)（宣称 `19/19` 闭环、`R2-CHK-01` ~ `R2-CHK-08` 全部通过）后的**当前工作区与双端发布包**，开展**第三轮独立实机开盒复验**。
> 复验严格对照最初立项基准（仅安装 Apple Command Line Tools 轻量工具链，严禁 35GB 完整版 Xcode；最低 M1 Pro 16+512 门槛；对标魂师对决级 3D 召唤与必杀演出），**实际启动正式打包的 `Duelverse.app` 并执行图形化 Unity 6 PlayMode 全链路实拍与逐行源码审计**。
> 历史一轮（`22bdba7`）与二轮（`ae76dc9`）审计文档分别完整保留于 [08-acceptance-audit-and-remediation.md](08-acceptance-audit-and-remediation.md) 与 [09-remediation-acceptance-audit.md](09-remediation-acceptance-audit.md)，本轮**未修改任何业务源码与旧文档**。

> **三轮总结论（2026-12-12 独立开盒复验）：有条件不通过（Conditional Reject —— 距离正式发布仅差临门一脚）**。
> 客观肯定：**T9 整改在 4 大根基维度取得决定性突破，19 项中已有 11 项彻底闭环** —— ① Windows/Wine 全屏无字已由内置 SIL OFL `Noto Sans SC` 彻底攻克并打通本地 OCGCore 对局；② `AudioTrackExecutor` 彻底摆脱 440Hz 单调蜂鸣并消除首尾爆音；③ 3D 回放泄露 `Canvas` 与图鉴返大厅龙体缩小 1/3 已根治；④ M1 Pro 10 局压测保持 **301.32 FPS / 1% Low 91.94 / 最大 Batches 166 / 整仓仅 5.7 GiB / 0 Error 0 Warning**。
> 然而，**一旦真正打开游戏并逐屏操作与检视像素，仍暴露出 4 项 P0 阻断缺陷（其中 3 项是 T9 整改新引入的高显性视觉/交互回归！）、6 项 P1 严重功能/联机/架构缺口、4 项 P2 合规与验证盲区（共计 14 项）**：
> 1. **`R3-P0-01`**：3D 怪兽图鉴左侧 **6 枚怪兽目录按钮全部变成无字空白蓝框**，墓地/除外浏览器列表行文字同样是 **0 像素宽度空白**；
> 2. **`R3-P0-02`**：新写的 `Duelverse_ToonLit.shader` 在怪兽存活状态（`_Dissolve == 0`）**缺少溶解门控**，导致大厅、图鉴与决斗盘所有活体怪兽身上布满发光橙色/薄荷白“灼烧病毒斑”；
> 3. **`R3-P0-03`**：核心必杀 `EnergyBeam` 虽连成直线，却呈**断裂竖条“条形码”加黑边脏晕伪影**，暴露参数 `BeamLength` 空悬未连线，且图鉴里圣盾卫士、噬魂猎犬等模型**必杀光束从脊背倒穿射出**；
> 4. **`R3-P0-04`**：新上线的 3D 回放控制栏底条**直接切过 `己方 LP 8000` 并压住全部 5 张己方手牌**，内部控件重叠高达 `160 px`、`自由摄影机` 按钮与操作提示叠字、`ESC` 退出自由视角不恢复观战机位。
> 以上 14 项问题的精确定位、根因、改造方案与验收标准详见第三章；按第四章聚焦冲刺排期约 **3.8 人天** 即可一次性安全收口放行。

---

## 第一章：三轮复验基线、独立重跑结果与 T9 整改真实核查

### 1.1 独立复验基线与重跑实测汇总（2026-12-12）

| 检查维度 | 2026-12-12 本轮独立重跑实测结果 | 真实定性 |
| :--- | :--- | :---: |
| **Git 工作区状态** | 基线为 `master` @ `ae76dc9`，工作区挂有 **88 个已修改/删除的跟踪文件 + 32 个未跟踪新文件**（T9 全量整改尚未提交）；`build-manifest.json` 因此误录干净基线 SHA | ⚠️ 未提交发版隐患（`R3-P1-06`） |
| **轻量工具链门槛** | 执行 [check_env_macos.sh](../tools/check_env_macos.sh) **16/16 项全绿**；仅装 Apple Command Line Tools + `clang++`（无 35GB Xcode）、Blender CLI 就绪、可用空间 **`273.7 GiB`** | ✅ 达标 |
| **整仓磁盘占用** | 整仓 **`5.7 GiB`**（`client/UnityProject` `4.3 GiB`，其中 `Library/` `3.9 GiB`、`Builds/` 仅 `422 MiB`：`release-macos-arm64` `222 MiB` + `release-windows-x64` `200 MiB`；`engine` `752 MiB`、`server` `199 MiB`、`content` `432 KiB`） | ✅ 优异 |
| **纯 C# 隔离与 `.NET` 测试** | `dotnet test engine/Duelverse.sln` **138/138 通过**（耗时 `2 s`，0 失败，1 项 `[Explicit]` 跳过）；`Duelverse.Core` / `Protocol` / `EngineAdapter` **0 处 `UnityEngine`/`UnityEditor` 引用** | ✅ 稳固 |
| **Go 联机服务端** | `cd server && go vet ./... && go test -race -count=1 ./...` 全部通过（`gateway 2.054s`、`proto 1.996s`）；`cards.cdb` 24 行、`str1..16` **0 个 `NULL`** | ✅ 稳固 |
| **程序集边界与文件体量** | Unity 侧保留 6 个 `.asmdef`（`Arena`/`VFX`/`Presentation`/`UI`/`App`/`PoC`）；自研 `.cs` 最长 [DuelWorkerSession.cs](../server/duel-worker/DuelWorkerSession.cs) 恰好 **400 行**（其余均 `< 400` 行） | ✅ 守住红线 |
| **双端发布产物校验** | `release-macos-arm64/Duelverse.app`：纯 `arm64`、`codesign --verify --deep --strict` 通过、`strings` 确认含 `UiFontProvider`/`ReplaySessionController`/`PlayerRemoteSmokeRunner`、内含 `StandaloneOSX` bundle、实跑 `-duelverseSmoke` 返回 `PASS decisions=128 winner=1`；`release-windows-x64` 含 `Duelverse.exe`/`ocgcore.dll`/`sqlite3.dll`（PE32+ x86-64）及 `StandaloneWindows64` bundle，无 `*_DoNotShip`/日志截图垃圾 | ⚠️ 包内嵌 `ae76dc9` 脏树 SHA，缺 `NotoSansSC-OFL.txt`（`R3-P1-06`/`P2-01`） |
| **M1 Pro 10 局性能数据** | 审阅 [t9-performance.json](validation/t9-performance.json)：10 局均 **`301.32 FPS`**、1% Low **`91.94 FPS`**、平均帧 `3.32 ms`、最大 Batches **`166`**、峰值进程内存 ~`595 MiB`、十局增长 `8.36 MiB`、热态 Mesh `18→18` / Material `101→101` / Font `2→2`、Addressables 句柄 `6 → 0`、0 Error / 0 Warning | ✅ 帧率资源达标 |
| **只读冷启动真实隔离复测** | 将 `Duelverse.app` 拷入 `/tmp` 并置 `chmod -R a-w`，以全新隔离 `HOME` 启动：macOS 正式包 `Application.persistentDataPath` 实为 `~/Library/Application Support/Duelverse/Duelverse`（非 `t9-release-gate.md` 所写 `com.duelverse.game`），而 `-duelverseSmoke` 从未调用 `OpenDeckBuilder()` 故该隔离测试实际未触发 `duelverse_user.db` 创建；经源码复核 [ContentCatalogService.cs#L58-L98](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs#L58-L98) 已改用只写流拷贝 + POSIX `chmod 0644` | ⚠️ `t9` 文档记录路径与脚本未真测写库，源码实现正确（`R3-P1-06`） |
| **Unity PlayMode 图形实测重跑** | 逐项重跑 `-audioPresentationCheck`、`-duelVfxGraphCheck`、`-toonShaderCheck`、`-monsterGalleryCheck`、`-deckBuilderCheck`、`-replayTheatreCheck`、`-duelHudCheck -visualBoardCheck`、`-attackPresentationCheck` **全部 `EXIT=0` PASS**；但**图形界面实时抓屏目视验收直接打脸了自动化绿灯** —— 揭出图鉴全白空白钮、Toon 活体亮斑、条形码黑边光束、3D 回放叠挡等 P0 缺陷 | ❌ 测试自动化存在盲区（`R3-P2-03`） |

### 1.2 T9 已验证必须严格保留的核心成果

在执行后续修复时，**严禁破坏以下已被三轮实测确认的高质量改造**：

1. **SIL OFL 跨平台字体与 Wine 实机闭环**：[UiFontProvider.cs](../client/UnityProject/Assets/Game/Arena/UiFontProvider.cs#L10-L64) 加载内置 [NotoSansSC-Regular.otf](../client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-Regular.otf)，[t9-windows-wine-lobby.png](validation/audit-r2/t9-windows-wine-lobby.png) 与 [t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png) 实拍证明 Wine/D3D11 下大厅、LP、手牌与按钮中文均清晰可读且完成 `148` 步本地决斗。
2. **`AudioTrackExecutor` 重构**：[PresentationTrackExecutors.cs#L185-L358](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L185-L358) 先查表确认时长再分配左右声道数组，按秒计算 ADSR 包络并对首尾 10ms 做 5ms 淡入淡出静音；`-audioPresentationCheck` 实测覆盖 `astral_burst`、`negation`、`summon_light` 且波形互异。
3. **3D 回放销毁隔离与构筑器主检查**：[ReplaySessionController.cs#L145-L155](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L145-L155) 补全 `OnDestroy()` 摧毁 `Replay Controls` Canvas 与 `FreeCameraController`；[ReplayTheatreUi.cs#L232-L245](../client/UnityProject/Assets/Game/UI/ReplayTheatreUi.cs#L232-L245) 在无回放时禁用 3D 入口防空选崩端；[DuelSessionManager.cs#L120-L129](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L120-L129) 友好兜底。
4. **大厅世界坐标舞台与卡组联动**：[LobbyMonsterPreview.cs#L28-L37](../client/UnityProject/Assets/Game/UI/LobbyMonsterPreview.cs#L28-L37) 将预览舞台移至 `y = -5000` 彻底根治图鉴返大厅缩成 `1/3` 问题；[DuelSessionManager.Lobby.cs#L37-L56](../client/UnityProject/Assets/Game/App/DuelSessionManager.Lobby.cs#L37-L56) 正确展示中文卡组名与王牌模型（切卡组可切换暗影魔导正面）。
5. **只读打包流式拷库与权限修复**：[ContentCatalogService.cs#L58-L98](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs#L58-L98) 放弃 `File.Copy`，使用只读打开+新写流创建并强制 `chmod(..., 0x1A4)`，彻底告别从只读包拷出的 `.db` 遗传 `0444` 只读属性的问题。
6. **真 Addressables 资源组、非阻塞联机队列与干净 `Builds/` 收尾**：`Duelverse Monsters.asset` 已注册 6 只核心怪兽，[DuelversePlayerBuilder.cs#L77-L84](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L77-L84) 先切换目标平台再 `BuildPlayerContent()`；[RemoteWebSocketAdapter.cs#L148-L184](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs#L148-L184) 与 [RemoteWebSocketAdapter.Connection.cs#L133-L158](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.Connection.cs#L133-L158) 将发送改为无锁异步队列，[ArenaVisuals.cs#L50-L70](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L50-L70) 补齐 Seat 1 相机镜像、`OnDestroy()` 资源回收、`runInBackground: 1`。

### 1.3 《第九章》19 项问题（`R2-*`）及 `R2-CHK-01`~`08` 真实复核表

| 二轮编号 | T9 自评状态 | 三轮独立开盒与源码复核真实结论 | 实情定性与对应三轮编号 |
| :--- | :---: | :--- | :--- |
| `R2-P0-01` | ✅ 已修复 | 迷雾防空集合与自定义卡组校验已补，**但 [DuelWorkerSession.cs#L242](../server/duel-worker/DuelWorkerSession.cs#L242) 残留 `!= 0xA` 精确相等误判且表侧变更位置未按事件位置判可见** | ⚠️ **留 1 处位掩码安全尾项** → `R3-P1-05` |
| `R2-P0-02` | ✅ 已修复 | `NotoSansSC-Regular.otf` + Wine 本地对局验证极佳！**但打包脚本漏拷 `NotoSansSC-OFL.txt` 进 `notices/`** | ✅ 核心已修复（补 1 合规文件 → `R3-P2-01`） |
| `R2-P0-03` | ✅ 已修复 | **Audio 已真修；但 VFX Graph 仍用 Alpha 混合、UV 横纵轴颠倒致“条形码+黑框”、`BeamLength` 空悬未连线、`SummonCircle_Light` 仅 18px，图鉴光束反向穿背** | ❌ **VFX 新回归未达标（P0）** → `R3-P0-03` |
| `R2-P0-04` | ✅ 已修复 | Canvas/控制器残留和空选崩溃已修！**但新 `Replay Controls` 底条压死己方 LP 与手牌、内部叠字 `160px`、`ESC` 不复位相机** | ⚠️ **功能上线但交互严重回归（P0）** → `R3-P0-04` |
| `R2-P0-05` | ✅ 已修复 | 流式拷库 + `chmod 0644` 源码正确 | ✅ **真通过**（文档测试路径需对齐 → `R3-P1-06`） |
| `R2-P0-06` | ✅ 已修复 | `Builds/` 仅剩标准 2 目录且无测试垃圾，**但基于未提交的 88 文件脏树打包，manifest 指向 `ae76dc9`** | ⚠️ **须先提交再出最终包** → `R3-P1-06` |
| `R2-P1-01` | ✅ 已修复 | 构筑器三栏水平重叠/HUD 详情框遮 LP 已修；**但“修图鉴”引入左侧 6 钮 0px 宽无字空白，“墓地行”同理空白，“清空”压列表 27px，速度文本裁剪，ReplayBar 全叠** | ❌ **新引入 P0 无字与 UI 遮挡** → `R3-P0-01` / `R3-P0-04` / `R3-P1-02` |
| `R2-P1-02` | ✅ 已修复 | 大厅缩成 1/3 与魔导正面已修；**但图鉴野狼/卫士/剑士默认朝向与目标点相反且 3D 舞台仍留在 `(0,0,0)` 穿透背景** | ⚠️ **部分修复** → `R3-P0-03` / `R3-P1-02` |
| `R2-P1-03` | ✅ 已修复 | 去除了 IMGUI 灰框；**但 Tier 3 卡面依旧为空白亮青板、底座是实心青塑料圆盘非光环、场地卡压盖 `除外 0`、仰角外背景仍死黑** | ❌ **战场观感仍未达标** → `R3-P1-03` |
| `R2-P1-04` | ✅ 已修复 | `Duelverse Monsters.asset` 已注册 6 资产；**但 `DuelArena.unity#L2017-L2029` 仍静态序列化 6 Prefab 导致双份打包，工厂 `OnDestroy` 误杀共享静态材质** | ⚠️ **场景双份包残留** → `R3-P1-04` |
| `R2-P1-05` | ✅ 已修复 | Seat 1 镜像、`runInBackground=1`、取消匹配与杀 Gateway 中文报错全通；**但局内瞬断即置 `Failed` 并在顶部永久亮红色“网络重连中…”条** | ⚠️ **断线重连提示卡死** → `R3-P1-01` |
| `R2-P1-06` | ✅ 已修复 | `Duelverse_ToonLit.shader` 补齐法线与溶解边缘；**但活体 `_Dissolve==0` 缺条件门控，导致全游戏活体怪兽满身发光灼烧斑** | ❌ **P0 高显性 Shader 回归** → `R3-P0-02` |
| `R2-P1-07` | ✅ 已修复 | `TrySubmitResponse` 改无锁异步发送队列 | ✅ **真通过** |
| `R2-P1-08` | ✅ 已修复 | `ArenaVisuals` 与 `UiFontProvider` 资源回收落地，热态 0 增长 | ✅ **真通过** |
| `R2-P2-01` | ✅ 已修复 | 已删除 3 张个人桌面整屏截图 | ✅ **真通过** |
| `R2-P2-02` | ✅ 已修复 | 现行 Gate 已统一仓库内路径，仅 `t9` 冷启动目录笔误需修 | ✅ **主体通过**（小修 → `R3-P1-06`） |
| `R2-P2-03` | ✅ 已修复 | 模板垃圾已删，`.gitignore` 已忽略 `link.xml` 与 `*.progress`；仅 3 个旧 `.progress` 仍在 Git 索引中 | ✅ **主体通过**（清理索引 → `R3-P2-04`） |
| `R2-P2-04` | ✅ 已修复 | 增强版 `verify_windows_wine.sh` 已跑通本地 OCGCore 对局与高对比文字校验 | ✅ **Wine 端已达标**（1280×800 LP 边距与真机待补 → `R3-P2-04`） |
| `R2-P2-05` | ✅ 已修复 | 对原有 6 盲区加了断言，**但新一轮修改暴露 5 类视觉/生命周期门禁新盲区（0 宽文字、活体灰斑、18px 特效、大厅叠图、3D 回放布局）** | ⚠️ **门禁防呆待补全** → `R3-P2-03` |

### 1.4 Phase 0 ~ Phase 5 三轮 Gate 实时评分卡

| 阶段 | 三轮评分 | 关键实测依据与当前阻塞项 |
| :--- | :---: | :--- |
| **Phase 0：环境与 PoC** | **✅ 通过** | 16/16 轻量工具链无 35GB Xcode、`libocgcore.dylib` 为纯 `arm64` 合法签名、整仓 `5.7 GiB`、纯 C# 三层零违规。 |
| **Phase 1：纯逻辑与协议** | **✅ 通过** | `.NET` 138/138 全绿；Go `vet` + `-race` 全绿；`cards.cdb` 24 卡零 `NULL`；`DuelWorkerSession.cs` 400 行封顶。 |
| **Phase 2：3D 决斗与交互** | **⚠️ 部分达标** | 交互链路与 `Audio`/`UiFontProvider` 可用；但**活体怪兽满身 Toon 荧光斑（P0）**，且 Tier 3 仍为亮青空白板、塑料实心圆盘、场地压盖 `除外 0`、速度状态字裁切、`构筑器清空`压框。 |
| **Phase 3：演出与资产管线** | **❌ 未达标（2 P0）** | 音频重塑极佳；但 **`Duelverse_ToonLit.shader` 存活态长斑（`R3-P0-02`）**、**必杀光束呈黑边条形码且 `BeamLength` 未接线 / 图鉴反方向穿透脊背射出（`R3-P0-03`）**、仅 1/6 怪兽配音频。 |
| **Phase 4：周边与体验闭环** | **❌ 未达标（2 P0）** | 大厅王牌、图鉴返回缩放与构筑器保存就绪；**但图鉴左侧 6 钮 100% 空白无字（`R3-P0-01`）**、**3D 回放底条遮死 LP 与手牌并内部重叠 160px（`R3-P0-04`）**、墓地行无字、图鉴 3D 模型渗漏 UI 背景。 |
| **Phase 5：联机、跨端与发版** | **⚠️ 有条件待闭环** | 双端字体清晰、跨端包齐全、301 FPS、真双进程 `kill -9` 与取消/断线生命周期实测通过；**但局内瞬断后顶部红条常驻不消（`R3-P1-01`）、场景 `DuelArena.unity` 仍双份打包 Addressables（`R3-P1-04`）、`!= 0xA` 掩码遗漏（`R3-P1-05`）、88 文件未提交导致包内 `gitSha` 漂移且 `OFL.txt` 未入 `notices/`**。 |

---

## 第二章：三轮实机启动游戏与图形化 PlayMode 逐帧图文诊断

以下 8 张实机截图为 `2026-12-12` 在当前工作区实际启动 `client/UnityProject/Builds/release-macos-arm64/Duelverse.app` 及 Unity 6 图形界面 PlayMode 实拍（均已纯净裁去桌边与编辑器外壳），完整归档于 [docs/validation/audit-r3/](validation/audit-r3/)；并附带对照 T9 归档的 Wine 实拍 [t9-windows-wine-lobby.png](validation/audit-r2/t9-windows-wine-lobby.png) 与 [t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png)。

### 2.1 正式打包产物 `Duelverse.app` 实机与跨平台 Wine 对照

![macOS 正式包实机大厅：字体与王牌正面已修，但魔导脸/衣/杖布满 Toon 灼烧斑](validation/audit-r3/01-macos-live-lobby-toon-spots.png)
![macOS 正式包实机战场：黑背景、场地卡压除外0、速度状态隐形、红龙尾巴灼烧斑](validation/audit-r3/02-macos-live-arena-blacksky-clipped-speed.png)
![Windows x64 在 Wine 9.0 D3D11 下实拍大厅：Noto Sans SC 全文清晰可读](validation/audit-r2/t9-windows-wine-lobby.png)
![Windows x64 在 Wine 9.0 D3D11 下实拍决斗盘：仍可见同样的金色竖条条形码光束与尾部灼烧斑](validation/audit-r2/t9-windows-wine-arena.png)

- **实机诊断要点**：
  1. **字库与朝向已真修，但“灼烧病毒斑”贯穿全游戏（`01`、`02`、`t9-windows-wine-arena`）**：macOS 正式包与 Windows Wine 下的全部中文标题、卡组名（`暗影魔导卡组`/`星辉剑龙卡组`）、LP 均已清晰锐利，3D 暗影大魔导已正面朝向玩家。但**仔细看魔导的鼻梁、衣领、腰带、法杖侧面以及决斗盘中红龙的整条尾巴与龙翼** —— 哪怕处于完好存活状态（`_Dissolve == 0`），模型表面仍随机爆出一块块高亮橙红/粉白发光斑点（`Shader` 将 `noise == 0` 邻域落入 `noise < _EdgeWidth` 误渲染了 `4x` HDR 灼烧边缘）！
  2. **右上角“演出速度：1x”文字神秘消失，场地卡压死`除外 0`（`02`）**：右上角只见 `1x` / `2x` / `极速` / `跳过 Space` 4 颗按钮，其下方的 `演出速度：1x` 文案因为容器高度仅 `56px`、文本锚在 `y = -40` 且高 `18px` 并受垂直安全边界或溢出裁切，在正式包与 PlayMode 中完全不可见；同时右侧场地魔法区与 `除外 0` 仅相距 `2.2m` 但 `02` 截图中因双方旋转视角使绿卡直接压盖在了蓝方的 `除外 0` 标签正上方！
  3. **Wine 截图同时证实光束为双端通病（`t9-windows-wine-arena.png`）**：放大审阅 Wine 实拍图右上金色必杀光柱，可见其并非平滑连续的光柱，而是与 macOS Metal 下完全相同的 **离散竖条码块（`| |||||| || ||`）** 且向右直接冲出屏幕边界。

### 2.2 3D 怪兽图鉴与演出实验室实机诊断

![3D 怪兽图鉴实拍：左栏 6 枚怪兽目录按钮全空白无字、幼龙吻爪被裁、身上橙斑](validation/audit-r3/03-gallery-blank-list-and-spots.png)
![3D 怪兽图鉴实拍：左栏仍全空白、暗影猎犬面朝左下却从后背脊柱反向喷出紫光、巨大模型渗漏顶部背景](validation/audit-r3/04-gallery-backward-beam-and-bleed.png)

- **实机诊断要点**：
  1. **左侧 6 枚怪兽选择钮 100% 空白（`03`、`04`）**：`怪兽目录 · 6` 下方的 **6 个蓝色长条按钮内竟无一个汉字**，玩家根本无法分辨哪一行是哪只怪兽！原因是 `MonsterGalleryUi.ListItem` 把按钮文字 `RectTransform` 尺寸设成 `(0, 80)` 且沿用了默认中心点锚点（`anchorMin=anchorMax=0.5`）及 `Wrap` 模式，0 像素行宽导致 Unity 排版时直接产出空网格。
  2. **必杀光束倒穿透模型后背射出（`04`）**：暗影噬魂猎犬（`90000005`）模型头面向左下角镜头前侧，当点击“必杀演出”时，紫色能量光束却从其**背部脊椎向右上空反向穿透射出**！因为 `SelectMonster` 固定设了 `180°` Y 旋转（模型自身朝向未标准化）而图鉴舞台目标点 `Presentation Target` 死板定在 `(0, 1.2, 3.4)`，与动物/兽人正面朝向正好背道而驰。
  3. **3D 舞台未移出原点导致大怪兽渗漏穿帮到 UI 顶栏（`04`）**：注意 `04` 顶部半透明黑框后面隐约透出一个倒立/放大的橙白翅膀/火焰剑与灰暗剪影 —— `Monster Gallery Stage` 被放在世界原点 `(0,0,0)`，使未隔离的场景相机（如大厅主相机）拍到了重叠在同一空间的巨大怪兽网格！同时幼龙等模型因固定写死 `distance = 6.2f` 导致鼻子与后爪被视口上下左右切断（`03`）。

### 2.3 3D 决斗盘、Tier 3 卡板、实心底座与条形码必杀实机诊断

![3D 决斗盘实拍：Tier 3 卡板依旧为空白亮青板、怪兽脚下为实心亮青塑料圆盘、纯黑外框](validation/audit-r3/05-arena-blank-slabs-and-solid-discs.png)
![3D 决斗盘星辉剑龙实拍：活体龙身与龙翼布满发光薄荷白斑、实心蓝盘、卡名缩成白点](validation/audit-r3/06-arena-dragon-toon-spots.png)
![攻宣自动化测试实拍：EnergyBeam 竖条条形码与黑边脏晕伪影，测试窗口直接叠在大厅 UI 上](validation/audit-r3/07-attack-barcode-beam-black-halo.png)

- **实机诊断要点**：
  1. **核心必杀“条形码 + 黑边脏晕”（`07-attack-barcode-beam-black-halo.png`）**：相比二轮的 9 颗孤立大黄点，三轮虽然变成了横向粒子链，但画面清晰呈现为一串 **高反差“|` | `|||` | `|||`”条形码**，且每个发光竖条左右夹着**乌黑发脏的矩形半透明遮罩**！根因是：`BeamPixel()` 纹理是**竖向**亮条且边缘 RGB 归零（黑边）而 Alpha 未归零，`EnergyBeam_*.vfx` 输出节点又设成 `blendMode: 1`（Alpha 覆盖混合而非 `Additive` 叠加），导致黑底覆盖天蓝色天空盒产生脏黑晕；同时 `VfxTrackExecutor` 传入的 `BeamLength` 参数在 `.vfx` 图内 **`m_LinkedSlots: []` 完全没接线**，长度缩放完全失效！
  2. **活体星辉剑龙布满“荧光病毒斑”（`06-arena-dragon-toon-spots.png`）**：龙翼薄膜、趾爪、尾背全是刺眼的青白 HDR 发光块（因为 `Duelverse_ToonLit.shader#L158` 没写 `if (dissolve > 0.001)`，而 `_EdgeWidth = 0.12` 使 `Hash13` 噪声 `< 0.12` 的区域在满血存活时直接爆出 `4.0 * _EdgeColor`！）。
  3. **Tier 3 怪兽与魔陷卡面仍为空白发光青板、底座退化为实心塑料圆盘（`05`、`06`）**：场上有 3 张表侧平面卡片仅渲染出刺眼的亮青色渐变纯白底，无卡名、无卡图轮廓、无攻防文字；怪兽脚下的 `Summon Ground Ring` 用了一张不透明纯色扁平圆柱体贴出刺眼实心亮青饼（毫无魔法阵纹理与镂空感）；卡顶 3D 文字因 `characterSize = 0.028` 远看糊成几颗像素噪点。
  4. **测试场景环境混乱（`07`）**：`-attackPresentationCheck` 在 `Lobby` 场景原地创建另一台临时 `camera` 后把 `CinemachineBrain` 加上去了，`Game` 视口最终叠在一起渲染着大厅卡组龙预览、淡蓝默认天空盒与大厅按钮，“长距离条形码光束”直接从大厅按钮正中央穿过去。

### 2.4 真 3D 回放剧场实机诊断

![3D 回放剧场实拍：底部 Replay Controls 切死己方 LP 8000 与全手牌、自由摄影机钮与提示文字互撞](validation/audit-r3/08-replay3d-bar-overlap.png)

- **实机诊断要点**：
  1. **底部操作条大面积遮挡游戏核心 HUD 与全部手牌（`08-replay3d-bar-overlap.png`）**：`Replay Bar`（高 `190`、位于 `y = -425`）下半截从左到右**直接腰斩了左下角 `己方 LP 8000`**（条框穿过数字 `LP 8000` 正中），中间则**将己方底部 5 张扇形手牌完整盖在黑底后面**（P0 手牌卡片只露出一半边框，卡名完全不可交互）。
  2. **条框内部至少 3 处硬性文字重叠与左对齐丑陋**：
     - `自由摄影机` 按钮右半边直接压进“右键拖动旋转视角 · WASD 平移…”提示字里；
     - 该提示字右端同时与 `返回大厅` 按钮左边缘相撞（重叠分别为 `55 px` 和 `60 px`）；
     - 底部状态文字 `播放中 · 1x · 响应 1/283…` 与右侧 `P0 手牌…` 宽度合计 `1520px` 却仅距 `600px`，在数学上重达 `160 px`；
     - `Button()` 复用左对齐 `Label()` 造成“重头”“单步”“倍速”“返回大厅”字样全挤在蓝色按钮最左端 2 像素处。

---

## 第三章：三轮全量问题清单、代码/实测铁证与改造方案（14 项）

### 3.1 P0 阻断级缺陷（4 项 —— 必须全部清零，否则禁止发布）

---

#### `R3-P0-01`：3D 怪兽图鉴左侧目录 6 钮与墓地/除外浏览器行文字 100% 空白无字

- **① 问题现象与实测/代码铁证**：
  - 实拍截图 [03-gallery-blank-list-and-spots.png](validation/audit-r3/03-gallery-blank-list-and-spots.png) 与 [04-gallery-backward-beam-and-bleed.png](validation/audit-r3/04-gallery-backward-beam-and-bleed.png) 显示：`怪兽目录 · 6` 下方的 6 枚蓝色列表项按钮内部没有任何文字，用户盲选。
  - 代码定位：[MonsterGalleryUi.cs#L359-L384](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L359-L384)：
    - `ListItem` 设置父按钮为水平拉伸（`anchorMin=(0,1), anchorMax=(1,1)`），随即将子文本创建为 `Label(rect, value, Vector2.zero, 19, new Vector2(0, 80), TextAnchor.MiddleCenter)`；
    - `Label()` 默认使用**点锚点 `(0.5, 0.5)`**，未拉伸至父矩形，于是子 `Text` 的 `rectTransform.rect.width == 0`，叠加 `text.horizontalOverflow = HorizontalWrapMode.Wrap`（`#L363`），Unity 在 0 宽文本框内直接剔除全部字符，一个字都画不出来！
  - 同源隐蔽漏洞：[DuelHud.cs#L184-L190](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L184-L190) 与 [DuelHud.cs#L292-L297](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L292-L297) 在重构墓地/除外浏览器的可滚动行时，同样写了 `Label(row, ..., new Vector2(0, 38), 17)`，行按钮也是 `0 px` 宽 `Text`，点击墓地打开弹窗后左侧卡名列表同样全部空白！（`DuelHudPlayModeCheck.cs#L33-L38` 只查了 `rows.Length == 15` 和点击后右侧详情含 `ATK`，漏查列表行文字矩形宽度 > 0）。
- **② 根因分析**：
  - `VerticalLayoutGroup`（`childControlWidth = true`）拉伸了列表按钮 `rect` 的宽度，所以按钮自身 `sizeDelta = (0, 80)` 是合法的；但内部 `Text` 子物体不是直接子 layout element，仍保留点锚点 `(0.5, 0.5)` 时，把 `new Vector2(0, 80)` 误传成子 `Text` 尺寸就会把 `Text` 的实际宽度锁定为 `0`。
- **③ 改造方向与具体实施方案**：
  1. 在 `MonsterGalleryUi.ListItem`（`#L376-L384`）与 `DuelHud.ShowArea`（`#L189`）中，把按钮内部文字的 `RectTransform` 改为**四边填充拉伸（Stretch）**，留左右 `12px` 内边距：
     ```csharp
     textRect.anchorMin = Vector2.zero;
     textRect.anchorMax = Vector2.one;
     textRect.offsetMin = new Vector2(12f, 4f);
     textRect.offsetMax = new Vector2(-12f, -4f);
     ```
  2. 为稳妥起见，统一检查所有带 `ScrollRect` + `VerticalLayoutGroup` 的行子文字（包括 `DeckBuilderUi.RefreshDeckPanels` 中的长卡名超 `170px` 时自动设 `resizeTextForBestFit = true` 或左右内边距 `12px`），并在 `UiGeometryCheck` 中新增通用断言函数 `RequireNonEmptyRenderedText(RectTransform container)`，检查每个 `Button` 下必有非空 `Text` 且 `WorldRect(text).width >= 40`、`height >= 16`。
- **④ 预期效果**：
  - 图鉴左侧 6 枚按钮清晰展示《星辉剑龙 · 阿斯特拉》《暗影灾厄大魔导 · 维克》等完整中文卡名；点击墓地/除外弹窗，左侧 15 行卡牌名称全量清晰可读。
- **⑤ 量化验收标准与预计工作量**：
  - `MonsterGalleryUi` 与 `DuelHud.ShowArea` 每个列表行 `Text.rectTransform.rect.width >= 180` 且 `cachedTextGenerator.characterCountVisible > 0`；PlayMode 检查与真机目视截图 100% 通过。预计 **0.2 人天**。

---

#### `R3-P0-02`：`Duelverse_ToonLit.shader` 存活态（`_Dissolve == 0`）全身长满 HDR 灼烧荧光斑

- **① 问题现象与实测/代码铁证**：
  - 实拍截图 [01-macos-live-lobby-toon-spots.png](validation/audit-r3/01-macos-live-lobby-toon-spots.png)、[03-gallery-blank-list-and-spots.png](validation/audit-r3/03-gallery-blank-list-and-spots.png) 与 [06-arena-dragon-toon-spots.png](validation/audit-r3/06-arena-dragon-toon-spots.png) 全屏复现：
    - 大厅暗影魔导鼻梁、衣领、腰带出现大块橙红亮斑；图鉴幼龙脖颈与大腿出现亮橙圆斑；决斗盘星辉剑龙龙翼与脚爪布满高亮青白发光斑点（因为 `MonsterVisualFactory.cs#L243-L248` 为各卡赋了不同 HSV `_EdgeColor`）。
  - 代码铁证：[Duelverse_ToonLit.shader#L133-L162](../client/UnityProject/Assets/Game/Presentation/Duelverse_ToonLit.shader#L133-L162)：
    ```hlsl
    float dissolve = saturate(_Dissolve);
    clip(noise - dissolve);
    ...
    if (noise < dissolve + _EdgeWidth && _EdgeWidth > 0.0001)
    {
        float edge = 1.0 - saturate((noise - dissolve) / _EdgeWidth);
        emission += _EdgeColor.rgb * edge * 4.0;
    }
    ```
    `_EdgeWidth` 默认 `0.12`。当怪兽完全存活 `_Dissolve = 0` 时，条件 `noise < 0 + 0.12` 变成 **`noise < 0.12` 就直接点亮 `4.0` 倍 HDR `_EdgeColor`**！三维价值噪声 `Noise3` 有约 12% 概率落入 `[0, 0.12)`，于是所有活体怪兽表面恒定长出 12% 面积的 HDR 发光斑点！
- **② 根因分析**：
  - 手写 HLSL 溶解片元时遗漏了“只有真正开始溶解（`dissolve > 0.001`）且溶解进度有效时才启用灼烧带”的前置判断；并且 `_Dissolve == 1` 尚未被 `clip` 时末尾极薄残余边缘还会闪一下。
  - [ToonShaderPlayCheck.cs#L53-L63](../client/UnityProject/Assets/Editor/ToonShaderPlayCheck.cs#L53-L63) 在编写时**只检查 `i == 1`（`0.5` 半溶解帧）是否有暖色火焰像素 (`burns >= 5`)，从未校验 `i == 0`（`intact` 存活帧）下灼烧像素必须为 `0`**，导致如此显眼的 Bug 完美穿过单元测试与 PlayMode Gate。
- **③ 改造方向与具体实施方案**：
  1. 修复 [Duelverse_ToonLit.shader#L134-L162](../client/UnityProject/Assets/Game/Presentation/Duelverse_ToonLit.shader#L134-L162)：仅在 `dissolve > 0.001` 时计算噪声与灼烧边缘（同时随 `dissolve` 接近 `0` 做 `smoothstep(0.0, 0.05, dissolve)` 平滑淡入，消除 `_Dissolve = 0.01` 突然闪出大片白边）；且把 `_EdgeWidth` 与 `_Dissolve` 映射到 `[0, 1 + _EdgeWidth]` 范围以确保 `_Dissolve == 1` 完整烧净：
     ```hlsl
     float dissolve = saturate(_Dissolve);
     float3 emission = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
     if (dissolve > 0.001)
     {
         float3 objectPos = mul(unity_WorldToObject, float4(input.positionWS, 1.0)).xyz;
         float noise = Noise3(objectPos * max(0.01, _NoiseScale));
         float threshold = dissolve * (1.0 + _EdgeWidth);
         clip(noise - threshold);
         if (_EdgeWidth > 0.0001 && noise < threshold + _EdgeWidth)
         {
             float edge = 1.0 - saturate((noise - threshold) / _EdgeWidth);
             float ramp = smoothstep(0.0, 0.05, dissolve);
             emission += _EdgeColor.rgb * edge * 4.0 * ramp;
         }
     }
     ```
     注意：为确保在 `_Dissolve == 0` 下也跳过不必要的 8 次三线性噪声采样，`Monster` 正常存活时不仅 0 斑点，连 Fragment Shader GPU 指令也能顺带降低！
  2. 同步补强 [ToonShaderPlayCheck.cs#L49-L63](../client/UnityProject/Assets/Editor/ToonShaderPlayCheck.cs#L49-L63)：增加断言 `Require(intactBurns == 0, "Living monster (_Dissolve=0) emitted burn pixels!")`。
- **④ 预期效果**：
  - 大厅、图鉴、决斗盘中所有正常怪兽表面彻底纯净无任何杂色发光斑点；破坏触发 `_Dissolve` 推进时，从 `_Dissolve = 0` 起平滑燃起 HDR 灼烧轮廓并逐片烧毁消失。
- **⑤ 量化验收标准与预计工作量**：
  - `_toonShaderCheck` 在 `_Dissolve = 0f` 且 `_RimStrength = 0f`（与开 `0.7f` 且白贴图）条件下 **0 个边缘灼烧像素**，`_Dissolve = 0.5f` 时 `burn >= 300`，`_Dissolve = 1.0f` 时 `gone == 0`；正式包大厅与决斗盘截屏肉眼 0 杂斑。预计 **0.2 人天**。

---

#### `R3-P0-03`：核心必杀光束呈黑边“条形码” + `BeamLength` 空悬未连 + 图鉴倒穿后背发射 + 召唤阵 18px

- **① 问题现象与实测/代码铁证**：
  - 实拍截图 [07-attack-barcode-beam-black-halo.png](validation/audit-r3/07-attack-barcode-beam-black-halo.png) 与 Wine 实拍 [t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png) 一致：**原本应当连续炽烈的《星辉剑龙》必杀射线变成了高反差竖条“条形码”（`| |||| | ||`），竖条边缘裹着一圈半透明乌黑矩形脏影，且以固定 4m 长度直接向右穿出画面外**。
  - 实拍截图 [04-gallery-backward-beam-and-bleed.png](validation/audit-r3/04-gallery-backward-beam-and-bleed.png)：在图鉴中猎犬向右下/左下看，紫色必杀却从它背脊穿往右上。
  - 日志铁证：`-duelVfxGraphCheck` 输出 `DUEL_VFX_GRAPH_RENDER Graph_SummonCircle_Light pixels=18`（256×256 画面里只有 18 颗亮像素，几乎隐形）。
  - 代码 5 重连锁漏洞定位：
    1. **纹理轴向与黑边污染**（[DuelVfxTextures.cs#L74-L83](../client/UnityProject/Assets/Game/VFX/DuelVfxTextures.cs#L74-L83)）：`BeamPixel(x, y)` 在横向 `x`（U 轴）做窄核心 `across`、在纵向 `y`（V 轴）淡出，画出一根**竖直细条**；更致命的是当 `core == 0` 而 `alpha > 0` 时，RGB 低至 `0.1*alpha ≈ 0.03`（纯黑像素却带着 0.3~0.5 的不透明度）！而 `LineRenderer` 在 `Stretch` 模式下恰好需要 **U (`x`) 为纵轴、V (`y`) 为横宽** —— 贴图轴向完全旋转错了 `90°`！
    2. **VFX Graph 用错 Alpha 混合而非 Additive**（[EnergyBeam_Light.vfx#L719](../client/UnityProject/Assets/Game/VFX/Resources/DuelVfx/EnergyBeam_Light.vfx#L719) / [DuelVfxGraphBuilder.cs#L101](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L101)）：`VFXPlanarPrimitiveOutput` 保持默认 `blendMode: 1`（标准 Alpha 混合 `SrcAlpha OneMinusSrcAlpha`），导致带黑边的竖条纹理一叠加就把后方天蓝背景涂成乌黑条纹；而沿水平线密集排布竖条公告板（Billboard）正好形成**“白-黑-白-黑”条形码**！
    3. **`BeamLength` 空悬未连接**（[DuelVfxGraphBuilder.cs#L137](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L137), `#L173-L181` / [EnergyBeam_Light.vfx#L2025](../client/UnityProject/Assets/Game/VFX/Resources/DuelVfx/EnergyBeam_Light.vfx#L2025)）：虽然 `ExposeFloat(graph, "BeamLength", 4f)` 建了参数且 `VfxTrackExecutor#L159` 调用了 `graph.SetFloat("BeamLength", distance)`，但参数输出槽 **`m_LinkedSlots: []` 未连向 `PositionShape(Line).line.end` 也没有随距离限制粒子生命周期**！结果 `VfxTrackExecutor#L157` 缩放 `localScale.z` 却连带拉伸了竖条长度或让以速度 `7.3 m/s` 飞行 `1.5s`（`11 米`！）的粒子大幅冲过头，在战场外穿屏飞行！
    4. **粒子系统 Stretched Billboard 速度缩放为 0**（[DuelVfxFallback.cs#L132-L133](../client/UnityProject/Assets/Game/VFX/DuelVfxFallback.cs#L132-L133)）：`renderer.velocityScale = 0f; renderer.lengthScale = .35f;` 让本该随速度方向沿射线拉长成光针的粒子反而被压扁成 `0.35x` 扁块。
    5. **图鉴模型朝向与目标点反向**（[MonsterGalleryUi.cs#L89](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L89), `#L268`）：`target.transform.position = new Vector3(0, 1.2f, 3.4f)` 写死在 `+Z` 侧，但并非所有 6 只 Quaternius 预制体都以 `-Z` 为正脸，对 `90000005`（猎犬）和 `90000004`（卫士）转身 180° 后正面指向镜头一侧（或斜侧），却仍朝固定 `+Z` 目标点发射光束，导致必杀穿背而出。
- **② 根因分析**：
  - 缺乏“光束纵向贯通体 + 沿轴线拉长粒子 + 纯 Additive 无黑边光效纹理 + 真实距离截断”的正确几何建模，仅堆高采样频率反而把贴图瑕疵放大成了高对比条形码。
- **③ 改造方向与具体实施方案**：
  1. **修复纹理与混合模式（彻底消除黑晕与条形码）**：
     - 将 [DuelVfxTextures.cs#L74-L83](../client/UnityProject/Assets/Game/VFX/DuelVfxTextures.cs#L74-L83) 的 `BeamPixel(x, y)` 改为：U 轴（`x`，即沿长度方向）在 `[0.08, 0.92]` 平滑满亮度，仅两端淡入淡出；V 轴（`y`，即径向宽度）呈中心白亮高斯衰减；**且 RGB 必须恒为白色 `(255, 255, 255)`，仅通过 `Alpha` 表达衰减**（纯白预乘/叠加通道，杜绝任何黑像素），并重新导出覆盖 `BeamStreak.png`。
     - 在 [DuelVfxGraphBuilder.cs#L101-L105](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L101-L105) 显式设置 `output` 的 `blendMode` 为 **`0`（Additive）**（对全部 5 类光效生效）。
  2. **重构 `EnergyBeam` 为“连续高能射线”并连好 `BeamLength`**：
     - **核心连续光柱**：由 [DuelVfxFallback.cs#L76-L93](../client/UnityProject/Assets/Game/VFX/DuelVfxFallback.cs#L76-L93) 的双层 `LineRenderer`（内层白炽细芯 `0.18 -> 0.08` + 外层高饱和 `4.5x HDR` 辉光壳 `0.55 -> 0.25`，配合正确轴向的无黑边 `BeamStreak` 材质）精准锚定 `z = 0` 炮口 Socket 到 `z = AuthoredBeamLength (4.0)`，绝对不会“条形码化”。
     - **外围 VFX Graph 粒子**：将 `EnergyBeam` 的粒子更新 `Orient` 设为 `AlongVelocity`（沿速度拉伸，`Stretch` 模式），在 `DuelVfxGraphBuilder` 中将暴露的 `BeamLength` 参数真正 `Link` 到 `Line.end.z`（或粒子仅在 `z ∈ [0, BeamLength]` 内部螺旋缠绕、生命周期设为 `min(0.45s, BeamLength / speed)`），严禁飞过 `Context.Target`（敌方胸口 `ImpactBurst` 处截断）！
     - 修复 `DuelVfxFallback.cs#L132-L133`：对 `stretched == true` 设 `renderer.velocityScale = 0.08f; renderer.lengthScale = 2.2f;`，形成随光柱流动的高能光针。
  3. **修复 `SummonCircle_Light` 仅 18px 与图鉴必杀正射问题**：
     - 在 [DuelVfxGraphBuilder.cs#L104](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L104) 对 `SummonCircle` 增加垂直向上/面向相机平面的法阵圆环发射与较高 `Rate` / `Size`，使纯 VFX Graph 渲染出清晰大于 `600 px` 的光阵圈（而非 18 px 噪点）。
     - 为 [MonsterGalleryCatalog](../client/UnityProject/Assets/Game/Presentation/) 每个条目增加 `forwardYawOffset`（与 `previewCamera` 标准化对齐），并把 [MonsterGalleryUi.cs#L268](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L268) 中的 `target` 动态放置在 **`currentModel.transform.forward * 4.2f + Vector3.up * 1.2f`**（即永远处于怪兽正前方而非写死 `+Z`），同时旋转图鉴镜头至模型前侧斜 35°，确保看清怪兽张口朝前喷射对撞靶标的完整光路！
- **④ 预期效果**：
  - 无论在 macOS 还是 Windows 下，攻击瞬间从口/法杖 Socket 射出一道**亮白内芯 + HDR 金/紫泛光外壳 + 顺向流动光针颗粒**的连续光柱，精准命中目标怪兽胸口触发冲击波，**0 黑边、0 条形码、0 过冲、图鉴永不向后背射出**。
- **⑤ 量化验收标准与预计工作量**：
  - `-duelVfxGraphCheck` 全部 10 个 `.vfx` 资产 `pixels >= 400`；实拍光束纵向连续亮像素占比 `> 85%`（无断点条形码）、黑框反色像素 = `0`、长度不超过 `(target - source)` 距离 `1.05x`；图鉴 6 只怪兽必杀截图均从正面发射。预计 **0.6 人天**。

---

#### `R3-P0-04`：3D 回放控制栏压死己方 LP/手牌、内部硬重叠 `160px` 且 `ESC` 不复位相机

- **① 问题现象与实测/代码铁证**：
  - 实拍截图 [08-replay3d-bar-overlap.png](validation/audit-r3/08-replay3d-bar-overlap.png) 与实算几何结果：
    1. **重度跨组件遮挡**：[ReplaySessionController.cs#L67](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L67) 将 `Replay Bar`（`1600×190`）放在屏幕底边中心 `y = -425`（即纵向占 `y ∈ [-520, -330]`，屏幕总高 `[-540, +540]`），**直接穿过左下角 `己方 LP 8000` 血条（`y ∈ [-520, -464]`）并把中间 5 张手牌压死大半**！
    2. **控制条内部 3 处硬重叠**（几何计算实测）：
       - `status` 文本（`x ∈ [-650, +50]`）与 `hands` 文本（`x ∈ [-110, +710]`）**横向重叠 `160.0 px`**（`L74-L75`）；
       - `自由摄影机` 按钮（`x ∈ [-195, -25]`）与提示文字（`x ∈ [-80, +680]`）**重叠 `55.0 px`**（`L72, L76`）；
       - 该提示文字右端 `680` 与 `返回大厅` 按钮左端 `620` **重叠 `60.0 px`**（`L73, L76`）！
    3. **全部按钮文字左对齐挤边**：`Button()`（`#L142`）复用 `TextAnchor.MiddleLeft` 的 `Label()`（`#L134`），造成按钮文案紧贴左框。
    4. **自由相机切换后“ESC 恢复观战”无效**：[ReplaySessionController.cs#L159-L196](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L159-L196) 中当 `ESC` 或再次点击按钮设 `Enabled = false` 后，只停止写入 `transform`，**从不把 `Camera.main` 复位到开局默认俯视观战位**，摄影机依然僵直停留在半空歪斜视角！
- **② 根因分析**：
  - `ReplaySessionController` 为二轮新增代码，虽通过了 `-replayTheatreCheck` 的“存在 `Canvas` 名且退出清理”检查，但没有任何坐标重叠校验（未接入 `UiGeometryCheck`），开发者靠心算填了一组 `x = -300/+300, w = 700/820` 的坐标，导致全面撞车；手牌区本身就在底部中间（`y ∈ [-540, -360]`），底栏放在 `y = -425` 必然吞掉手牌与 LP。
- **③ 改造方向与具体实施方案**：
  1. **重设 `Replay Controls` 为不遮挡战场的顶部精简控制条 + 可收起手牌条**：
     - 把主回放条停靠在**屏幕上方 Phase Bar 下方空档**或**右上角工具区整合栏**（例如 `anchorMin=(0.5, 1), anchorMax=(0.5, 1), y = -28`，宽 `980 × 高 86`，或采用左右两侧极窄条避开对手 `LP 8000` 和阶段栏）：推荐放屏幕 **底部中央紧凑窄条仅在 `手牌不交互的观战视角下` 将 `HandFan` 上移或改到屏幕中上部 `y = -62`（高度 `76px`，位于 `Opponent LP (左侧)` 与右上按钮之间？** 注意：`Opponent LP` 在左上 `[-940, -560]`, `Stage PhaseBar` 在上中 `[-260, +260]` 且占 `y ∈ [-180, -86]`，屏幕最顶部正中间 `y ∈ [0, -80]` 其实**完全空闲**！！；或者放在**最底边仅高 `52px` 且 `ReplaySessionController` 仅在底端放控制条的同时，让双方明牌手牌简表贴在屏幕左中/右中浮动，或统一使用 `HorizontalLayoutGroup` 自动排布**）。
     - 经精准坐标核算（1920×1080 画布，原点屏幕中心，`y ∈ [-540, +540]`）：
       - 顶部正中 `PhaseBar` 当前在 `y = -112`（即屏幕顶端往下 `86~138 px`），其正上方 `0 ~ 82 px` 全空！因此若将 `PhaseBar` 与 `Turn` 微移至 `y = -132 / -175`，顶部正中宽 `1060 × 76`（`x ∈ [-530, +530], y ∈ [-10, -86]`）与左侧 `Opponent LP ([-940, -560])` 及右侧 `返回` 间距 ≥ `30 px`！
       - 更优方案：**顶部横条放置回放控制与进度状态（宽 `980 × 78`，用 `HorizontalLayoutGroup` 防撞），双边明牌手牌展示收进左右微缩卡栏（`y = 140` 以下、避开 `Opponent LP` 与 `己方 LP`）或右栏折叠面板** —— **彻底释放底部给手牌扇与己方 LP，保证 0% 遮挡决斗盘与手牌！**
  2. **清理内部样式与自由相机复位**：
     - 给 `ReplaySessionController.Button` 内文本显式设 `TextAnchor.MiddleCenter`；
     - `FreeCameraController` 在 `Bind` / 首次启用前记录 `homePosition` / `homeRotation`，当 `Enabled` 由 `true` 切回 `false`（包含按 `ESC`）时立刻平滑或立即还原相机至观战原始机位。
  3. **在 `ReplayTheatrePlayModeCheck` 中接入 `UiGeometryCheck`**：对全部兄弟按钮、`status`、`hands`、及 `DuelHud` 的 `Life 0`/`Life 1`/`Phase Bar` 执行 `RequireNoOverlap`。
- **④ 预期效果**：
  - 3D 回放全程对 `己方 LP`、`对手 LP`、`手牌扇` 与 `32 格棋盘` 零遮挡；回放按钮文字居中、零撞车；按 `ESC` 或关自由摄影机瞬间稳稳回到默认观战俯视角。
- **⑤ 量化验收标准与预计工作量**：
  - 1920×1080 与 1280×720 分辨率下 `UiGeometryCheck.RequireNoOverlap` 对回放栏与 HUD/自身子控件 **100% PASS**；`FreeCameraController` 开关前后 `Camera.main.position` 误差 `< 0.01f`；实拍回放截图 `己方 LP` 与手牌完全露出。预计 **0.35 人天**。

---

### 3.2 P1 严重功能、视效与架构缺陷（6 项 —— 必须修复方可正式对外宣发）

---

#### `R3-P1-01`：联机对战“网络重连中…”红条永久常驻屏幕顶部，且首次断连即直接置 `Failed`

- **① 问题现象与代码铁证**：
  - [RemoteWebSocketAdapter.Connection.cs#L41-L55](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.Connection.cs#L41-L55)：只要 Socket 读循环发生任意异常（哪怕 10ms 网络抖动或正在执行首次退避重连），立即执行 `failed = true; lastError = exception.Message;`（`_remoteLifecycleCheck` 为修复网关强杀才加上 `failed = true`）。
  - [DuelSessionManager.cs#L251-L275](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L251-L275)：
    - 第 257 行只判断 `if (remote.Failed)` 后 `ShowBanner("网络重连中…")` 与 15 秒强退；
    - 问题在于 **正常连接恢复时 `else` 分支只在 `remoteFailureSince >= 0f` 时调用一次 `flow.HideBanner()`**；而当对局中触发异常走 `Fail()`（#L84-L87）或 `ReturnToLobby()`（#L140-L145）时，`StopDuel()`（#L92）调用了 `flow.HideBanner()`，**但 `flow.ShowMatching` / `flow.ShowLobby` / `ShowError` 并没有清除 `banner`**；如果首次匹配连接瞬间抖动一次再连上、或者 `ApplySnapshot` 还没收到下帧快照但 `Connected` 为真前 `Hide()` 时，`banner` 作为独立于 `panel` 之外的对象（[SessionFlowUi.cs#L14, #L17](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L14) 只毁 `panel` 不管 `banner`！），极易在顶部永久悬浮一块深红色“网络重连中…”横条！
    - 更严重的是，如果在 `ConnectAsync` 刚失败第一毫秒就置 `failed = true`，而网关恰在 250ms 后恢复，上层仅因一次瞬断就会在 `InitializeRemoteAsync`（#L224）**不等退避重连尝试直接失败报错弹出大厅**！
- **② 根因分析**：
  - 将“瞬时网络中断正在重连（Transient Reconnecting）”与“彻底放弃连接 / 匹配阶段首次建连失败（Terminal Failed）”混用同一种 `failed` 标志；`SessionFlowUi.Hide()` 也漏管了 `banner`。
- **③ 改造方向与具体实施方案**：
  1. 在 `RemoteWebSocketAdapter` 中拆分状态语义：匹配首发还没 `HasSnapshot` 前发生连接异常且退避重试失败超过阈次（或收到服务器关闭/拒绝）时置 `Failed` 供 `InitializeRemoteAsync` 立刻中文报错；**一旦 `HasSnapshot == true`（局内已开赛），遇到断线首先进入 `Reconnecting = true`（最多 15s 自动重连窗）而不直接视为 `Failed`，仅显示重连横幅，待 15s 重试无果或 `protocol_error` 才转终态 `Failed` 退回错误页**。
  2. 在 [SessionFlowUi.cs#L17](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L17) 让 `Hide()`（或在进入大厅/结果/错误全屏页时）一并销毁或隐藏 `banner`，杜绝任何红条跨界面残留。
  3. 补充单元/PlayMode 测试：模拟局内断网 `ForceReconnect()` 触发横幅弹出 → 恢复网关后横幅在下一快照自动消失（`Banner == null`），且退出到大厅 0 残留。
- **④ 预期效果**：
  - 杀掉 Gateway 启动联机匹配仍稳定秒弹中文“连接失败”；局内偶发断网仅温和提示数秒并在重连后无缝自动收起横幅，绝不卡死在屏幕上。
- **⑤ 量化验收标准与预计工作量**：
  - `-remoteLifecycleCheck` 保持 100% PASS，新增局内瞬断自愈与切回大厅无横幅残留用例全绿。预计 **0.3 人天**。

---

#### `R3-P1-02`：右上角“演出速度：1x”状态文本被裁切隐形、构筑器“清空”压列表、图鉴舞台穿帮与裁剪

- **① 问题现象与实测/代码铁证**：
  - **右上角速度状态不可见 + 每帧 GC Alloc**：[PresentationControlOverlay.cs#L45-L57](../client/UnityProject/Assets/Game/UI/PresentationControlOverlay.cs#L45-L57) 与实机截图 [02-macos-live-arena-blacksky-clipped-speed.png](validation/audit-r3/02-macos-live-arena-blacksky-clipped-speed.png)、[05-arena-blank-slabs-and-solid-discs.png](validation/audit-r3/05-arena-blank-slabs-and-solid-discs.png)：
    - Toolbar 容器高仅 `56 px`，`status` 放在 `y = -40` 高度仅 `18 px`（底缘 `y = -58` 越出容器），字体 `fontSize = 18` 行高约 `22 px` 被 `Text` 默认 `Truncate` 直接整行裁没！同时 `Update()`（`#L29`）每帧都执行 `"演出速度：" + Label(...)` 字符串拼接产生持续托管 GC 分配！
  - **构筑器面板“清空”钮重叠列表 27px 且右偏留白 215px**：[DeckBuilderUi.cs#L133-L166](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L133-L166)（几何计算实测）：
    - `Main/Extra/Side` 三栏顶部标题底到 `y = 312`，`Viewport`（`h = 660, y = -30`）延伸至 `y ∈ [-360, +300]`，而“清空”按钮在 `y = -350`（`y ∈ [-367, -333]`），与 `Viewport` **底部重叠 `27.0 px`**，当卡组超过 20 行滚动到底时列表行会穿过“清空”按钮背后/上方；同时主 `Catalog` 到 `Side` 整体偏左，右侧留白 `215.0 px` vs 左侧 `25.0 px`。
  - **图鉴 3D 舞台留在世界原点 `(0,0,0)` 渗漏至 UI 后景且幼龙裁剪**：[MonsterGalleryUi.cs#L263-L295](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L263-L295) 与实拍图 [03](validation/audit-r3/03-gallery-blank-list-and-spots.png)、[04](validation/audit-r3/04-gallery-backward-beam-and-bleed.png)：`Monster Gallery Stage` 位于 `(0,0,0)`，`Lobby` 相机仍激活且穿透 `Background (.98f)` alpha 边缘使怪物翅膀/火焰渗出在顶栏后方；且写死 `distance = 6.2f` 与 `pivot = (0, 1.25, 0)` 截断了幼龙口鼻与脚爪。
- **② 根因分析**：
  - `PresentationControlOverlay` 与 `DeckBuilderCheckRunner`（`UiGeometryCheck`）均只检查了顶层大区域之间重叠，未检内部子控件上下边距和文字可见行高；`MonsterGalleryUi` 未采用大厅刚验证成功的隔离舞台 `y = -5000` 方案和基于 `Renderer.bounds` 的自适应相机距离。
- **③ 改造方向与具体实施方案**：
  1. `PresentationControlOverlay`：把工具栏增高至 `68 px`，`status` 置于 `y = -42, height = 22`，并仅在 `SpeedMode` 变化时更新 `status.text`（**实现每帧 `0` GC Alloc**）。
  2. `DeckBuilderUi`：把 `Viewport` 缩高至 `590 px`、上移至 `y = 0`（`y ∈ [-295, +295]`），与标题（`+312`）留 `17px` 间隔、与“清空”（`-335`，上沿 `-318`）留 **`23px` 安全间隙**；同时将三栏及左侧目录整体居中对称（`Catalog` x=-460、`Main/Extra/Side` 均布至 `+730`）。
  3. `MonsterGalleryUi`：像 `LobbyMonsterPreview` 一样把 `stage.transform.position` 设到 `(0, -4000, 0)`、`stageCamera` 使用独立 Layer 隔离，并根据各怪兽 `bounds.extents` 自动计算最佳构图 `pivot` 与 `distance`；在 `UiGeometryCheck` 中同时校验 `DeckBuilder` 的 `Viewport/ClearBtn` 垂直间隙及图鉴文字可渲染。
- **④ 预期效果**：
  - 战场右上角始终清晰展示“演出速度：1x/2x/极速”；构筑器排布对称无压框；图鉴每只怪兽全身完整入镜且背景完全纯洁无穿透残影。
- **⑤ 量化验收标准与预计工作量**：
  - `PresentationControlOverlay` `status` 文本 `preferredHeight <= rect.height` 且每帧 0 字符串分配；`DeckBuilder` 四区+内部垂直间隙全 `>= 16px`；图鉴 6 只怪兽外接盒投影全部落于 `Preview` 视口 `[8%, 92%]` 范围内。预计 **0.35 人天**。

---

#### `R3-P1-03`：3D 决斗盘 5 处视觉/交互未达标（Tier 3 空白亮青板、实心塑料盘、场地压`除外 0`、死黑背景、碰撞盒偏移）

- **① 问题现象与实测/代码铁证**：
  - 实拍截图 [02](validation/audit-r3/02-macos-live-arena-blacksky-clipped-speed.png)、[05](validation/audit-r3/05-arena-blank-slabs-and-solid-discs.png)、[06](validation/audit-r3/06-arena-dragon-toon-spots.png) 及源码多点定位：
    1. **Tier 3 卡面仍为亮青空白板 & 3D 卡名噪点**：[HologramCardVisual.cs#L15-L27](../client/UnityProject/Assets/Game/Presentation/HologramCardVisual.cs#L15-L27) 将 `cardFace = null` 时的全息板设为随机高饱和色，叠在 `HologramCard` 自发光青白纹理上呈过曝青绿矩形板；而下方 [VisualBoardState.cs#L304-L325](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L304-L325) 的 3D `CardIdLabel`（`characterSize = 0.028`）在远景俯视视角下压缩成不可辨识的几个白点，远不及直接把清晰卡名/框纹绘制进动态共享贴图或可读高对比铭牌。
    2. **召唤光环实为实心不透明圆饼（`05`、`06`）**：[VisualBoardState.Support.cs#L199-L214](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L199-L214) 创建了一个实心扁平 `PrimitiveType.Cylinder`，上贴 `URP/Lit` 纯色半透明材质，在 Bloom 加成后变成怪兽脚底一块实心亮青塑料圆盘，完全不是镂空符文光环（其实仓库现成有 [DuelVfxTextures.RuneCircle](../client/UnityProject/Assets/Game/VFX/DuelVfxTextures.cs#L13)！）。
    3. **场地魔法卡压盖对手 `除外 0` 标签（`02`）**：对照 [BoardLayoutConfig.asset#L152-L165](../client/UnityProject/Assets/Game/Arena/BoardLayoutConfig.asset#L152-L165)，`P1 Banished` 在 `(-6.8, 0.05, -0.2)`，`P1 Field` 在 `(-6.8, 0, 2)`，但横放躺倒的场地卡板长 `1.75` 且因 180° 旋转视角透视遮挡或偏移，再加上 3D 除外交叠文字与 `P0 Grave` 靠近，`02` 截图中绿框卡片直接贴盖了 `除外 0`；同时 `P0 Grave` (`6.8, 0, -2`) 与 `P1 Banished` (`-6.8, 0.05, -0.2`) 等区域文字 `TextMesh` 依然被倾斜透视压扁糊成毛刺字（`VisualBoardState.Support.cs#L28-L42`）。
    4. **俯视天空盒实为深黑死板**：[ArenaVisuals.cs#L186-L195](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L186-L195) 用 `Skybox/Procedural` 把 `_SkyTint` 和 `_GroundColor` 设成 `RGB (0.004, 0.008, 0.024)`，因为决斗盘相机是从上往下看（视线指向下半球 `_GroundColor`），全屏 90% 面积在主相机眼里就是近似纯黑的 `RGB(0, 2, 10)`！
    5. **平放魔陷碰撞盒经 90° X 旋转变成竖墙 & 异步加载 `PendingCard` 过期覆写**：
       - [VisualBoardState.cs#L281-L282](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L281-L282) 把 `Location == 8` 的 `Root` 做了 `Quaternion.Euler(90, yaw, 0)`，同时 [VisualBoardState.Support.cs#L128-L130](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L128-L130) 给同一个 `Root` 配 `hoverCollider.size = new Vector3(1.3f, .25f, 1.75f)`（本地扁平！）—— 被 90° X 旋转后，这个扁盒在世界空间立即变成**竖直立在魔陷格子上方的 `1.75m` 高空气墙**！
       - [VisualBoardState.cs#L257](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L257) 持续更新显示但**未同步刷新 `view.PendingCard = card; view.PendingYaw = yaw;`**，当怪兽在 Addressables 异步加载期间从攻击表示变为守备表示，加载完成回调 [VisualBoardState.Support.cs#L155-L156](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L155-L156) 会用出生帧的旧 `PendingCard` 把新表示覆写回旧态！
- **② 根因分析**：
  - 多处以“凑合几何体 + 凑合参数”快速收尾（用 `Cylinder` 当光环、用近全黑 `_GroundColor` 当深空背景、用 `Root` 整节点旋转却按未旋转坐标系写碰撞体尺寸），未按决斗俯视透视视角做真机审美与射线精确调优。
- **③ 改造方向与具体实施方案**：
  1. **美化召唤地面符文光环与 Tier 3 怪兽/魔陷辨识度**：
     - 将 `UpdateGroundRing` 中的 `Cylinder` 改为横躺 `Quad`（`localScale = (2.1f, 2.1f, 1f)`, 绕 X 轴 `90°`），材质改用 URP Unlit 透明叠加 + **`DuelVfxTextures.RuneCircle` 贴图** + 缓慢自转，立刻把“实心亮青塑料饼”变为精致镂空旋转召唤法阵！
     - Tier 3 表侧平放/竖立卡板：在 `VisualBoardState` 为卡板增加独立可读的卡种色带（怪兽金橙 / 魔法翠绿 / 陷阱玫红 / 灵摆等）与面向相机微抬 `18°` 的世界空间 `Canvas`/清晰铭牌（提高 `CardIdLabel` `characterSize` 至 `0.055` 或仅用于悬停提示/特写隐藏，避免远景噪点化），让场上的魔陷与 Tier 3 卡一眼分明不糊成亮青板。
  2. **清理碰撞体局部旋转与 `PendingCard` 状态同步**：
     - 在 [VisualBoardState.Support.cs#L128-L130](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L128-L130) 把 `hoverCollider` 放到独立的未旋转节点下或与卡板旋转一致（魔陷和里侧怪兽平躺时把未旋转子节点的 `BoxCollider` 对齐世界平躺盒 `(1.3f, 0.25f, 1.75f)`），同时在 `ApplyMonsterPresentation` 顶部更新 `view.PendingCard = card; view.PendingYaw = yaw;`！
  3. **调整 `Field` 与 `Banished` 布局间距 + 星空梯度背景**：
     - 在 `BoardLayoutConfig.asset` 与 `DuelArenaPlayModeCheck` 布局校验中将 `Banished` 沿 Z 轴稍微外移/内收或调宽 `Field` X 轴（如 `x = ±7.3f` vs `Banished` 与 `Grave` 在外侧列错开 `2.8m` 以上），确保场地卡绝对不遮挡 `除外 N`；为 `ArenaVisuals` 的天空盒 `_GroundColor` 增设带有深邃星云蓝紫渐变与外围星环光点的低耗星穹网格（而非近纯黑 `0.004`），维持单次合批渲染且彻底告别“纯黑空盒”！
- **④ 预期效果**：
  - 决斗盘呈现深邃星海背景，每只 3D 怪兽脚下踏着清晰旋转的镂空能量符文环，Tier 3 怪兽与魔陷按卡种呈现精致卡框与可读标签，魔陷点击悬停准确不误触空气墙。
- **⑤ 量化验收标准与预计工作量**：
  - `-visualBoardCheck` 新增“异步加载途中攻转守/守转攻不回退”、平躺魔陷射线命中精确度、`Field` 与 `Banished` 屏幕投影 0 重叠断言；实机决斗截图可见镂空符文圈、星穹梯度底色与清晰卡面。预计 **0.7 人天**。

---

#### `R3-P1-04`：场景静态强引用双份打包 Addressables 未清除，且工厂销毁误杀跨场景共享缓存

- **① 问题现象与代码铁证**：
  - [DuelArena.unity#L2017-L2029](../client/UnityProject/Assets/Game/Arena/DuelArena.unity#L2017-L2029)：场景中挂载的 `MonsterVisualFactory` 组件依然在 YAML 里静态序列化了完整的 6 条 `monsterPrefabs` 引用（`90000001`~`90000005` & `90000009`）！这意味着**Build 时 Unity 不仅会把 6 只怪兽编进 `Addressables` asset bundle，还会同步打进 `DuelArena.unity` 场景内建资产流，造成整份 3D 模型+贴图被强制双份打包及开场预加载（Addressables 减包失灵）**。
  - [MonsterVisualFactory.cs#L257-L264](../client/UnityProject/Assets/Game/Presentation/MonsterVisualFactory.cs#L257-L264)：
    ```csharp
    private void OnDestroy()
    {
        ReleaseAll();
        foreach (var material in gpuCompatibleMaterials.Values)
            if (material != null) Destroy(material);
        gpuCompatibleMaterials.Clear();
        toonTemplate = null;
    }
    ```
    注意 `gpuCompatibleMaterials` 和 `toonTemplate` 是 **`static` 静态字典**（大厅的 `LobbyMonsterPreview` 与图鉴 `MonsterGalleryUi` 在切换场景时也在调用静态方法 `PreparePreviewModel()` 写入/复用该字典），每次离开 `DuelArena` 时实例方法 `OnDestroy()` 直接把整个静态材质池 `Destroy()` 销毁！这在多局切换后不仅破坏了大厅预览共享缓存，还会引发下局回归重新建 20+ 份材质的冗余分配（若不在 `Resources.UnloadUnusedAssets()` 中清理就成尖峰隐患，且刚返大厅时若大厅模型正共用其中某个 `cardId` 缓存材质，会直接变粉紫缺失材质！）。
- **② 根因分析**：
  - `T9` 只把 Addressables 资产列表填进 Group，忘了清掉场景原本留存的 `monsterPrefabs` 兜底引用；并将跨场景共享静态池交由单场生命周期的实例 `OnDestroy()` 摧毁。
- **③ 改造方向与具体实施方案**：
  1. 清空 [DuelArena.unity#L2017-L2029](../client/UnityProject/Assets/Game/Arena/DuelArena.unity#L2017-L2029) 中 `MonsterVisualFactory.monsterPrefabs` 的 6 条静态 Prefab 强引用（设为 `monsterPrefabs: []`），仅保留 `hologramPrefab` 及纯运行时 `Addressables.InstantiateAsync("monster/<id>")` 加载路径，使真包内 6 只怪兽只存在于 `aa/Standalone*/*.bundle` 之中；并注意 `MonsterGalleryCatalog` 若仍在 `Resources/` 下静态序列化全量 Prefab 也要评估按需引用或保持与 Addressables 对齐（先确保 `DuelArena` 进场零静态全怪兽拖曳）。
  2. 重构 `gpuCompatibleMaterials`：将缓存键统一与拥有者生命周期隔离，或随进程生命周期通过 `[RuntimeInitializeOnLoadMethod]` 在退出时统一清理、运行时跨大厅/图鉴/战场安全复用，严禁战场 `OnDestroy()` 去毁还在大厅预览使用的材质；同步确认 10 局冷热态材质数量维持零增长。
- **④ 预期效果**：
  - 消除 6 只怪兽双重打包冗余，Addressables 真正承担独占式怪兽加载；大厅预览与多局往返切换永远 0 材质丢失、0 重复重建。
- **⑤ 量化验收标准与预计工作量**：
  - `DuelArena.unity` YAML 内 `monsterPrefabs: []`（0 静态引用）；`-visualBoardCheck` 与 10 局压测保持 `PeakActiveAddressableHandles > 0`、`ActiveAddressableMonsterHandles == 0`、`tenDuelMaterialGrowth <= 2`，返大厅后王牌模型贴图完好无粉材质。预计 **0.25 人天**。

---

#### `R3-P1-05`：服务端 `SanitizeVisualEvents` 残留 `!= 0xA` 位掩码误判与同批次槽位边界风险

- **① 问题现象与代码铁证**：
  - [DuelWorkerSession.cs#L240-L245](../server/duel-worker/DuelWorkerSession.cs#L240-L245)：
    ```csharp
    case PositionChangeEvent position:
        result.Add(new VisualEvent { Type = "position",
            Code = visible.Contains((position.Controller, position.Location, position.Sequence)) && position.Current != 0xA ? position.Code : 0,
            ...
    ```
    OCGCore 的 `Position` 是位掩码：`FACEUP_ATTACK = 0x1`、`FACEDOWN_ATTACK = 0x2`、`FACEUP_DEFENSE = 0x4`、`FACEDOWN_DEFENSE = 0x8`（`FACEDOWN = 0xA` 是 `0x2 | 0x8` 组合掩码，里侧守备传出的单独值是 **`0x8` 而非 `0xA`**！）。判断里侧卡必须使用 **`(position.Current & 0xA) == 0`**，写 `!= 0xA` 面对所有里侧守备（`0x8`）与里侧攻击（`0x2`）都会判成 `true`！
  - 同理，`MoveEvent`（`#L234-L238`）与 `CardLocationEvent`（`#L247-L252`）仅靠查询**本批步进结束时终态**的 `visible` 集合：若同一批次先翻开一张敌方卡触发再立刻送入/盖回同坐标另一张卡，或卡由墓地（公开）被弹回对手手牌/里侧盖放而同一序列号复用，仅看终态 `(controller, location, sequence)` 可能与事件发生时刻 `Current` 的位置/表示不一致。
- **② 根因分析**：
  - 沿用了二轮写法中把组合常量 `0xA` 当成枚举等值比较的错法，而 [DuelWorkerSessionTests.cs#L129-L166](../engine/Duelverse.Tests/DuelWorkerSessionTests.cs#L129-L166) 正好没有在真实启发式双 AI 对局中碰到“同一格盖伏发生表示变更为 `0x8` 同时终态尚未清理可见集”的极端夹具。
- **③ 改造方向与具体实施方案**：
  1. 在 [DuelWorkerSession.cs#L240-L245](../server/duel-worker/DuelWorkerSession.cs#L240-L245) 把 `position.Current != 0xA` 修复为 **`(position.Current & 0xA) == 0`**，并在 `MoveEvent` 显式加条件 `(move.Current.Position & 0xA) == 0`（对 `move.Current.Controller != viewer` 的情况双重保险，防止卡从表侧变更/被覆盖于同一位置时暴露卡号）。
  2. 在 [DuelWorkerSessionTests.cs](../engine/Duelverse.Tests/DuelWorkerSessionTests.cs) 新增精准回归单测：构造 `PositionChangeEvent` 从 `0x1 -> 0x8`、从 `0x8 -> 0x1` 以及同槽位表侧换里侧的真实边界序列，强制断言所有对手里侧事件 `Code == 0`。
- **④ 预期效果**：
  - 从底层位掩码逻辑彻底杜绝 OCGCore `0x8` 里侧守备或槽位复用引起的一丝信息泄露可能。
- **⑤ 量化验收标准与预计工作量**：
  - `dotnet test engine/Duelverse.sln`（含新增 3 项服务端迷雾边界单测）100% 通过。预计 **0.2 人天**。

---

#### `R3-P1-06`：88 个改动未提交导致双端 `build-manifest.json` SHA 失真 + `t9` 冷启动路径写错

- **① 问题现象与实测/代码铁证**：
  - `git status -s` 存在 **120 条工作区差异（88 修改/删除 + 32 未跟踪）**，而 [DuelversePlayerBuilder.cs#L241-L273](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L241-L273) 直接运行 `git rev-parse HEAD` 把 `ae76dc9277edbb1479407d48a4d53c5485cdb23f` 写入双端 `build-manifest.json` —— 但 `ae76dc9` 实际上是包含二轮 6 个 P0 漏洞的旧提交，使外部无法从产物溯源其真代码版本，更无法保证 CI 或 Clean Clone 从该 SHA 复现一模一样的包！
  - [t9-release-gate.md#L101](../docs/validation/t9-release-gate.md#L101) 与 [09-remediation-acceptance-audit.md#L590](09-remediation-acceptance-audit.md#L590) 均声称“清空 `~/Library/Application Support/com.duelverse.game` 后验证只读包首次冷启动”；但实际运行时 `PlayerSettings` 为 `Duelverse/Duelverse`（本轮实测 `Player.log` 与 `t9-macos-smoke.log#L11` 输出 `Replays/duel-*.dvr` 均位于 `~/Library/Application Support/Duelverse/Duelverse/`），清空 `com.duelverse.game` 根本没清到真实持久化目录！且 `-duelverseSmoke` 并未走构筑器触发 `duelverse_user.db` 拷贝。
- **② 根因分析**：
  - `DuelversePlayerBuilder` 未检查 `git status --porcelain`（未记录 `gitDirty` 且不拦截脏树出包）；写文档时凭猜测填写了 Bundle ID `com.duelverse.game` 作为 macOS Application Support 子目录。
- **③ 改造方向与具体实施方案**：
  1. 在 [DuelversePlayerBuilder.cs#L241-L282](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L241-L282) 为 `BuildManifest` 增设 `gitDirty` 布尔字段（检测 `git status --porcelain`），**正式发版模式若检测到 `gitDirty == true` 直接拒绝出包或打印强报错提示先提交干净版本**。
  2. 待本次三轮所有修改完毕后，执行完整 Clean Commit 提交代码，再由干净工作区统一重建 `release-macos-arm64` 与 `release-windows-x64`。
  3. 修正 `t9` / 终极放行冷启动检测：在全新临时 `HOME` 下运行带 `OpenDeckBuilder()` 或显式触发 `ContentCatalogService.EnsureUserDatabase` 的测试（或扩展 `-duelverseSmoke` 顺带校验首次拷出可写库 + 建表写删），确认真实目录 `~/Library/Application Support/Duelverse/Duelverse/duelverse_user.db` 首次冷启动权限为 `0644` 且 `sqlite3` 可写，并更新文档精确口径。
- **④ 预期效果**：
  - 每一份发布包都能与一个干净 Git Commit 一对一字节级可复现追溯，冷启动隔离验证零自欺目录错位。
- **⑤ 量化验收标准与预计工作量**：
  - 双端 `build-manifest.json` 均带 `"gitDirty": false` 且 `gitSha == 当前 HEAD`；独立临时 `HOME` + `chmod -R a-w Duelverse.app` 实测真实产出可读可写 `0644` 库 `SQLITE_WRITE_OK`。预计 **0.35 人天**。

---

### 3.3 P2 工程合规与自动化验证缺口（4 项）

---

#### `R3-P2-01`：SIL OFL 1.1 `NotoSansSC-OFL.txt` 未随包复制到 `StreamingAssets/Duelverse/notices/`

- **① 问题现象与代码铁证**：
  - [THIRD_PARTY_NOTICES.md#L25](../THIRD_PARTY_NOTICES.md#L25) 明确声明随包附带 `NotoSansSC-Regular.otf` 的许可位于 `client/UnityProject/Assets/Game/UI/Resources/Fonts/NotoSansSC-OFL.txt`。
  - 但实际检查已打包的 `Duelverse.app/Contents/Resources/Data/StreamingAssets/Duelverse/notices/`，里面只有 `AGPL-3.0.txt`、`WindBot-*`、`ocgcore-LICENSE.txt`、`third_party/` —— **缺少 `NotoSansSC-OFL.txt`！** 因为 [DuelversePlayerBuilder.cs#L156-L179](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L156-L179) 未把该 `.txt` 拷贝进 `notices/`，严格按 SIL OFL 1.1 第 2 条“再分发须保留原文版权与 OFL 许可证文本随包分发”存在微小合规疏漏。
- **② 根因分析**：
  - 添加字体资产到 `Resources/Fonts/` 时写了 `THIRD_PARTY_NOTICES.md` 但遗漏同步 `DuelversePlayerBuilder.CopyPlayerContent()` 的复制语句。
- **③ 改造方向与具体实施方案**：
  - 在 [DuelversePlayerBuilder.cs#L164](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L164) 追加：
    `File.Copy(Path.Combine(Application.dataPath, "Game/UI/Resources/Fonts/NotoSansSC-OFL.txt"), Path.Combine(notices, "NotoSansSC-OFL.txt"));`
    并在 `build` 收尾校验该文件真实存在且非空。
- **④ 预期效果**：
  - 双端发布产物内的 `notices/` 目录 100% 完整遵守 SIL OFL 1.1 与所有第三方许可证要求。
- **⑤ 量化验收标准与预计工作量**：
  - 双端构建目录 `notices/NotoSansSC-OFL.txt` 存在且与源码仓库 SHA256 一致。预计 **0.1 人天**。

---

#### `R3-P2-02`：仅 1/6 怪兽配音频轨 + 3D 图鉴“破坏”按钮未演示 Toon 溶解视觉效果

- **① 问题现象与代码铁证**：
  - 检查 `content/packs/astral_genesis/presentations/*.json` 全部 11 份演出 JSON 发现：**只有《星辉剑龙》（`90000001`）专属的 `summon_astral_dragon.json`、`attack_astral_burst.json`、`abort_astral_dragon.json` 含 `audio` 轨道；通用模板 `summon_light.json`、`summon_dark.json`、`attack_light.json`、`attack_dark.json`、`charge_light.json`、`charge_dark.json` 均无任何 `audio` 轨道**！因此除 `90000001` 外，其余 5 只 3D 怪兽及全部 Tier 3 卡在图鉴与实战中召唤、蓄力、攻击全程 100% 静音！
  - [MonsterGalleryUi.cs#L144-L148](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L144-L148)：图鉴点击“破坏”只触发 `currentAnimator.SetTrigger("Destroy")`，却未调用 `MonsterDissolveEffect.Begin(currentModel, .8f)`（且 `SelectMonster`/`PlayAction(Idle)` 时也没重置 `_Dissolve = 0`），导致图鉴中点“破坏”看不见本工程重点打造的 Toon 燃烧溶解效果。
- **② 根因分析**：
  - T9 为过 `-audioPresentationCheck` 只校验“已作者化的 `audio.action` 字符串有效”，未检查通用属性模板覆盖率；图鉴破坏按钮沿用了早期只有骨骼动画的写法。
- **③ 改造方向与具体实施方案**：
  1. 为 `summon_light/dark.json`、`charge_light/dark.json`、`attack_light/dark.json` 分别补齐 `summon_light`/`summon_dark`、`charge`、`beam` 与 `impact` 音频轨，让所有 6 只 3D 怪兽均具备召唤/蓄力/发射/冲击完整声效。
  2. 在 `MonsterGalleryUi.PlayAction(Destroy)` 调用 `MonsterDissolveEffect.Begin(currentModel, .8f)`；在切换到 `Idle` / 重选怪兽 / 启动其他动作前统一把模型网格 `_Dissolve` 归 `0`。
- **④ 预期效果**：
  - 图鉴里 6 只怪兽全部发声且点击“破坏”立刻燃起橙焰渐消；实战全卡组拥有对称完整的音画同步体验。
- **⑤ 量化验收标准与预计工作量**：
  - 6 份通用动画 JSON 均含有效 `audio` 轨且全部能过 `-audioPresentationCheck`；`MonsterGalleryUi` 测试“破坏”可测得 `_Dissolve >= 0.99`。预计 **0.25 人天**。

---

#### `R3-P2-03`：自动化门禁 5 类“假绿”新盲区复盘

- **① 问题现象与汇总**：
  1. **零宽/裁剪文字不报错**：`MonsterGalleryUi` 6 钮 0px 宽空白、`DuelHud` 墓地行 0px 宽空白、`PresentationControlOverlay` 速度提示超出底缘，相关 PlayMode 测试全部通过；
  2. **活体 Toon 斑点不报错**：[ToonShaderPlayCheck.cs#L58](../client/UnityProject/Assets/Editor/ToonShaderPlayCheck.cs#L58) 只检查 `i == 1` 半溶解有暖斑，完全没验 `i == 0` 必须 0 斑点；且 [AttackPresentationPlayCheck.cs#L94](../client/UnityProject/Assets/Editor/AttackPresentationPlayCheck.cs#L94) 在 Abort 把龙溶解到 `1.0` 后紧接着播 Attack 居然从隐形龙体内往外喷条形码光束，自身未把 `_Dissolve` 复归 `0`！
  3. **18 像素召唤阵即算过关**：[DuelVfxGraphPlayCheck.cs#L64](../client/UnityProject/Assets/Editor/DuelVfxGraphPlayCheck.cs#L64) 仅设阈值 `pixels < 5`，使 256×256 画幅中只亮 `18` 个像素的 `SummonCircle_Light` 也放行；且从不检测光束连续性或黑底灰边污染；
  4. **攻宣测试混用大厅场景与相机**：[07-attack-barcode-beam-black-halo.png](validation/audit-r3/07-attack-barcode-beam-black-halo.png) 暴露 `-attackPresentationCheck` 直接在开启状态的 `Lobby` 上叠加渲染，未切空舞台场景；
  5. **3D 回放与构筑器只检顶栏局部，不检全体兄弟/跨组件矩形冲突**：`ReplaySessionController` 新增后从未加入任何 `UiGeometryCheck` 断言，构筑器 `Viewport` vs `清空` 垂直重叠 27px 也从没校验。
- **② 根因分析**：
  - 自动化测试只跟随已修复点“打补丁式加一条”，缺少“全组件无重叠/所有非空文本可视面积非零/活体零杂斑/空舞台测试环境”的全局兜底守则。
- **③ 改造方向与具体实施方案**：
  - 将上述 5 条沉淀进 `UiGeometryCheck`（新增 `RequireAllTextsVisible(root)`）、`ToonShaderPlayCheck`（`intactBurns == 0`）、`DuelVfxGraphPlayCheck`（阈值提高到 `>= 250` 且增 `Beam` 连续扫描线检测）、`AttackPresentationPlayCheck`（开跑前建干净隔离舞台且 Attack 前重置 `_Dissolve=0`）与 `ReplayTheatrePlayModeCheck`（对 `ReplayBar` 全按钮与 `DuelHud` 跑几何防叠断言）。
- **④ 预期效果**：
  - 彻底堵死本轮出现的所有回归盲区，后续任何 UI/Shader/VFX 改动都会在数秒内被门禁当场拦截。
- **⑤ 量化验收标准与预计工作量**：
  - 故意制造零宽 `Text`、`_Dissolve=0` 暖斑或 `ReplayBar` 重叠时对应 PlayMode Gate 必红灯失败；修复后全绿 `0 Error / 0 Warning`。预计 **0.3 人天**。

---

#### `R3-P2-04`：原生 Windows 真机联机与 Wine 1280×800 边距复核 + 历史 `.progress` 索引清理

- **① 问题现象与依据**：
  - 与 T9 文档诚实标注一致，本机受限于苹果芯片 macOS 环境，尚未在**原生 Windows 10/11 真机**实跑本地对局与 macOS-Windows 跨端联机（当前由 Ubuntu amd64 + Wine 9.0 + Xvfb 验证覆盖）。
  - 同时审阅 [verify_windows_wine.sh#L108](../tools/verify_windows_wine.sh#L108)：脚本只在 `arena` 检查顶部 `1280x240+0+0` 亮像素并已通过（[t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png) 实拍可见），建议顺带在非 16:9 常见窗体（如 `1280×720` 与 `1280×800`）复查底缘 `己方 LP` 留白与完整可读性（Wine 图 bottom 贴边）。
  - 此外 `.gitignore` 虽然最后新加了 `docs/validation/*.progress` 与 `*.peak`，但历史已经被 `git add` 追踪的 `docs/validation/audit/*.progress`、`t54-performance.json.progress`、`t54-player.log.peak`、`t8-performance.json.progress`、`t9-performance.json.progress` 仍留在仓库，应通过 `git rm --cached` 或统一清理收口。
- **② 根因分析**：
  - 跨平台物理真机条件约束，以及前期提交先把中间过程 `.progress` 加入了 Git 跟踪。
- **③ 改造方向与具体实施方案**：
  - 备好原生 Windows 真机快速验收操作手册（跑通启动、大厅汉字、构筑保存、并与 Mac 启动同局 `Gateway` 对战 1 局）；在仓库收尾 Commit 时一并移除多余过程文件 `*.progress` / `*.peak` 或停止跟踪。
- **④ 预期效果**：
  - 仓库文档产物零冗余噪音，且具备可一键交付 Windows 真机核验的完备闭环说明。
- **⑤ 量化验收标准与预计工作量**：
  - `git ls-files "*.progress" "*.peak"` 为空；Wine 在 `1280×720` 与 `1280×800` 下上下底边均保留清晰可读 LP 条；在具备 Windows 真机时按手册补全最终签名放行记录。预计 **0.2 人天**（不含购置/借用 Windows 真机外部等待）。

---

## 第四章：三轮整改快速冲刺路线图（约 3.8 人天一次性收口）

由于底层引擎、纯 C# 核心、Go 服务端、字体基座、性能帧率与音频底层全部已经稳固，三轮剩余工作全部属于**聚焦、高精准度外科手术式修复**，按以下三个串联里程碑推进约 **3.8 人天**即可干净提请终极放行：

```mermaid
flowchart TD
    S0["三轮复验基线: 88改未提交工作区 (有条件不通过: 4 P0 + 6 P1 + 4 P2)"] --> R3_1
    subgraph R3_1["Milestone R3-1: 4项 P0 视觉与交互阻断清零 (~1.35 人天)"]
        direction TB
        P0A["R3-P0-01: 修复图鉴6钮与墓地行 0px 宽 Text (四边Stretch + 边距)"]
        P0B["R3-P0-02: Toon Shader 加 dissolve 大于 0.001 门控 + 活体0斑点断言"]
        P0C["R3-P0-03: 修正 BeamPixel 方向/Additive/BeamLength 接线与图鉴正前方目标"]
        P0D["R3-P0-04: 重构 3D 回放条避开 LP/手牌 + 修复 160px 叠字 + ESC 相机复位"]
    end
    R3_1 --> R3_2
    subgraph R3_2["Milestone R3-2: 联机、战场表现、Addressables 与位掩码安全收口 (~1.85 人天)"]
        direction TB
        P1A["R3-P1-01/02: 局内瞬断独立状态与隐藏红条 + 速度文字高/0GC + 构筑器间距 + 图鉴舞台隔离"]
        P1B["R3-P1-03: 镂空符文地面环 + Tier3卡框色带 + 碰撞箱分离旋转 + PendingCard同步 + 星穹底景"]
        P1C["R3-P1-04/05: 清理 DuelArena 静态怪兽引用 + 安全材质生命周期 + 服务端 0xA 按位与掩码"]
    end
    R3_2 --> R3_3
    subgraph R3_3["Milestone R3-3: 合规提交、测试防呆与洁净双端终审放行 (~0.80 人天)"]
        direction TB
        P2A["R3-P1-06 & P2-01/02: build-manifest 增设 gitDirty 门控 + 随包 NotoSansSC-OFL.txt + 全卡音频与溶解"]
        P2B["R3-P2-03/04: 补全 5 大 PlayMode 盲区断言 + 清理历史 .progress 索引 + 提交干净 Commit"]
        CHK["基于干净 HEAD 重建双端正式包并跑通 R3-CHK-01 ~ R3-CHK-06"]
    end
    R3_3 --> PASS["✅ 正式版放行 (Release Ready)"]
```

| 里程碑 | 包含问题编号 | 预计工时 | 核心交付与验收里程碑 |
| :--- | :--- | :---: | :--- |
| **Milestone R3-1** | `R3-P0-01`、`R3-P0-02`、`R3-P0-03`、`R3-P0-04` | **~1.35 人天** | 图鉴 6 钮与墓地文字全部可读、全游戏存活怪兽彻底消除 Toon 病毒斑、必杀升级为无黑边连续光柱且图鉴正面发射、3D 回放控制条零遮挡零叠字。 |
| **Milestone R3-2** | `R3-P1-01`、`R3-P1-02`、`R3-P1-03`、`R3-P1-04`、`R3-P1-05` | **~1.85 人天** | 联机重连横幅自动消失、速度标签常显且 0 GC、构筑器排布清零压框、3D 决斗盘符文光环+可读卡面+星穹渐变背景、场景不再双份打包、`0xA` 按位与彻底封口。 |
| **Milestone R3-3** | `R3-P1-06`、`R3-P2-01`–`04` | **~0.80 人天** | 合规文件齐全、6 怪兽音画齐全、5 大测试防呆全面护航、提交干净 Git Commit 后重建唯一双端产物并通过终审全目视门禁。 |

---

## 第五章：三轮终极发版放行核验表（`R3-CHK-01` ~ `R3-CHK-06`）

只有在完成第四章整改、清理索引并**提交到干净 Git Commit** 后，于该提交产物上**100% 目视截屏与命令行全绿通过**以下全部 6 项，方允许正式签发发布许可：

- [ ] **R3-CHK-01（干净 Commit 与可复现双端构建清单）**：工作区 0 未提交代码改动（清理历史多余 `.progress`/`.peak`），`build-manifest.json` 显示 `gitDirty: false` 且 `gitSha == HEAD`；`StreamingAssets/Duelverse/notices/` 完整含 `NotoSansSC-OFL.txt`；`DuelArena.unity` 不再静态序列化 `monsterPrefabs`；独立 `HOME` + `chmod -R a-w Duelverse.app` 冷启动对 `~/Library/Application Support/Duelverse/Duelverse/duelverse_user.db` 写库返回 `SQLITE_WRITE_OK`。
- [ ] **R3-CHK-02（全屏 UI 可读性、零重叠与 3D 舞台隔离）**：实拍打开正式包与 PlayMode 界面检查：图鉴 6 枚列表钮与墓地 15 行均渲染完整清晰汉字、按钮与控制条无重叠（`UiGeometryCheck` 全绿）；构筑器 `Viewport` 底部与“清空”间距 `>= 20 px`；决斗盘右上“演出速度：1x”清晰可读；图鉴舞台移至 `y = -4000` 无后景渗透且 6 模型均完整入画。
- [ ] **R3-CHK-03（Toon 零杂斑与 3D 决斗盘美学达标）**：实拍大厅、图鉴、决斗盘存活怪兽全无 `_Dissolve=0` 杂色荧光斑（`ToonShaderPlayCheck` 明文断言 `intactBurns == 0`）；破坏时平滑显现灼烧边缘；决斗盘展示镂空符文圈、可区分颜色与文字的卡面、非重叠的`除外`区域与深邃星海背景，平躺魔陷射线精确且异步表示变化不回退。
- [ ] **R3-CHK-04（真正连续无黑边必杀光束与全卡音频）**：`-duelVfxGraphCheck` 全部 10 份 VFX Graph（含 `SummonCircle_Light`）像素 `>= 400`；`DuelArena` 实战及图鉴必杀实拍截图展示**无黑晕、无条形码、长度严格受控至 Target 且从正前方发射**的高能光束；全部 6 只核心怪兽的召唤/蓄力/攻击模板均具备非 440Hz 差异化音频且通过 `-audioPresentationCheck`。
- [ ] **R3-CHK-05（真 3D 回放与局内无缝联机体验）**：进入 3D 回放剧场实拍确认底部 `己方 LP` 与手牌 100% 无遮挡，回放条内部控件与状态文本 0 重叠、按钮居中、按 `ESC` 复位观战视角；服务端新增 `0x8` 按位与防迷雾单测 `.NET` 全绿；局内网络瞬断能正常恢复并自动消除顶部“网络重连中…”红条，取消/杀 Gateway 中文提示保持全绿。
- [ ] **R3-CHK-06（双端包门禁、Wine/真机与性能红线保持）**：`tools/verify_windows_wine.sh` 在只读挂载下跑通本地对局且 `lobby.png`/`arena.png` 全文清晰（含底部 LP 未裁切）；M1 Pro 10 局压测仍维持 **`>= 60 FPS`（实测 `~300 FPS`）、1% Low `>= 45 FPS`、Batches `<= 200`、十局内存增长 `<= 150 MiB`、Addressables 峰值 `> 0` 且返大厅 `= 0`、0 Error / 0 Warning**；原生 Windows 真机联机项如仍未在本机条件运行，则在发版清单保持透明注明。
