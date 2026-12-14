# 第九章：整改后二轮实机验收审计与深度优化方案（PC 历史基线归档）

> [!NOTE]
> **历史阶段归档与移动端战略转向说明（2026-12-12）**：
> 本章完整保留桌面端二轮独立开盒复验及 T9 整改收口记录（`ae76dc9` → `t9-release-gate`），作为 PC 端 `301.32 FPS / 138 测试全绿` 底座的历史实证档案。
> **当前项目最终交付目标已统一转向移动端（Android `arm64-v8a` 首发）**，在 100% 复用既有核心玩法的同时执行 **RAM ≤ 512 MB、CPU ≤ 20%、Disk ≤ 1 GB** 极限红线；迁移施工蓝图与移动端测试集请直接参阅 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 与 [12-mobile-verification-test-cases.md](12-mobile-verification-test-cases.md)。

> **文档定位**：
> 本文档针对 [08-acceptance-audit-and-remediation.md](08-acceptance-audit-and-remediation.md) 提出 19 项审计问题后完成的三轮源码整改（提交 `8bf1a2b` → `a57fdb4` → `ae76dc9`）与 [t8-release-gate.md](validation/t8-release-gate.md) 发版结论，展开**第二轮独立实机开盒复验**。
> 复验严格遵循 **AGENTS.md 架构与性能红线**、实际启动打包产物 `Duelverse.app` 观察真实画面、驱动 Unity 6 图形模式 PlayMode 逐帧截屏对比，并结合源码边界审计，**全面列出新发现与未闭环的 19 项问题、精确根因、改造方向、预期效果与量化验收标准**。
> 历史一轮基线（`22bdba7`）记录完整保留于 [08-acceptance-audit-and-remediation.md](08-acceptance-audit-and-remediation.md) 供前后对照。

> **二轮总结论（2026-12-12 复验）：有条件不通过（Conditional Reject）**。
> 底层引擎、测试基座与 M1 Pro 渲染帧率已达标，但实机开盒与源码复核暴露出 **6 项 P0 阻断缺陷（含 1 项联机信息迷雾安全回归、1 项 Windows 全屏无字、1 项核心必杀特效仍为“纯黄圆点串”且音效 100% 退化、1 项 3D 回放泄露常驻 Canvas、1 项只读包首次拷库权限继承、1 项 `Builds/` 正式包过期）、8 项 P1 严重功能/视效/架构缺口、5 项 P2 工程与验证口径问题**，当前**不可作为可游玩/可宣发版本正式发布**。

> **整改收口状态（2026-12-12 完成）**：上文 19 项问题已全部按各自的量化验收标准完成整改，当前结论更新为 **通过（Release Ready）**。6 项 P0、8 项 P1、5 项 P2 共 **19/19 闭环**；[t9-release-gate.md](validation/t9-release-gate.md) 中的 `R2-CHK-01` ~ `R2-CHK-08` 全部通过。前文第一至四章保留二轮审计时的原始现场、问题定义与改造方案，作为整改前后对照，不随后续收口改写。唯一保留的环境限制是**原生 Windows 10/11 真机双端联机未在本机执行**，已由增强版 Wine 端到端对局与 macOS 真双进程 `kill -9` 重连覆盖主要风险，并在 Gate 文档中如实标注。

---

## 第一章：复验基线、实测方法与一轮整改真实核查

### 1.1 二轮复验基线与实际产出结果

| 维度 | 2026-12-12 本次复验实测结果 | 对照一轮（`22bdba7`）变化 |
| :--- | :--- | :--- |
| **Git 基线** | `master` @ `ae76dc9`（包含 `8bf1a2b`、`a57fdb4`、`ae76dc9`），初始工作区干净 | 新增 3 轮整改提交 |
| **轻量工具链** | 运行 [check_env_macos.sh](../tools/check_env_macos.sh) **16/16 项全绿**（已补入 Blender 5.2.5 CLI 检查，无 35GB 完整版 Xcode，可用磁盘 `273.6 GiB`） | ✅ 修复缺 Blender 检查项 |
| **整仓磁盘占用** | `6.3 GiB`（`client/UnityProject` `4.9 GiB`，其中 `Library/` `4.3 GiB`、`Builds/` `584 MiB`；`engine` `752 MiB`、`server` `199 MiB`） | 较 `9.9 GiB` 减少 `3.6 GiB`（`Builds/` 从 `4.3 GiB` 降至 `584 MiB`） |
| **纯 C# 三层与 .NET 测试** | `dotnet test engine/Duelverse.sln` **135/135 通过**（耗时 `2 s`，0 失败，`TwoRemoteClientsCompleteDuelAndOneRestoresAfterReconnect` 为 `[Explicit]` 跳过）；`Duelverse.Core`/`Protocol`/`EngineAdapter` **0 处 `UnityEngine`/`UnityEditor` 引用** | 从 133 增至 135 项 |
| **Go 联机服务端** | `cd server && go vet ./... && go test -race -count=1 ./...` 全通过（`gateway` `1.434s`、`proto` `1.382s`） | ✅ `worker.go` 已改用 `crypto/rand` 与 `select` 回收 |
| **SQLite 原创卡库** | `content/packs/astral_genesis/cards.cdb` 24 条数据，`str1..str16` **0 个 `NULL`**；`duelverse.db` 含 8 张设计表 | ✅ 保持稳固 |
| **Unity `.asmdef` 与代码体量** | Unity 侧已建 6 个 `.asmdef`（`Arena`/`VFX`/`Presentation`/`UI`/`App`/`PoC`）；自研 `.cs` 最长 `DuelSessionManager.cs` **394 行**、`PlayerPerformanceRunner.cs` **387 行**（全部 ≤ 400 行） | ✅ 补齐单向隔离与 400 行红线 |
| **macOS 签名包实体核查** | `Builds/release-macos-arm64/Duelverse.app`（`209 MiB`）为纯 `arm64` 且 `codesign --verify --deep --strict` 通过，含 `libocgcore.dylib` 与 70M `Duelverse.WindBotWorker`；**但构建时间为 `12-06 20:49`，已落后 `a57fdb4`/`ae76dc9`** | ⚠️ 仓内正式包过期（详见 `R2-P0-06`） |
| **Windows x64 包实体核查** | 仓内同时存在 `release-windows-x64`（`188 MiB`，`20:51`）与 `release-windows-x64-r2`（`187 MiB`，`23:07`），内含测试截图与日志 | ⚠️ 双目录残留 + Wine 实拍全屏无字（`R2-P0-02`/`06`） |
| **`.NET` 只读权限实测** | 本机 `.NET 8` 实测 `System.IO.File.Copy` 复制 `0444` 文件后，目标文件权限**仍为 `0444`**（非 `0644`） | ❌ 揭示只读包首次拷库隐患（`R2-P0-05`） |
| **实机画面与图形模式取证** | 实机启动 `release-macos-arm64/Duelverse.app` 并抓拍主大厅与 `Player.log`；以 Unity 6 图形界面（非 `-batchmode`）实跑 `-monsterGalleryCheck`、`-deckBuilderCheck`、`-replayTheatreCheck`（含真实 3D 决斗全程）与 `-attackPresentationCheck`，逐帧截屏归档 | 取得 8 张二轮实拍截图 + 对照 Wine 截图 |

### 1.2 已验证显著改善与必须继续保留的成果

在深入剖析现存问题前，必须客观肯定三轮整改已实打实攻克的难题，后续优化中**严禁破坏**：

1. **P1 主大厅底部溢出已彻底解决**：对照一轮截图 [01-lobby-overflow.png](validation/audit/01-lobby-overflow.png)，二轮实机 `Duelverse.app` 的底部按钮已全部收入深蓝主面板框内，标题与卡组文案也不再出现 `astral_dragon · astral_dragon` 重复。
2. **3D 怪兽图鉴“死黑视口”已消除**：`MonsterGalleryUi` 中 `viewport.color` 已改为 `Color.white`，实机已能在独立 `RenderTexture` 中渲染 3D 怪兽（虽仍有朝向与列表裁切问题，详见 `R2-P1-01`/`02`）。
3. **3D 决斗盘穿模、对手卡号镜像与特写怼脸问题明显收敛**：[VisualBoardState.cs](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L283-L306) 已隐藏出场 3D 怪兽背后的竖立卡板、CardId 标签改为面向相机的 Billboard 且显示中文卡名与实时攻防，玩家 LP 条（`y=90`）已从手牌扇中央移至左下角，`CinemachineTrackExecutor` 机位不再插入龙头。
4. **M1 Pro 渲染合批与帧率大幅达标**：通过合并 32 格位与 4 条边框网格、共享卡面纹理与 `MaterialPropertyBlock`、关闭无用 SSAO 与全屏拷贝，[t8-performance.md](validation/t8-performance.md#L13-L30) 实测 10 局均达 **322.30 FPS**（1% Low `129.84`）、最大 Batches `116`、十局内存增长仅 `1.34 MiB`。
5. **纯 C# 联机内核与进程安全修补到位**：[RemoteWebSocketAdapter.cs](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs#L246-L258) 改为队列 + 主线程 `Pump()` 派发事件；[OnlineSessionStore.cs](../client/UnityProject/Assets/Game/App/OnlineSessionStore.cs) 持久化重连凭据；[worker.go](../server/gateway/worker.go#L268-L280) 修复进程回收协程与 `crypto/rand` 对局种子。

### 1.3 第一轮 19 项审计问题（`docs/08`）真实复验核查表

| 一轮编号 | 问题描述 | `t8` 声明状态 | 二轮实机与源码复验结论 | 真实定性与对应二轮编号 |
| :--- | :--- | :---: | :--- | :--- |
| `AUD-P0-01` | 3D 图鉴黑屏、RT 泄漏、6 模型硬编码 | 已修复 | 黑屏与 RT 释放已修，但 ScrollRect 子项中心锚点导致前两只以下掉底、第 5/6 只被裁切且默认背对镜头 | ⚠️ **部分修复** → `R2-P1-01` / `R2-P1-02` |
| `AUD-P0-02` | 联机 3D 不动、跨线程、无重连 | 已修复 | 主线程 `Pump()` 与本地重连已修，但 `DuelWorkerSession.BuildVisualEvents` 新增**对手盖卡与额外卡组迷雾泄露**、`Seat 1` 镜头未翻转、发送同步阻塞 | ❌ **含 P0 安全回归** → `R2-P0-01` / `R2-P1-05` / `R2-P1-07` |
| `AUD-P0-03` | 独立包误写签名包内部 | 已修复 | 已迁至 `persistentDataPath`，但 `EnsureUserDatabase` 直接 `File.Copy` 保留源包 `0444` 只读属性，新用户首次运行会只读报错 | ⚠️ **残留 P0 隐患** → `R2-P0-05` |
| `AUD-P0-04` | 怪兽与卡板穿模、镜像字、怼脸镜头 | 已修复 | 穿模、镜像与怼脸已修，但 Tier 3 卡面变成空白青板、纯黑死寂背景、地面文字模糊、特写卡名撞进阶段条 | ⚠️ **部分修复** → `R2-P1-03` |
| `AUD-P0-05` | VFX 素色圆点、禁用 VFX Graph、压力特效遮挡 | 已修复 | 压力特效已抬到桌面上方，但 **`DuelVfxGraphBuilder` 根本未重做**，实机必杀依旧是**9 颗纯黄平面圆点串**，且 Editor/Player 分裂、光束倒穿 | ❌ **核心卖点未达标** → `R2-P0-03` |
| `AUD-P0-06` | `Builds/` 4.3GB 废包 | 已修复 | 空间降至 584 MiB，但 `release-macos-arm64` 为过期旧包，Windows 留有 `r1`/`r2` 两目录且混入大量测试日志截图 | ⚠️ **未规范收尾** → `R2-P0-06` |
| `AUD-P1-01` | 大厅溢出、卡组重名、缺 3D 展示 | 已修复 | 按钮不溢出，但 3D 龙背对玩家、选第二套卡组仍展示龙、从图鉴返回后模型缩至 1/3、仍显示英文 ID | ⚠️ **部分修复** → `R2-P1-02` |
| `AUD-P1-02` | LP 条挡手牌、无卡面、灰盒场地 | 已修复 | 玩家 LP 条不再挡手牌，但弹出卡牌详情框恰好完全压住己方 LP 条；背景纯黑、Tier 3 无文字 | ⚠️ **部分修复** → `R2-P1-01` / `R2-P1-03` |
| `AUD-P1-03` | Toon 溶解未上模型、音效正弦波 | 已修复 | ShaderGraph 缺 `_BumpMap` 等属性且静态材质缓存被大厅 `cardId=0` 污染；**`AudioTrackExecutor` 缓冲与包络 bug 叠加 JSON 命名全不匹配，100% 播 0.55s 硬截断 440Hz 蜂鸣** | ❌ **音效 100% 退化** → `R2-P0-03` / `R2-P1-06` |
| `AUD-P1-04` | 回放剧场仅 2D 文本 | 已修复 | UI 主入口仍为 2D 文本日志且暴露卡号；新加 3D 回放 `ReplaySessionController` 存在 `DontDestroyOnLoad` Canvas 永久泄露与空选崩溃，且 `-replayTheatreCheck` 从未进 3D 场景 | ❌ **含 P0 泄露/崩溃** → `R2-P0-04` |
| `AUD-P1-05` | 墓地/除外无详情、弹窗卡号 | 已修复 | 点击墓地仅列出最多 12 行纯文字名字且不可悬停看效果；2D 回放剧场仍打原始卡号 | ⚠️ **部分修复** → `R2-P1-01` |
| `AUD-P1-06` | 构筑器筛选不刷新、列表溢出 | 已修复 | 筛选文案与 3 张校验已修，但 900px 图鉴区与主卡组区重叠 125px、搜索框与属性钮重叠、卡组列表子项中心锚点下偏半屏 | ⚠️ **布局严重重叠** → `R2-P1-01` |
| `AUD-P1-07` | `QUERY_IS_PUBLIC` 与攻宣状态机 | 已修复 | `NativeStateQuery` 与 `AttackPresentationController` 已修；仅 `AttackPresentationPlayCheck` 未调用 `PreparePreviewModel` 导致溶解在测试里未命中 | ⚠️ **测试盲区** → `R2-P1-06` / `R2-P2-05` |
| `AUD-P1-08` | 缺 `.asmdef`、零 Addressables | 已修复 | 6 个 `.asmdef` 已落地；但 **`Duelverse Monsters.asset` 分组 `m_SerializeEntries: []` 且 `DuelArena.unity` 静态序列化 6 只怪兽，运行时 `Addressables` 永远不会加载内置怪兽** | ❌ **Addressables 空壳** → `R2-P1-04` |
| `AUD-P2-01` | 性能取证口径不一致 | 已修复 | `t8-performance.json` 与 `md` 数值对齐；但发版文档引用 `/tmp/t8-final-release-20261206` 且仓库仍含开发者个人桌面全屏截图 | ⚠️ **卫生/路径待修** → `R2-P2-01` / `R2-P2-02` |
| `AUD-P2-02` | 超长 `.cs`、模板垃圾 | 已修复 | `.cs` 全部 ≤ 400 行；但 Git 仍跟踪 `TutorialInfo.meta`、`SampleSceneProfile.asset` 且打开 Unity 会删 `link.xml` | ⚠️ **残留模板垃圾** → `R2-P2-03` |
| `AUD-P2-03` | 缺 Blender、种子与回收 | 已修复 | `check_env_macos.sh` 含 Blender；`worker.go` 用 `crypto/rand` 与 `select` | ✅ **真通过** |
| `AUD-P2-04` | Windows x64 实机验证 | Wine 实跑 | `windows-wine-lobby.png` 显示进程能启且绘制 3D 模型，但**所有 UI 文字 100% 空白（硬编码 `PingFang SC`）**，且尚未原生 Windows 实机跑局 | ❌ **Windows 无字不可用** → `R2-P0-02` / `R2-P2-04` |
| `AUD-P2-05` | 文档与构建路径不统一 | 已修复 | `README` 与 `07` 已统一为 42 条；但 `t8` 文档仍引用不存在的 `/tmp` 路径且部分结论与实情不符 | ⚠️ **需校准文档** → `R2-P2-02` |

### 1.4 Phase 0 ~ Phase 5 二轮 Gate 真实达标评分卡

| 阶段 | 复验评分 | 关键实测依据与阻塞点 |
| :--- | :---: | :--- |
| **Phase 0：环境与 PoC** | **✅ 通过** | 仅需 Command Line Tools（无 35GB Xcode）、Blender/OCGCore/`.NET`/`Go`/`MinGW-w64` 全绿、整仓 `6.3 GiB`、`libocgcore.dylib` 为纯 `arm64` 合法签名。 |
| **Phase 1：纯逻辑与协议** | **✅ 通过** | `dotnet test` 135/135 通过；纯 C# 三层 0 `UnityEngine` 引用；24 卡规则、三层连锁、百局压测、信息迷雾过滤稳固。 |
| **Phase 2：3D 决斗与交互** | **⚠️ 部分达标** | 交互闭环可玩且穿模/镜像已修，但 Tier 3 全息卡空白、详情框遮挡 LP 条、墓地弹窗只显示 12 行字、背景死黑、IMGUI 脏框遮挡画面。 |
| **Phase 3：演出与资产管线** | **❌ 未达标（含 P0）** | 状态机与 Blender 清洗器扎实，但**灵魂卖点必杀光束仍是“9 颗纯黄圆点”**、**音效 100% 退化为 440Hz 蜂鸣**、Toon 缺法线且被预览缓存污染。 |
| **Phase 4：周边与体验闭环** | **❌ 未达标（含 P0）** | 图鉴目录前两只外裁切、构筑器三大区重叠、3D 回放泄露常驻 Canvas 且未选报错、只读包首次拷库保留 `0444` 权限导致无法存卡组。 |
| **Phase 5：联机、跨端与发版** | **❌ 未达标（含 P0）** | **服务端 `visualEvents` 泄露对手盖卡/额外卡号（`P5-G3` 安全回归）**、**Windows 版全屏无任何文字**、Seat 1 镜头倒置、Addressables 为空壳、仓内 `.app` 过期。 |

---

## 第二章：实机打开游戏与特效逐帧图文诊断

以下 8 张截图为 `2026-12-12` 在本机直接运行正式 `.app` 与 Unity 6 图形模式现场抓取并裁去无关桌面，归档于 [docs/validation/audit-r2/](validation/audit-r2/)；另对照仓库已归档的 Wine Windows 实拍图 [windows-wine-lobby.png](validation/audit/windows-wine-lobby.png)。

### 2.1 macOS 正式包主大厅与跨平台 Windows 字体实机诊断

![macOS 正式包实机启动主大厅](validation/audit-r2/01-macos-live-lobby-backfacing.png)
![从 3D 图鉴返回大厅后王牌模型异常缩小](validation/audit-r2/04-lobby-dragon-shrink-after-return.png)
![Windows x64 包在 Wine 9.0 D3D11 下实拍全屏无文字](validation/audit/windows-wine-lobby.png)

- **实机诊断要点**：
  1. **王牌怪兽背对玩家、翅膀夹身（`01-macos-live-lobby-backfacing.png`）**：默认进入大厅，左侧 3D 王牌始终展示**飞龙的后背与尾巴**（右侧翅膀还贴着身体内折），无法看到正脸威严；且切换到 `shadow_mage` 卡组后，左侧依旧死板展示龙模型，副标题也直接暴露英文内部 ID `shadow_mage`。
  2. **从图鉴返回大厅后模型骤缩（`04-lobby-dragon-shrink-after-return.png`）**：从 3D 图鉴退回大厅重新 `ShowLobby` 后，左侧 3D 飞龙缩小为原来的约 1/3（与 [LobbyMonsterPreview.cs](../client/UnityProject/Assets/Game/UI/LobbyMonsterPreview.cs#L27) 把 3D 模型挂在 UI `RectTransform` 下受 `CanvasScaler` 缩放、以及 `AnimatorCullingMode` 切换有关）。
  3. **Windows 版全屏 100% 空白无字（`windows-wine-lobby.png`）**：虽然 Windows 版在 D3D11 下能跑起来并渲染红色 3D 龙，但**右侧 8 颗按钮与主副标题全部为空白蓝块，一个汉字或字母都显示不出来**！原因是全工程 11 处 UI 硬编码 `Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Arial" })`，且未随包附带任何开源中文字体。

### 2.2 3D 怪兽图鉴与演出实验室实机诊断

![3D 怪兽图鉴实拍：列表裁切与大魔导背对镜头](validation/audit-r2/02-gallery-scroll-backfacing.png)
![3D 怪兽图鉴实拍：圣盾卫士背对镜头与 5 颗浮空黄圆点必杀](validation/audit-r2/03-gallery-polkadot-beam.png)

- **实机诊断要点**：
  1. **目录列表上半截全空、第 5/6 只怪兽掉出视口（`02-gallery-scroll-backfacing.png`）**：左栏只看得到 4 只怪兽（且从列表竖向正中间才开始往下排），`90000005` 龙人剑士与 `90000009` 暴君全部被挤出底部不可见；同时顶部标题 `3D 怪兽图鉴与演出实验室` 与 `返回大厅` 在非 16:9 视口中被上沿切掉半截。
  2. **所有怪兽默认背对镜头（`02` 与 `03`）**：`90000002` 暗影灾厄大魔导（后脑勺 + 法杖背面）与 `90000004` 星界圣盾卫士（纯光头后背）默认面向 `-Z` 背对 `Gallery Camera`，第一眼永远看不到正面角色设计。
  3. **必杀光束仅是 5 颗浮空黄圆点（`03-gallery-polkadot-beam.png`）**：圣盾卫士释放必杀时，仅头部右侧飘出 5 个孤立的圆形黄点，既无光束拉伸连贯感，也无任何粒子尾迹或爆闪氛围。

### 2.3 3D 决斗盘、必杀演出特效与攻宣测试场景诊断

![3D 决斗盘实机：Tier 3 卡全空白青块、纯黑背景与 IMGUI 脏框](validation/audit-r2/05-arena-live-board-blank-cards.png)
![3D 决斗盘必杀特写实拍：星辉剑龙吐出 9 颗分离纯黄圆点](validation/audit-r2/06-arena-dragon-polkadot-ultimate.png)
![攻宣自动化测试窗口叠在大厅场景内且龙为纯青无材质](validation/audit-r2/08-attack-check-cyan-lobby-overlap.png)

- **实机诊断要点**：
  1. **核心卖点翻车——“9 颗纯黄圆点”必杀技（`06-arena-dragon-polkadot-ultimate.png`）**：《星辉剑龙 · 阿斯特拉》宣攻触发终极演出时，龙口并未喷出高能能量光柱，而是在半空中孤零零飞出 **9 颗扁平纯黄圆点（Polka-dots）**，完全没有 [02-product-and-prototype.md](02-product-and-prototype.md) 承诺的《斗罗大陆：魂师对决》级粒子光束与 Bloom 爆发感！
  2. **Tier 3 怪兽与魔陷变成空白青色方块（`05-arena-live-board-blank-cards.png`）**：为了消穿模而改掉 `CardId` 显示后，所有非 3D 模型的表侧怪兽与魔法/陷阱卡板上**连卡名和卡号都被隐藏**，变成一块块毫无识别度的空白青蓝矩形；地面 `墓地 0` / `除外 0` 的低分辨率 3D 字体倾斜糊成一团。
  3. **视觉构图多处撞车（`05` 与 `06`）**：背景是一片死黑；右下角常驻一只半透明大灰框（`OnGUI` IMGUI 测试控件）硬生生挡住右下角手牌/场地，甚至写着英文 `Normal`；特写运镜时龙顶上的 3D 文字 `星辉剑龙 · 阿斯特拉 ATK 2500 / DEF 2000` 直接撞进屏幕顶部的 `DP` 阶段条。
  4. **攻宣测试脱离实战环境（`08-attack-check-cyan-lobby-overlap.png`）**：`-attackPresentationCheck` 直接在 `Lobby` 场景原地跑测试，龙身因未经过 `MonsterVisualFactory` 替换材质而呈高光过曝的纯青色，且大块黄色光点与大厅 UI 叠在一起（正因测试脚本从未按真实 `DuelArena` 路径构造材质，导致诸如“销毁溶解未传给真正实体”的问题长期漏测）。

### 2.4 决斗回放剧场实机诊断

![回放剧场实拍：默认仍为 2D 文本日志且直接输出原始卡号](validation/audit-r2/07-replay-theatre-still-2d.png)

- **实机诊断要点**：
  1. **默认界面仍为 2D 纯文本日志且暴露卡号（`07-replay-theatre-still-2d.png`）**：虽然右侧多了一个 `进入 3D 回放` 按钮，但主剧场依旧在黑框里打印 `P0 · 90000007 · ATK 2300/1200` 等原始调试字符串；同时 `-replayTheatreCheck` 自动化测试自始至终只测了这个 2D 文本窗口，**一帧都没有点过 `进入 3D 回放` 进真场地**。

---

## 第三章：二轮审计 19 项问题全量清单、改造方向、预期效果与验收标准

为便于后续一次性规划并分里程碑闭环修复，以下按 **P0（阻断发版，6 项）→ P1（严重影响核心体验与架构，8 项）→ P2（工程卫生与测试防呆，5 项）** 完整列出二轮审计发现的全部问题。

### 3.1 P0 级阻断缺陷（必须优先清零）

---

#### `R2-P0-01`：联机 `visualEvents` 信息迷雾严重泄露（`P5-G3` 安全回归）+ 服务端缺卡组规则校验

- **① 问题现象与源码/测试证据**：
  1. **事件流泄露对手盖卡与额外卡组**：[DuelWorkerSession.cs](../server/duel-worker/DuelWorkerSession.cs#L198-L214) 与 [L244-L245](../server/duel-worker/DuelWorkerSession.cs#L244-L245) 中，`BuildVisualEvents` 对 `MoveEvent` 和 `CardLocationEvent` 仅以 `IsPublicLocation(location)` 判断是否脱敏（该函数把 `4` 怪兽区、`8` 魔陷区、`32` 除外区、`64` 额外卡组**全部**判定为公开），**完全没有检查卡牌当前的 `Position` 是否为里侧位（`0xA`）**！一旦对手在盖牌后触发 `MSG_MOVE` 或 `MSG_SET`（`CardLocationEvent`），或者对手里侧除外（如 `0x20` + 里侧），甚至额外卡组洗切/移动（`0x40`），对手真实 `CardCode` 都会随 `VisualEvents` 明文下发到客户端 A 的 WebSocket 帧中，直接击穿 [AGENTS.md](../AGENTS.md) 与 `P5-G3` 防作弊底线！
  2. **单元测试出现“空集合 .All(...) 恒真”假绿**：[DuelWorkerSessionTests.cs](../engine/Duelverse.Tests/DuelWorkerSessionTests.cs#L77-L79) 用 `snapshotA.VisualEvents.Where(e => e.Type == "card_location")...All(e => e.Code == 0)` 断言盖卡不泄露，但 `TestSetCard` 走底层 `OCG_DuelNewCard` 根本**不会触发 `CardLocationEvent`**，导致筛选结果为空序列，LINQ `.All()` 对空集永远返回 `true`！
  3. **服务端未校验合法卡组配比**：[DuelWorkerSession.cs](../server/duel-worker/DuelWorkerSession.cs#L172-L180) 对客户端传入的自定义卡组仅判断 `Main.Length` 在 `5..60` 之间，未调用 `DeckRules.Validate`，允许玩家提交 5 张假卡组或同名超过 3 张上场。
- **② 根因分析**：
  - 将“区域本身允许放表侧卡”误等同于“该区域内每一张卡的 `CardCode` 均公开”，忽略了盖放（`FACEDOWN_ATTACK`/`FACEDOWN_DEFENSE`，位掩码 `0xA`）、里侧除外和里侧额外卡组的存在。
- **③ 改造方向与具体实施方案**：
  1. 在 [DuelWorkerSession.cs](../server/duel-worker/DuelWorkerSession.cs#L182-L245) 中：**首先**以已脱敏的 `adapter.QueryAuthoritativeSnapshot(viewer)` 为唯一可信来源：`visible` 集合仅收录 `CardCode != 0` 的格位（`AuthoritativeDuelState.ForViewer(viewer)` 已严格按 `Position` 脱敏）；对 `MoveEvent`（`Previous`/`Current` 若任一不可见且移动后位置为里侧，必须隐去 `Code`）、`CardLocationEvent` 与 `PositionChangeEvent`，凡是未出现在 `visible` 中且无法证明当前/目标公开亮明的，**一律置 `Code = 0`**；`IsPublicLocation` 移除 `64`（额外卡组默认里侧）。
  2. `ValidateDeck` 改为构建卡池字典并调用 `DeckRules.Validate`，拒绝主卡组 ≠ 20、额外 > 15 或同名 > 3 张的非法请求。
  3. 重写 [DuelWorkerSessionTests.cs](../engine/Duelverse.Tests/DuelWorkerSessionTests.cs#L75-L80)，使用**真实引擎发出的 `MSG_SET` / `MSG_MOVE` 盖放怪兽与盖放陷阱步骤**，先 `Assert.That(matchedEvents, Is.Not.Empty)` 再断言全部 `Code == 0`。
- **④ 预期效果**：
  - 发送给任何席位客户端的 WebSocket JSON（含 `State`、`VisualEvents`、`Prompt`）绝对零泄露对手手牌、卡组、额外卡组及任何里侧盖放卡的 `CardCode`。
- **⑤ 量化验收标准与工作量**：
  - 单元测试实跑：真实对局盖放怪兽与盖放陷阱后抓包检验 JSON，脱敏事件集合非空且对手盖卡 `Code == 0` 率 100%；非法 5 张自定义卡组被 worker 拒绝并返回错误；`dotnet test` 100% 通过。预计 **0.5 人天**。

---

#### `R2-P0-02`：Windows x64 / Wine 全屏零文字（跨平台字体硬编码 `PingFang SC`）

- **① 问题现象与实机/源码证据**：
  - 实拍证据：[windows-wine-lobby.png](validation/audit/windows-wine-lobby.png) 显示 Windows 版程序已正常跑起 D3D11 渲染和 3D 红色飞龙，但右侧全部按钮、标题及副标题 **100% 为纯空白区域，无任何文字渲染**；
  - 源码证据：全仓共有 **11 处**独立调用 `Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Arial" }, ...)`：
    - [SessionFlowUi.cs#L73](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L73)
    - [DuelHud.cs#L209](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L209)
    - [HandFanController.cs#L133](../client/UnityProject/Assets/Game/UI/HandFanController.cs#L133)
    - [DeckBuilderUi.cs#L116](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L116)
    - [MonsterGalleryUi.cs#L197](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L197)
    - [ReplayTheatreUi.cs#L180](../client/UnityProject/Assets/Game/UI/ReplayTheatreUi.cs#L180)
    - [ReplaySessionController.cs#L58](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L58)
    - [DuelSelectionController.cs#L188](../client/UnityProject/Assets/Game/UI/DuelSelectionController.cs#L188)
    - [DuelActionPanel.cs#L149](../client/UnityProject/Assets/Game/UI/DuelActionPanel.cs#L149)
    - [ChainResponseOverlay.cs#L126](../client/UnityProject/Assets/Game/UI/ChainResponseOverlay.cs#L126)
    - [AttackArrowController.cs#L196](../client/UnityProject/Assets/Game/Presentation/AttackArrowController.cs#L196)
  - 此外 [PresentationControlOverlay.cs#L23-L35](../client/UnityProject/Assets/Game/UI/PresentationControlOverlay.cs#L23-L35) 使用默认 `GUI.skin` IMGUI 渲染汉字，同样高度依赖系统字体匹配。
- **② 根因分析**：
  - Windows 10/11 默认无 `PingFang SC` 字体，而标准 `Arial.ttf` 不含任何 CJK 中文字符集；Wine/纯净英文系统 Windows 下 Unity 动态字体回退链断裂，最终所有中文文本图元（Glyph）均生成失败，导致整屏无字。
- **③ 改造方向与具体实施方案**：
  1. 引入一款 **SIL OFL 1.1 开源可商用中文字体**（如 `Noto Sans SC` 常用汉字子集，或按 UI + 24 卡文字裁剪的 `NotoSansSC-Subset.ttf` 并登记至 `THIRD_PARTY_NOTICES.md`），置入 `client/UnityProject/Assets/Game/UI/Resources/Fonts/`；同步为关键 3D 标签准备 TextMeshPro SDF 字体资产（告别 3D `TextMesh` 锯齿）。
  2. 在 `Duelverse.UI`（或下沉至 `Duelverse.Arena` 供 `Presentation` 共用）建立静态单例 `UiFontProvider.Default`：优先加载内置开源 TTF；若缺失再按跨平台完整顺序回退 `PingFang SC`, `Microsoft YaHei`, `Microsoft YaHei UI`, `SimHei`, `Noto Sans CJK SC`, `Source Han Sans SC`, `Arial`，并在退出/卸载时统一生命周期。
  3. 全面替换上述 **11 处** `CreateDynamicFontFromOSFont` 调用为 `UiFontProvider.Default`，并将 `PresentationControlOverlay` 改为 uGUI 融入整体 HUD。
- **④ 预期效果**：
  - 无论在 Apple Silicon macOS、中文/英文 Windows 10/11 还是无中文字库的 Wine/Linux 容器环境中，大厅、图鉴、构筑器、回放剧场及 3D 决斗盘内全部中英文与数字清晰锐利、零方块、零空白。
- **⑤ 量化验收标准与工作量**：
  - 在无系统中文包的 Wine 容器重跑 `tools/verify_windows_wine.sh`，`wine-shot.png` 按钮与标题区域均检测到高对比非背景文字像素（汉字清晰可读）；仓库全搜索 `CreateDynamicFontFromOSFont` 硬编码为 0；`THIRD_PARTY_NOTICES.md` 补录 SIL OFL 声明。预计 **0.5 人天**。

---

#### `R2-P0-03`：核心卖点特效仍为“纯黄圆点串” + 音效 100% 退化为 0.55s 硬截断 440Hz 蜂鸣

- **① 问题现象与实机/源码证据**：
  1. **实机必杀依旧翻车**：实拍图 [06-arena-dragon-polkadot-ultimate.png](validation/audit-r2/06-arena-dragon-polkadot-ultimate.png) 与 [03-gallery-polkadot-beam.png](validation/audit-r2/03-gallery-polkadot-beam.png) 显示，经过 T8 整改后，星辉剑龙在真场地发动必杀技**喷出的依然是 9 颗孤立浮空的纯黄小圆饼**，毫无光束连贯感与魔法/能量张力。
  2. **`DuelVfxGraphBuilder.cs` 根本未进行美术重构**：检查 [DuelVfxGraphBuilder.cs#L62-L102](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs#L62-L102)，全部 10 个 `.vfx` 资产依旧只是最原始的 4 节点结构（`Spawner → Initialize → Update → VFXPlanarPrimitiveOutput(Circle)`）：
     - 使用**低动态纯 LDR 颜色**（光 `(1, 0.75, 0.2)` / 暗 `(0.55, 0.12, 1)`），亮度未突破 `1.0`，**根本无法触发 `ArenaVisuals` 配的 Bloom（`threshold = 1f`）辉光**！
     - 无任何贴图纹理（`MainTexture` 未绑定 `SoftGlow`/`Rune`/`Beam`）、无 `SizeOverLife` / `ColorOverLife` 曲线、无涡流噪声（Turbulence）拖尾；`EnergyBeam` 只是一条 4m 的固定圆点散射段。
  3. **VFX 双轨路径与光束坐标系三方严重错位**：
     - [DuelVfxFallback.cs#L63-L71](../client/UnityProject/Assets/Game/VFX/DuelVfxFallback.cs#L63-L71) 让 Unity Editor 下走 Shuriken，打包 Player 下走手写 `Graphics.DrawMeshInstanced`；
     - `Instanced` 路径 [DuelVfxFallback.cs#L113](../client/UnityProject/Assets/Game/VFX/DuelVfxFallback.cs#L113) 写死读取 `Camera.main` 朝向，在拥有独立 `Gallery Camera` 的 3D 图鉴中粒子朝向错误；
     - `EnergyBeam` 在 `DuelVfxFallback` 中写死局部 `z ∈ [-1.4, +1.4]`（[L208-L215](../client/UnityProject/Assets/Game/VFX/DuelVfxFallback.cs#L208-L215) 一半粒子往龙脑袋后面倒飞），而 `.vfx` 图定义为 `[0, +4]`，[PresentationTrackExecutors.cs#L149](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L149) 又按 `distance / 3f` 缩放！
  4. **音效合成存在 3 个致命 Bug，导致全游戏 100% 演出只播一段 0.55s 硬截断 440Hz“哔”声**：
     - 查看 [PresentationTrackExecutors.cs#L170-L282](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L170-L282)：
       - **Bug A**：`L173-L175` 在 `switch(action)` 之前就用默认 `seconds = 0.55f` 分配了 `left`/`right` 数组，之后分支里修改 `seconds = 0.85f` / `0.90f` 对数组长度**毫无作用**；
       - **Bug B**：`Envelope(float t, float attack, float release)`（`L276-L282`）把传入单位为秒的 `t`（最大 `0.55`）直接与 `1f - release`（当 `release = 0.45f` 时恰为 `0.55`）比较，导致**除 `impact` 外全部音效衰减判断永假**，末尾截断产生咔哒爆音；
       - **Bug C（最致命）**：对照演出 JSON（[summon_astral_dragon.json](../content/packs/astral_genesis/presentations/summon_astral_dragon.json#L34-L40) 的 `"action": "summon_light"`、[attack_astral_burst.json](../content/packs/astral_genesis/presentations/attack_astral_burst.json#L42-L48) 的 `"action": "astral_burst"`、[abort_astral_dragon.json](../content/packs/astral_genesis/presentations/abort_astral_dragon.json#L34-L40) 的 `"action": "negation"`），与 `Synthesize` 的 `switch` 分支 `"summon"`/`"charge"`/`"beam"`/`"impact"`/`"negate"` **几乎无一匹配！运行时全部落入 `default:` 播放单调的 440Hz 正弦蜂鸣**！
- **② 根因分析**：
  - 整改时只修改了 `DuelVfxFallback` 与 `DuelVfxTextures` 的辅层，却把所有支持 Compute Shader 设备上主导渲染的 `DuelVfxGraphBuilder` 与 `AudioTrackExecutor` 主干逻辑漏改或错写。
- **③ 改造方向与具体实施方案**：
  1. **真正重构 5 套光/暗 VFX Graph（严守单特效 ≤ 2,500 粒子）**：
     - 在 [DuelVfxGraphBuilder.cs](../client/UnityProject/Assets/Editor/DuelVfxGraphBuilder.cs) 中将输出换为 `VFXQuadOutput`（面向相机/速度方向拉伸）+ 可控贴图槽（注入高清程序生成或手绘 `SoftGlow`、`BeamStreak`、`RuneCircle`）；
     - 全部颜色与光环材质升级为 **HDR 过曝值**（核心 `(4.5, 3.4, 1.2)` / `(2.2, 0.7, 4.8)`，外焰双色梯度），确保在 URP Bloom（`threshold = 1.0`）下产生真正的光学泛光与拖尾；
     - 为 5 种特效设计结构化层次：`SummonCircle`（旋转双层符文阵 + 垂直光柱 + 螺旋上升灵气微粒）、`ChargeOrb`（龙口内收聚光丝 + 旋转脉冲核心核）、`EnergyBeam`（核心连续高能光柱 Mesh/Strip + 外层螺旋流速丝带 + 暴露 Exposed `Float BeamLength` 参数，由 `VfxTrackExecutor` 实时传入精准距离 `delta.magnitude`）、`ImpactBurst`（中心强闪光 + 扩张冲击环 + 溅射火花拖尾）、`NegationSparks`（碎裂红/暗闪电片 + 逆向飘散余烬）；
     - **彻底统一局部坐标**：`EnergyBeam` 一律从 `z = 0`（Socket 发射口）发射至 `z = +BeamLength`（目标受击点），消除半截倒穿模型头部问题。
  2. **统一 Editor / Player 运行路径与多相机感知**：移除 `DuelVfxFallback` 中根据 `!Application.isEditor` 切换截然不同渲染机制的分裂开关，统一使用轻量可扩展粒子+贴片系统；传入当前渲染相机引用而非硬编码 `Camera.main`。
  3. **修复并升级 `AudioTrackExecutor`**：按对应分支时长计算样本数再创建 `float[]`；将 `Envelope` 修复为 `t / totalSeconds`；**把 JSON 中 `summon_light` / `astral_burst` / `negation` 与 `Synthesize` 的 case 映射完全统一**（并引入“音色基频+次谐波+脉冲打击+起止包络+CC0 真实采样包（可优先加载音频资产，缺失时回退多谐波合成）”）；为音效写 NUnit/PlayMode 单测校验 JSON 中每一个 `audio.action` 都有独立分支且首尾振幅归零。
- **④ 预期效果**：
  - 实机决斗中，召唤时脚底展开旋转 glowing 魔法阵光柱；星辉剑龙蓄力时嘴前高速向内汇集能量丝；命中瞬间从龙嘴精准贯穿至目标胸口的高亮光柱配合 Bloom 辉光与重低音激光炮音效齐鸣；被 `90000021` 打断时聚光瞬间崩散为暗紫碎片与消散音效。
- **⑤ 量化验收标准与工作量**：
  - M1 Pro 独立 `.app` 实机 1080p 录制必杀截图：肉眼可见连续光束 + 软边泛光粒子 + 地上符文阵（彻底消灭孤立圆点串），10 局压测仍满足平均 ≥ 60 FPS / 1% Low ≥ 45 FPS / Batches ≤ 200；所有 JSON `audio.action` 匹配覆盖率 100%，各剪辑首末 10ms 振幅 ≤ 0.01 且均含差异化频谱。预计 **2.5 人天**。

---

#### `R2-P0-04`：3D 回放剧场存在常驻 UI 泄露、空选崩溃且自动化从未真正进入 3D 场地

- **① 问题现象与实机/源码证据**：
  1. **离开回放后控制条与自由相机永久泄露**：[DuelSessionManager.Lobby.cs#L89-L90](../client/UnityProject/Assets/Game/App/DuelSessionManager.Lobby.cs#L89-L90) 在退出决斗时仅 `Destroy(replayController)`，但 [ReplaySessionController.cs#L38](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L38) 与 [L59-L60](../client/UnityProject/Assets/Game/App/ReplaySessionController.cs#L59-L60) 将 `Replay Controls` Canvas 挂在跨场景不销毁的 `DontDestroyOnLoad` `DuelSessionManager` 自身 `transform` 上，将 `FreeCameraController` 挂在场景相机上，**且 `ReplaySessionController` 根本没有 `OnDestroy()` 方法**！从 3D 回放点“返回大厅”后，`Replay Bar` 悬浮控制条会永远死盖在主大厅、图鉴、构筑器和后续对局的底部！
  2. **空选点击“进入 3D 回放”抛未捕获异常并卡死**：[ReplayTheatreUi.cs#L201-L202](../client/UnityProject/Assets/Game/UI/ReplayTheatreUi.cs#L201-L202) 允许用户在尚未选中任何回放时点击 `进入 3D 回放`，调用 [DuelSessionManager.cs#L118-L122](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L118-L122) 的 `OpenReplayArena(null)`——先 `Destroy(replayTheatre)` 清空大厅回放界面，再在 `StartReplay(null)` 直接抛出 `FileNotFoundException`（按钮回调无人 catch），画面停留在无任何 UI 的空白大厅彻底卡死！
  3. **2D 日志残留与测试假绿**：[ReplayTheatreUi.cs#L164-L165](../client/UnityProject/Assets/Game/UI/ReplayTheatreUi.cs#L164-L165) 依旧输出 `P0 · 90000007 · ATK ...` 原始卡号；[ReplayTheatrePlayModeCheck.cs#L59-L85](../client/UnityProject/Assets/Editor/ReplayTheatrePlayModeCheck.cs#L59-L85) 虽然运行并打印 PASS，但**从未调用过 `OpenReplayArena` 或进入 `DuelArena` 测试 `ReplaySessionController`**（参见实拍 [07-replay-theatre-still-2d.png](validation/audit-r2/07-replay-theatre-still-2d.png)）。
- **② 根因分析**：
  - 将回放控制条挂载到了 `DontDestroyOnLoad` 载体而非独立清理组件，且自动化测试仅在 Lobby 场景内调用 2D 剧场旧 API 即宣布 3D 回放过关。
- **③ 改造方向与具体实施方案**：
  1. 为 `ReplaySessionController` 补齐 `OnDestroy()`：安全销毁 `canvas.gameObject`、销毁 `freeCamera` 组件并释放字体引用。
  2. 在 `ReplayTheatreUi` 中默认自动选中并加载列表最新一条 `.dvr`（列表为空时禁用 `进入 3D 回放` 按钮并提示“暂无回放”）；`StartReplay` 若异常则由 `DuelSessionManager` 统一转 `Fail()` 显示错误弹窗与“返回大厅”按钮。
  3. 按原型 P6 规范将**点击回放或播放直接切入 3D `DuelArena` 舞台复演**（保留极简中文摘要+卡片名称显示，绝不显示纯数字卡号）；自由摄影机模式下在顶栏明确给出“右键拖动旋转视角 / WASD 平移 / 滚轮缩放”操作提示并支持 `ESC` 或按钮恢复默认观战视角。
  4. 升级 `ReplayTheatrePlayModeCheck`：必须真正调用 `OpenReplayArena(path)` 等场景切入 `DuelArena`、步进播放数回合、开关 `FreeCameraController`、校验 `Board` 上有 3D 怪兽/卡牌模型、最后调用 `ReturnToLobby()` **断言场景中不再残留 `Replay Controls` 与 `ReplaySessionController` 对象**。
- **④ 预期效果**：
  - 从大厅进回放剧场选局后立即进入完整 3D 决斗盘实时观看双方模型登场与连锁交锋，自由视角丝滑操控，退出回大厅画面干净零残留；无回放时不崩溃。
- **⑤ 量化验收标准与工作量**：
  - `-replayTheatreCheck` 实机切换进入 `DuelArena` 跑完复演并返回 `Lobby` 后，校验全局 `FindObjectsByType<Canvas>` 无 `Replay Controls` 残留、最终 LP 与 `recording.FinalState` 100% 一致；零回放点击入口无异常日志。预计 **1 人天**。

---

#### `R2-P0-05`：只读 `.app` 包首次运行复制 `duelverse.db` 保留 `0444` 只读属性，导致新用户无法保存卡组

- **① 问题现象与实机实测证据**：
  - 源码位于 [ContentCatalogService.cs#L57-L63](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs#L57-L63)：
    ```csharp
    string userDatabase = Path.Combine(Application.persistentDataPath, "duelverse_user.db");
    if (!File.Exists(userDatabase)) File.Copy(baseDatabasePath, userDatabase);
    ```
  - 当按发布要求以只读权限安装（如拖入 `/Applications` 或 `chmod -R a-w Duelverse.app` 验收）且用户为全新机器（`persistentDataPath` 尚未存在 `duelverse_user.db`）时，`System.IO.File.Copy` 会把只读包内 `duelverse.db` 的 POSIX 权限原样保留到新复制的文件中。
  - **2026-12-12 本机 `.NET 8` 实测确认**：源文件为 `0o444` 时，`System.IO.File.Copy(src, dst)` 生成的 `dst` 权限同样是 **`0o444`（只读）**！随后用户在卡组构筑器点击“保存并导出 YDK”写入 `duelverse_user.db` 时，SQLite 将直接因 `attempt to write a readonly database` 报错失败。
  - 此前 `R-CHK-02` 未测出此 bug 的原因在于测试前 `~/Library/Application Support/Duelverse/Duelverse/duelverse_user.db` 已于早期由可写开发包提前生成。
- **② 根因分析**：
  - `File.Copy` 在 Unix/macOS 上复制源文件的权限位；验证时未清空已有 `persistentDataPath` 进行“冷启动只读包首次写库”测试。
- **③ 改造方向与具体实施方案**：
  1. 在 [ContentCatalogService.cs#L57-L63](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs#L57-L63) 中，采用临时写流拷贝或拷贝完成后强制赋予写权限：
     - `File.SetAttributes(userDatabase, FileAttributes.Normal);`
     - 在非 Windows 平台追加 `File.SetUnixFileMode(userDatabase, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);`（或用 `FileStream` 以全新可写文件创建写入）。
  2. 同时对已存在的 `duelverse_user.db` 若被误标只读也尝试恢复写权限。
- **④ 预期效果**：
  - 任何新用户将只读/系统目录签名 `.app` 首次启动时，都能无障碍在 `persistentDataPath` 生成可读写个人卡组库并顺利保存自定义卡组与 YDK。
- **⑤ 量化验收标准与工作量**：
  - 清空 `~/Library/Application Support/Duelverse` 目录，对只读 `chmod -R a-w Duelverse.app` 启动后进入构筑器新建并保存 1 套卡组，`duelverse_user.db` 权限为 `0644` 且保存成功不报错。预计 **0.2 人天**。

---

#### `R2-P0-06`：`Builds/` 内 macOS 正式包过期（`20:49` 早于 `a57fdb4`）且 Windows 存在双目录与测试垃圾

- **① 问题现象与产物核查证据**：
  1. 仓库内唯一宣称作为最终发版的 `client/UnityProject/Builds/release-macos-arm64/Duelverse.app` 构建时间为 `12-06 20:49`（即仅包含 `8bf1a2b` 第一轮），**早于 `a57fdb4`（`22:44`）与 `ae76dc9`（`23:23`）**；对其内部 `Managed/Duelverse.App.dll` 运行 `strings` 检查，确认**不包含 `a57fdb4` 新增的 `PlayerRemoteSmokeRunner`、`PerformanceSpikeDiagnostics` 及最终性能/UI 修复**。
  2. [t8-release-gate.md#L21](../docs/validation/t8-release-gate.md#L21) 写明最终 macOS 包在 `/tmp/t8-final-release-20261206/Duelverse.app`，但 `/tmp/` 临时目录早已清空不存在。
  3. `client/UnityProject/Builds/` 下同时存在 `release-windows-x64`（`20:51`）与 `release-windows-x64-r2`（`23:07`）两个 Windows 目录，且里面堆积了 `arena-after.png`、`arena2-after.png`、`win-a-player.log`、`win-b3-player.log`、`wine-shot.png` 等十余个测试垃圾文件及 `Duelverse_BurstDebugInformation_DoNotShip/` 调试目录。
- **② 根因分析**：
  - 每次整改都在 `/tmp/` 或 `*-r2/` 临时出包跑测，最后没有把通过验收的当前 `HEAD` 重新打包覆盖到标准发布目录，并在运行 `verify_windows_wine.sh` 时直接把产物目录挂载可写输出截屏和日志。
- **③ 改造方向与具体实施方案**：
  1. 在 [DuelversePlayerBuilder.cs#L50-L99](../client/UnityProject/Assets/Editor/DuelversePlayerBuilder.cs#L50-L99) 锁定唯一正式发布目录：`Builds/release-macos-arm64/Duelverse.app` 与 `Builds/release-windows-x64/Duelverse.exe`，构建完毕自动清理 `*_BurstDebugInformation_DoNotShip`（或仅在 `DEVELOPMENT_BUILD` 保留）并自动输出 `build-manifest.json`（含 `gitSha`、`builtAtUtc`、`target`）。
  2. 修改 [verify_windows_wine.sh](../tools/verify_windows_wine.sh)，只读挂载 Windows 发布包（` -v "$player_dir":/app:ro` 或先拷入临时沙盒），严禁污染正式包目录；清理多余的 `release-windows-x64-r2/`。
- **④ 预期效果**：
  - 仓库内外所有标准发布目录的 macOS 与 Windows 包 100% 对应当前最新源码提交，结构洁净无调试垃圾与多余旧版目录。
- **⑤ 量化验收标准与工作量**：
  - 基于当前最终修复提交同时产出唯一 `release-macos-arm64` 与 `release-windows-x64` 包，目录内无 `*_DoNotShip`、无 `.log/.png` 测试输出、`build-manifest.json` 的 `gitSha` 匹配 `git rev-parse HEAD`。预计 **0.3 人天**。

---

### 3.2 P1 级严重功能 / 视效 / 架构缺口（8 项）

---

#### `R2-P1-01`：三大核心界面布局严重重叠与裁切（图鉴列表 / 构筑器 / 决斗详情与墓地弹窗）

- **① 问题现象与实机/源码证据**：
  1. **3D 怪兽图鉴目录下半段才起排且第 5/6 只被裁切（见实拍 `02-gallery-scroll-backfacing.png`）**：
     - [MonsterGalleryUi.cs#L218](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L218) 创建的 `listContent` 高 `720px` 且顶部锚定（`pivot = (0.5, 1)`），但 [L227](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L227) 调用 `Button(listContent, ...)` 使用的 `Panel` 默认将子项 `anchorMin = anchorMax = (0.5, 0.5)`（**父容器竖直正中央 `y = -360`**），再减 `52 + index * 92`，导致前 4 只卡片从列表下半部分开始排，**第 5 只（`90000005`）和第 6 只（`90000009`）掉出视口外**！
     - [MonsterGalleryUi.cs#L244](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L244) 固定生成文本为 `显示 Socket`，点击 `ToggleSockets()` 后从未同步更新按钮文字；[L205-L206](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L205-L206) 在非 16:9 窗口上顶栏标题与 `返回大厅` 被上沿切边。
  2. **卡组构筑器左侧图鉴、主卡组区与筛选栏多处像素重叠**：
     - [DeckBuilderUi.cs#L130](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L130)：`Catalog` 面板位于 `x = -430`、宽 `900`（水平区间 `[-880, +20]`）；而 [L141](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L141) `主卡组` 面板位于 `x = 0`、宽 `210`（区间 `[-105, +105]`）——**`Catalog` 右边缘直接压过 `主卡组` 左半边达 125px**，而最右侧 `Side`（`+555`）到边框（`+925`）却**白白空出 370px**！
     - [DeckBuilderUi.cs#L131](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L131) `searchField`（`[-425, -35]`）与 [L133](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L133) `attributeButton`（`[-60, +120]`）重叠 **25px**；
     - [DeckBuilderUi.cs#L214](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L214) 卡组行按钮同犯中心锚点错误（`Row` 从竖直中间往下排，7 张以上的行掉进裁切区）；[L83-L87](../client/UnityProject/Assets/Game/UI/DeckBuilderUi.cs#L83-L87) `SetFilters()` 未调用 `RefreshFilterLabels()`。
  3. **决斗 HUD 悬浮详情框盖住己方 LP 条 + 墓地弹窗无详情**：
     - [DuelHud.cs#L218-L219](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L218-L219) 己方 LP 条占左下角 `Y ∈ [60, 120], X ∈ [35, 435]`，而 [L230-L231](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L230-L231) `detailPanel` 占 `Y ∈ [30, 240], X ∈ [12.5, 377.5]`，**玩家一悬停查看任何手牌或场上卡，详情窗就把自己的血量条完全捂死**；
     - [DuelHud.cs#L157-L166](../client/UnityProject/Assets/Game/UI/DuelHud.cs#L157-L166) 墓地/除外浏览器只硬显示前 12 个名字（`cards.Count > 12` 直接丢失后续卡牌、无法滚动），且没有列出攻击力/类型或悬停看效果说明，无法满足“随时浏览墓地每张卡详情”的设计要求。
  4. **全工程 10 套 `CanvasScaler` 均未设置 `matchWidthOrHeight = 0.5f`**（默认 `0` 按宽缩放），导致高屏或 Unity Game 视图高度变矮时顶部/底部 UI 被裁切。
- **② 根因分析**：
  - UI 全由代码手算中心像素坐标，未采用 Unity `VerticalLayoutGroup` / `HorizontalLayoutGroup` 与顶部锚定 `Content`，也未对 `RectTransform` 做重叠包络测试。
- **③ 改造方向与具体实施方案**：
  1. 为图鉴左侧列表与构筑器主/副/额外卡组 `ScrollRect.content` 统一挂 `VerticalLayoutGroup` + `ContentSizeFitter`，子项严格使用顶部拉伸锚点 `anchorMin=(0,1), anchorMax=(1,1), pivot=(0.5,1)`。
  2. 重算 `DeckBuilderUi` 水平坐标使 `Catalog`（`x = -480, w = 840`）与 `Main / Extra / Side`（`x = +95 / +345 / +595, w = 230`）完全平铺填充且零重叠；修正筛选栏 4 控件水平坐标间隙 ≥ 16px；`SetFilters` 自动刷新按钮文字。
  3. 调整 `DuelHud` 布局：把己方 LP 条与详情框错开（例如 LP 栏置于左下贴边 `X ∈ [20, 400], Y ∈ [20, 76]`，详情窗上移至 `Y ∈ [96, 346]` 或置于左上/右侧固定区域），确保 100% 不遮挡 LP 与手牌；墓地/除外弹窗升级为 `ScrollRect` 列表，每张卡支持点击/悬停在右侧实时联动 `detailPanel` 显示完整效果，公开区域不暴露 `CardCode == 0` 卡牌以外的任何错误数字。
  4. 所有 10 处 `CanvasScaler` 统一设 `matchWidthOrHeight = 0.5f`。
- **④ 预期效果**：
  - 16:9 与 16:10 各类窗口下 UI 面板齐整对齐、全滚动条起排无偏移、零像素互盖，任何状态都能清晰查看自己/对手 LP 与墓地卡详。
- **⑤ 量化验收标准与工作量**：
  - 新增 Editor/PlayMode 自动化 UI 几何防呆断言：对图鉴、构筑器、HUD、`SessionFlowUi` 遍历所有可见兄弟 `RectTransform`，校验两两 `GetWorldCorners` 交集面积 == `0`（非预期覆盖容器），所有 `ScrollRect` 首项顶边贴近容器顶边（误差 < 20px），所有列表项都在 `Viewport` 可滚动范围内。预计 **1.5 人天**。

---

#### `R2-P1-02`：大厅与图鉴 3D 怪兽默认背对镜头 + 返回大厅模型骤缩 1/3 + 换卡组不换王牌且显示英文 ID

- **① 问题现象与实机/源码证据**：
  1. **大厅/图鉴默认全给背面**：见实拍 `01-macos-live-lobby-backfacing.png`、`02-gallery-scroll-backfacing.png`、`03-gallery-polkadot-beam.png`。[LobbyMonsterPreview.cs#L76-L78](../client/UnityProject/Assets/Game/UI/LobbyMonsterPreview.cs#L76-L78) 与 [MonsterGalleryUi.cs#L276-L279](../client/UnityProject/Assets/Game/UI/MonsterGalleryUi.cs#L276-L279) 均把预览相机放在 `-Z`（`-Mathf.Cos(yaw)*distance`），而导出的 GLB 模型正面恰朝向 `-Z` 或 `+Z` 时未做前向统一，实拍确认无论 `90000001` 龙、`90000002` 魔导还是 `90000004` 圣盾卫士，在默认角度下**全部露出后背与屁股**！
  2. **大厅王牌返回后缩至 1/3**：见实拍 `04-lobby-dragon-shrink-after-return.png`。[LobbyMonsterPreview.cs#L27](../client/UnityProject/Assets/Game/UI/LobbyMonsterPreview.cs#L27) 将 3D 模型直接实例化在 UI `RectTransform` 子节点下，而当 `Lobby` 关闭再重建 `Canvas` 时 `CanvasScaler` 缩放矩阵变化与骨骼 `Bounds` 叠加导致模型视觉尺寸缩小；此外 [SessionFlowUi.cs#L64](../client/UnityProject/Assets/Game/App/SessionFlowUi.cs#L64) 即使图鉴未加载也可能留一个黑底矩形。
  3. **选不同卡组仍显示龙 + 显示英文原始 ID**：[LobbyMonsterPreview.cs#L18](../client/UnityProject/Assets/Game/UI/LobbyMonsterPreview.cs#L18) 写死 `cardCode = 90000001`，即便在大厅切到 `shadow_mage`（暗影魔导卡组），左侧依旧展示火红色剑龙；且 [ContentCatalogService.cs#L31](../client/UnityProject/Assets/Game/App/ContentCatalogService.cs#L31) 以文件名 `deck.Name`（`astral_dragon` / `shadow_mage`）作为展示名。
- **② 根因分析**：
  - 未把大厅 3D 舞台放到世界空间（与 UI `Canvas` 完全隔离），且未校验每个 GLB 模型的实际正面朝向（或加表外朝向校准 `yaw = 180`）与卡组主牌王牌关联。
- **③ 改造方向与具体实施方案**：
  1. 在 `LobbyMonsterPreview` 与 `MonsterGalleryUi` 中把 3D 展示舞台**完全建立在独立世界坐标根节点下**（不挂在 UI `RectTransform` 下），设置专属 `Preview` 层（Layer）让预览相机 `cullingMask` 只渲染预览层，彻底脱离 `CanvasScaler` 缩放干扰。
  2. 校准 6 只内置怪兽默认展示偏航角（让每只怪兽正面/左前 3/4 英雄视角朝向预览相机），确保一进大厅/图鉴即展示正面帅气轮廓与法杖/双翼。
  3. 为卡组与卡包补充中文展示名映射（`astral_dragon` → `星辉剑龙卡组`、`shadow_mage` → `暗影魔导卡组`），并根据当前选中的卡组动态选取其最高星级/ATK 的 3D 王牌怪兽在大厅展示（如选暗影卡组展示 `90000002` 暗影大魔导）。
- **④ 预期效果**：
  - 主大厅左侧始终以正面 3/4 hero angle 清晰呈现当前选中卡组的王牌 3D 怪兽（选星辉龙显剑龙、选暗影卡组显大魔导），反复进出图鉴/构筑器/战斗后再回大厅大小丝毫不走样。
- **⑤ 量化验收标准与工作量**：
  - 实机截屏检验：大厅与图鉴 6 只怪兽默认均为正面/侧前角度；在大厅切到 `shadow_mage` 后预览自动切换至 `90000002` 且中文文案显示“暗影魔导卡组”；连续 5 次进入图鉴并返回大厅后 3D 模型高度占比波动 < 2%。预计 **1 人天**。

---

#### `R2-P1-03`：3D 决斗盘 Tier 3 无字纯色块、纯黑背景、特写标签撞阶段条、IMGUI 脏框与魔陷碰撞偏移

- **① 问题现象与实机/源码证据**：
  1. **Tier 3 卡变成空白青色方块（实拍 `05-arena-live-board-blank-cards.png`）**：[VisualBoardState.cs#L295](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L295) 设 `view.CardId.SetActive(threeDMonster && !hidden)`，导致非 3D 模型的表侧 Tier 3 怪兽及所有表侧魔法/陷阱卡（`threeDMonster == false`）把 `CardId` 文本完全关闭！而 [HologramCardVisual.cs#L30-L61](../client/UnityProject/Assets/Game/Presentation/HologramCardVisual.cs#L30-L61) 共享同一张空白椭圆纹程序纹理，于是场上非 3D 表侧卡统统沦为没有任何文字标识的空色块。
  2. **特写时 3D 文字标签撞入顶部阶段栏（实拍 `06-arena-dragon-polkadot-ultimate.png`）**：龙攻击特写镜头拉近抬高时，其头顶 `y = 2.35` 的超大 `TextMesh` 刚好挡在顶部 `DP SP MP1` 阶段条前。
  3. **原地换卡泄露 `GroundRing`**：[VisualBoardState.cs#L240-L244](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L240-L244) 当同一卡位原地变化 `CardCode` 重建 `CardView` 时，销毁了旧 `view.Root` 却**漏销毁并置空独立挂在棋盘根下的 `view.GroundRing`**，旧光环永久留在场地上。
  4. **平躺卡位碰撞盒偏移 + 模糊 3D 汉字 + 纯黑死寂背景 + IMGUI 脏框**：
     - [VisualBoardState.Support.cs#L124](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L124) 默认给所有卡位建 `center = (0, 1.45, 0)` 竖直碰撞盒，而魔陷卡（`location == 8`）平躺 `Rotate(90)` 后其实际 `BoxCollider` 跑到了牌面外侧 +1.45m 远处，严重影响鼠标悬停准确度！
     - [VisualBoardState.Support.cs#L31-L37](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L31-L37) 地面 `墓地 0` / `除外 0` 为低清倾斜 `TextMesh`，画面糊成毛刺（实拍 `05`）。
     - [ArenaVisuals.cs#L31-L32](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L31-L32) 与 [L145-L163](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L145-L163) 把天空盒改成纯黑 `SolidColor` 加一面素色 `Astral Horizon` Quad，四周空旷死黑。
     - [PresentationControlOverlay.cs#L23-L35](../client/UnityProject/Assets/Game/UI/PresentationControlOverlay.cs#L23-L35) 仍用灰色 `OnGUI()` 框叠在右下角手牌区并打印英文 `Normal`（实拍 `05`/`06`）。
- **② 根因分析**：
  - T8 为压低批次与消穿模一刀切隐藏 `CardId` 并换成纯色 `SolidColor` 相机清屏，未对 Tier 3 卡面、魔陷物理碰撞、地面 UI 与倍速控制控件做配套收口。
- **③ 改造方向与具体实施方案**：
  1. 在 Tier 3 全息卡正面（`!threeDMonster && !hidden`）恢复清晰**卡名 + 属性色条**（如使用紧凑文字挂接或贴图分块，绝不留无字空白方块），对 `threeDMonster` 在 `Director.IsPlaying` 期间自动淡隐头顶浮空大号信息标签以免挡镜。
  2. 在 [VisualBoardState.cs#L240-L244](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.cs#L240-L244) 同位重建 `CardView` 前显式销毁旧 `view.GroundRing`。
  3. 对平躺卡位（`location == 8` 或里侧守备）同步将 `BoxCollider` 尺寸与中心改回平铺格位 `(0, 0.1, 0), (1.3, 0.25, 1.75)`。
  4. 为 `ArenaVisuals` 加入原创星域渐变穹顶/星空粒子或可定制渐变 Skybox（替代纯黑 `SolidColor`），并将地面计数改为贴合格位正方的清晰文字与悬浮交互提示。
  5. 删掉 `PresentationControlOverlay` 的 `OnGUI()`，改用简洁现代 uGUI 工具条固定在右上角或非手牌区，全程全中文（`1x` / `2x` / `极速` / `跳过 (Space)`）。
- **④ 预期效果**：
  - 3D 决斗盘置身深邃星辉竞技场中，场上的非 3D 卡可一眼认出卡名，魔陷与怪兽鼠标悬停精准响应，大招特写干净纯粹无任何灰色旧式 GUI 或遮挡文字。
- **⑤ 量化验收标准与工作量**：
  - 实机截屏检验：无灰色 IMGUI、无无字空白 Tier 3 卡、无黑死天空、特写镜头不遮阶段条；同一格位反复盖覆/特召 20 次后 `Find("Summon Ground Ring")` 数量恒等于当前在场 3D 怪兽数。预计 **1 人天**。

---

#### `R2-P1-04`：Addressables 仍为空壳（资源分组空 + 场景静态绑定短路，运行句柄恒为 0）

- **① 问题现象与源码证据**：
  1. **Addressables 资源分组为空**：查看 [Duelverse Monsters.asset#L17](../client/UnityProject/Assets/AddressableAssetsData/AssetGroups/Duelverse%20Monsters.asset#L17)，核心字段明确写着 **`m_SerializeEntries: []`**，没有任何一张怪兽 Prefab 被真正注册进 Addressables 分组！
  2. **场景静态引用强制截流异步路径**：[DuelArena.unity#L2017-L2029](../client/UnityProject/Assets/Game/Arena/DuelArena.unity#L2017-L2029) 在 `MonsterVisualFactory.monsterPrefabs` 中依然把 `90000001`–`90000009` 全数静态直接引用；而 [VisualBoardState.Support.cs#L137-L157](../client/UnityProject/Assets/Game/Presentation/VisualBoardState.Support.cs#L137-L157) 永远先调用同步 `factory.CreateMonster`，命中非空后**根本不会走到 `CreateMonsterAsync` 和 `Addressables.InstantiateAsync`**！
  3. 仅依赖静态字段 `MonsterVisualFactory.ActiveAddressableMonsterHandles` 在真实打包对局中永远等于 **`0`**。
- **② 根因分析**：
  - 尽管 `MonsterVisualFactory` 补写了一段 `Addressables` 异步代码并清理旧 `link.xml`，但未能让 Editor 脚本把 6 只怪兽 Prefab 真正写入 `Duelverse Monsters` 分组，且同步直引列表未被清空。
- **③ 改造方向与具体实施方案**：
  1. 执行 `Addressables` 分组注册脚本，确保 `90000001`–`90000009` 及未来扩展怪兽 Prefab（`Assets/Game/Monsters/AstralGenesis/*.prefab`）正式登记入 `Duelverse Monsters` 组并以 `monster/<id>` 为 Address Key；从 `DuelArena.unity` 场景移除 `monsterPrefabs` 静态直接数组（或仅作紧急缺失回退，运行时优先走 `CreateMonsterAsync`）。
  2. 规范 `CreateMonsterAsync` 逻辑：始终优先尝试从 Addressables 加载 `monster/<id>`；加载完毕且若在此异步窗口内该 `CardView` 已被销毁，必须立即 `ReleaseInstance` 避免句柄泄露。
  3. 在 10 局压测与 `PlayerSmokeRunner` 中新增硬断言：**对局中曾登场过 3D 怪兽后 `PeakActiveAddressableHandles > 0`，退回大厅后 `ActiveAddressableMonsterHandles == 0`**。
- **④ 预期效果**：
  - 真正实现怪兽重资产按需异步流式加载与退场彻底卸载，为 Phase 4/5 扩充数十上百张卡池而不爆 M1 Pro 内存提供真正的技术架构兑现。
- **⑤ 量化验收标准与工作量**：
  - `Duelverse Monsters.asset` 含 ≥ 6 条真实 Entry；独立构建日志明确构建出 Addressables AssetBundle；10 局压测中验证 `PeakActiveAddressableHandles >= 2` 且每局退回大厅后归零。预计 **0.5 人天**。

---

#### `R2-P1-05`：联机 Seat 1 视角倒置 + `runInBackground = 0` 切窗断泵 + 取消匹配与断线缺失提示

- **① 问题现象与源码证据**：
  1. **Seat 1 玩家屏幕倒置**：当玩家被 Go Gateway 分配到座位 1（`humanSeat == 1`）时，虽然手牌与操作权限切换到了 Seat 1，但 [ArenaVisuals.cs#L27-L39](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L27-L39) 完全没有根据 `humanSeat` 调整相机！主相机依旧死锁在 `P0` 后方看向 `+Z`，导致 **Seat 1 玩家自己的怪兽与魔陷全在屏幕最远的对侧反面向后站立，对手的怪兽反而怼在自己面前**，无法正常点击选格与拖拽攻击！
  2. **`runInBackground = 0` 导致本地双窗口/切窗测试必定冻住心跳**：[ProjectSettings.asset#L89](../client/UnityProject/ProjectSettings/ProjectSettings.asset#L89) 仍为 `runInBackground: 0`！玩家在一台 Mac 上开两窗口测试联机，或切换微信/浏览器查资料超过数十秒，后台窗口的 `Update()` 停止执行 `remote.Pump()` 和计时，极易卡死界面状态或错过重连时机。
  3. **取消匹配协程与局中掉线未正确处理**：
     - [DuelSessionManager.Remote.cs#L58-L62](../client/UnityProject/Assets/Game/App/DuelSessionManager.Remote.cs#L58-L62) `CancelRemoteMatch()` 未中止正在跑的 `InitializeRemoteAsync` 协程（如玩家在第 10 秒点“取消”，回到大厅第 20 秒协程超时仍会强行弹窗）；
     - [DuelSessionManager.cs#L238-L252](../client/UnityProject/Assets/Game/App/DuelSessionManager.cs#L238-L252) `Update()` 只在联机初始化阶段检查 `remote.Failed`，进入决斗后若彻底断网/超时超过 Gateway 宽限期，玩家只能对着静止桌面发呆而无任何错误提示或重连中提示。
- **② 根因分析**：
  - 仅实现了本地 AI 单机 `Seat 0` 视角与自动化脚本的无相机操作，缺乏真人在双客户端 Seat 1 窗口与后台失焦场景的实机联调。
- **③ 改造方向与具体实施方案**：
  1. 为 `ArenaVisuals`（及 `CinemachineTrackExecutor`、`AttackArrowController`）注入 `viewerSeat`：当 `viewerSeat == 1` 时，自动将主相机对称翻转至 `z > 0` 看向 `-Z` 并旋转 `180°`，使无论哪一席玩家永远以“底部己方、顶部敌方”的直观主视角操作决斗盘（同步适配手牌拖放和地面点击朝向）。
  2. 将 `ProjectSettings.asset` 的 `runInBackground` 设为 `1`。
  3. 跟踪并在 `CancelRemoteMatch`/`StopDuel` 中精准 `StopCoroutine` 取消匹配协程；在 `Update()` 中持续检测 `remote.Failed` 或连接断开状态，HUD 顶部弹出“网络重连中 / 已断开连接”非阻塞条并在致命失败时调用 `Fail()`。
- **④ 预期效果**：
  - 两名真实玩家（哪怕同一台电脑双开窗口互相切窗）进行在线对战时，Seat 0 与 Seat 1 玩家各自拥有完全对称正确的下己上敌视角、稳定不断线的心跳和清晰的重连状态反馈。
- **⑤ 量化验收标准与工作量**：
  - 同一台 Mac 双开两份正式 `.app` 并相互切换焦点打满 1 局：Seat 1 相机 Z > 0 且己方怪兽位于画面下半部；匹配到第 3 秒点取消不再回大厅后迟发超时弹窗；杀掉 Gateway 后前端弹出中文“连接失败”并允许安全返回大厅。预计 **0.8 人天**。

---

#### `R2-P1-06`：Toon 着色器缺法线贴图属性 + 静态材质缓存跨场景丢边缘光 + 溶解材质泄露

- **① 问题现象与源码证据**：
  1. **Toon Shader 实际未支持法线与自发光贴图**：提交 `a57fdb4` 声称“保留法线贴图与逐卡边缘光”，但检查 [Duelverse_ToonLit.shadergraph](../client/UnityProject/Assets/Game/Presentation/Duelverse_ToonLit.shadergraph) 与 [DuelverseToon.mat](../client/UnityProject/Assets/Game/Presentation/Resources/DuelverseToon.mat#L45-L53)，Shader 暴露的属性中只有 `_BaseMap`、`_BaseColor`、`_Dissolve`、`_EdgeWidth`、`_NoiseScale`、`_EdgeColor`、`_RimStrength`，**根本没有 `_BumpMap`、`_EmissionMap`、`_OcclusionMap`！** 因此 [MonsterVisualFactory.cs#L181-L185](../client/UnityProject/Assets/Game/Presentation/MonsterVisualFactory.cs#L181-L185) 对所有 GLB 模型的 `normalTexture` / `emissiveTexture` / `occlusionTexture` 拷贝在 Toon 模式下全部因 `!target.HasProperty(...)` 默默失效！
  2. **静态材质缓存跨场景串味丢边缘光**：[MonsterVisualFactory.cs#L114](../client/UnityProject/Assets/Game/Presentation/MonsterVisualFactory.cs#L114) 大厅/图鉴预览调用 `PrepareMonsterInstance(root, 0)` 时向静态缓存字典 `gpuCompatibleMaterials[source.GetInstanceID()]` 存入了 **`cardId == 0`（无每卡边缘光设置）** 的材质；随后进战场创建同只怪兽时直接命中该静态缓存，**跳过 `L190` 逐卡边缘光赋值，且同种材质实例与跨场景内存长期驻留从不销毁**。
  3. **溶解效果克隆材质未释放 + 攻宣单测失效**：[PresentationTrackExecutors.cs#L114](../client/UnityProject/Assets/Game/Presentation/PresentationTrackExecutors.cs#L114) 用 `renderer.materials` 生成整套新运行时材质实例驱动 `_Dissolve`，`MonsterDissolveEffect` 无 `OnDestroy()` 销毁这批材质；同时 [AttackPresentationPlayCheck.cs#L44](../client/UnityProject/Assets/Editor/AttackPresentationPlayCheck.cs#L44) 直接实例化原 prefab 而未调用 `PreparePreviewModel`，导致怪兽被破坏时用的是原生不支持 `_Dissolve` 的 glTF Shader，自动化并未覆盖真实战场破坏溶解。
- **② 根因分析**：
  - `MonsterVisualFactory` 为减批次使用全局静态缓存与动态拷贝，却未核对目标 ShaderGraph 属性名及多卡共用/跨场景卸载边界。
- **③ 改造方向与具体实施方案**：
  1. 在 `Duelverse_ToonLit.shadergraph` 中正式补全 `_BumpMap`（Normal Texture + `_BumpScale`）与 `_EmissionMap`/`_EmissionColor`（驱动 HDR Bloom 自发光细节）；
  2. 移除 `gpuCompatibleMaterials` 对 `cardId == 0` 的共享覆盖，或直接按 `(sourceMaterialInstanceId, cardId)` 作实例作用域管理并在 `MonsterVisualFactory.OnDestroy()` 清理，改为通过 `MaterialPropertyBlock` 动态注入逐卡 `_EdgeColor` 与 `_Dissolve`，**一并解决共享材质实例克隆内存泄露与批处理破坏问题**；
  3. 更新 [AttackPresentationPlayCheck.cs#L44](../client/UnityProject/Assets/Editor/AttackPresentationPlayCheck.cs#L44) 调用 `PreparePreviewModel` 并断言被破坏分支运行结束后存在 `_Dissolve >= 0.99f`。
- **④ 预期效果**：
  - 所有 3D 怪兽在大厅与战场同时具备清晰法线凹凸质感、HDR 自发光、逐卡专属色彩描边以及破坏时的灼烧边缘消散特效，十局后材质对象计数零泄露。
- **⑤ 量化验收标准与工作量**：
  - `Duelverse_ToonLit.shadergraph` grep 实证存在 `_BumpMap`、`Emission` 与 `_Dissolve`；`-attackPresentationCheck` 实测怪兽执行 Toon 破坏溶解至完全消失并输出 PASS；10 局压测活跃材质增长 = 0。预计 **0.8 人天**。

---

#### `R2-P1-07`：`RemoteWebSocketAdapter.TrySubmitResponse` 在 Unity 主线程同步阻塞发送网络包

- **① 问题现象与源码证据**：
  - [RemoteWebSocketAdapter.cs#L161](../engine/Duelverse.EngineAdapter/RemoteWebSocketAdapter.cs#L161) 中：
    `try { SendAsync(command).GetAwaiter().GetResult(); }`
  - 每当玩家在手牌扇、选卡面板、攻击箭头或连锁弹窗点下任意指令时，UI 主线程直接在 `OnClick` 回调里同步阻塞等待 WebSocket 异步发送完成。一旦本地网卡拥塞、Gateway 短暂 GC 或发生断线，`Wait/GetResult` 会直接卡死整个 Unity 渲染与消息泵甚至引发死锁。
- **② 根因分析**：
  - T8 虽然把接收改为了异步读 + `Pump()` 主线程派发，却把发送侧的同步阻塞遗留在原地。
- **③ 改造方向与具体实施方案**：
  - 在 `RemoteWebSocketAdapter` 内部增设线程安全待发队列 `ConcurrentQueue<ClientCommandWire>`（或带信号量的后台发送循环），`TrySubmitResponse` 非阻塞入队并立即返回，由后台 Socket 循环异步发送；发送失败则设置断线重连标记并交由 `Pump()` 在主线程上报状态。
- **④ 预期效果**：
  - 联机对局点击出牌与响应时帧率恒定顺滑，即使弱网抖动或服务器重启也不会让 Unity 画面冻屏哪怕 10 毫秒。
- **⑤ 量化验收标准与工作量**：
  - 源码 `RemoteWebSocketAdapter.cs` 全文消除 `.GetResult()` / `.Wait()` 等主线程阻塞等待；`-remoteWebSocketCheck` 与真双进程断线重连 100% 通过。预计 **0.3 人天**。

---

#### `R2-P1-08`：`ArenaVisuals` 程序化资源与 10 处 UI 动态字体未在生命周期结束时销毁

- **① 问题现象与源码证据**：
  - [ArenaVisuals.cs](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs) 在运行时动态创建了 `VolumeProfile`（[L49](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L49)）、合并网格 `merged`（[L110](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L110) / [L188](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L188)）与多份 `Material`（[L134](../client/UnityProject/Assets/Game/Presentation/ArenaVisuals.cs#L134)），但全文件**没有任何 `OnDestroy()` 方法释放它们**，每次切换回大厅再开新局都会在 Native 堆多残留一份场景级 GPU 网格与 Profile！
  - 此外，在全仓 11 处使用 `Font.CreateDynamicFontFromOSFont` 的类里，只有 `MonsterGalleryUi` 在 `OnDestroy()` 中销毁了 `font`，其余 10 个 UI 组件均未销毁自建的字体句柄（结合 `R2-P0-02` 改为全局共享 `UiFontProvider` 后可一次根治）。
- **② 根因分析**：
  - 对非 `DontDestroyOnLoad` 的运行时动态对象缺乏成对的 `Destroy(mesh/material/profile)` 习惯。
- **③ 改造方向与具体实施方案**：
  - 为 `ArenaVisuals` 记录创建出的所有运行时 `Mesh`、`Material` 与 `VolumeProfile` 引用并在 `OnDestroy()` 中依次 `Destroy()`；完成 `R2-P0-02` 的全局唯一只读共享 `UiFontProvider` 替换所有组件自建字体。
- **④ 预期效果**：
  - `DuelArena` 往返大厅 10 局甚至 100 局后，非托管 Mesh/Material/Font 内存彻底保持水平稳定。
- **⑤ 量化验收标准与工作量**：
  - 10 局压测中活跃 Mesh / Material / Font 增长数 ≤ 2，`t8-performance.json` 内存增长继续优于 ≤ 5 MiB（红线 ≤ 150 MiB）。预计 **0.2 人天**。

---

### 3.3 P2 级工程卫生与测试防呆问题（5 项）

---

#### `R2-P2-01`：仓库 `docs/validation/audit/` 混入开发者全屏个人桌面截图（隐私与开源卫生隐患）

- **① 问题现象与证据**：
  - 二轮审计时仓库曾包含 `t8-lobby.png`（2.0 MB）与 `t8-arena-vfx.png`（2.2 MB），两张图片均使用全屏截取，画面外露了开发者整套 macOS 菜单栏、个人邮箱/账户状态、Dock 栏及周围 IDE/聊天窗口信息，不符合开源仓库公开提交规范。两张截图现均已删除。
- **② 根因分析**：
  - 前次截图未使用 `screencapture -l <WindowId>` 按目标游戏窗口裁剪。
- **③ 改造方向与具体实施方案**：
  - 删除含个人桌面的整屏截图 `t8-lobby.png` 与 `t8-arena-vfx.png`，统一使用本次二轮审计的纯窗口抓拍方式（`screencapture -x -l <WindowId>`，如 [audit-r2](validation/audit-r2/) 所示仅保留 Duelverse 应用窗口本身），并在需要时通过 Git 历史清理/替换更新引用。
- **④ 预期效果**：
  - 开源仓库内全部截图干净专业，彻底杜绝任何开发机个人桌面、账密或私密对话泄露。
- **⑤ 量化验收标准与工作量**：
  - `docs/validation/` 下全量 PNG 逐一审核仅为游戏/Editor 目标窗口；零菜单栏或个人聊天窗画面。预计 **0.1 人天**。

---

#### `R2-P2-02`：T8 验证报告存在多处失实口径与已失效 `/tmp` 路径

- **① 问题现象与证据**：
  - 审计时的 [t8-release-gate.md](validation/t8-release-gate.md) 曾声明最终包位于已被清理的 `/tmp` 临时路径，该文件本机已不存在；
  - 审计时的 `t8-remediation-matrix.md` 曾宣称 `-replayTheatreCheck` 已覆盖 3D 复演、Addressables 句柄路径可用，与源码实际（从未进入 `DuelArena`、分组空列表 `[]`）不符；
  - 审计时的 [t8-release-gate.md](validation/t8-release-gate.md) 未在表格中显式标注 `windows-wine-lobby.png` 实测全屏中文空白问题；`a57fdb4` 提交信息声称保留法线贴图与实际 Shader 缺失属性不符。
- **② 根因分析**：
  - 验收文档未按最终代码真实覆盖边界做核对，且引用了易失性的 `/tmp` 路径。
- **③ 改造方向与具体实施方案**：
  - 二轮整改收尾后统一以仓库内持久路径 `client/UnityProject/Builds/release-macos-arm64/` 与 `release-windows-x64/` 重建并出具全新 `t9-release-gate.md`（同步在 `06` / `07` 标注当前最新验证口径），严格遵循“未跑通/未目视确认不写 PASS”。
- **④ 预期效果**：
  - 任何后续开发者均可在仓内直接验证对应的真实文件、真实脚本与真实截图，文档与代码 100% 严丝合缝。
- **⑤ 量化验收标准与工作量**：
  - 全仓库文档 grep 校验无有效 Gate 声明依赖 `/tmp/...` 路径，且表格状态与实际代码测试覆盖完全一致。预计 **0.2 人天**。

---

#### `R2-P2-03`：残留 URP 模板垃圾与打开 Unity 6 自动删 `link.xml` 污染工作区

- **① 问题现象与证据**：
  - `git ls-files` 显示仍跟踪残留的 URP 模板元文件 `client/UnityProject/Assets/TutorialInfo.meta` 与 `client/UnityProject/Assets/Settings/SampleSceneProfile.asset(.meta)`；
  - 只要以图形模式打开 Unity 6 Editor 运行检查，Unity Addressables 模块便会自动删掉 Git 跟踪的 `client/UnityProject/Assets/AddressableAssetsData/link.xml(.meta)` 导致 `git status -s` 变脏。
- **② 根因分析**：
  - 清理模板时遗漏 `.meta` 与配置文件，且 Addressables 构建生成的临时 `link.xml` 被错误纳入 Git 跟踪。
- **③ 改造方向与具体实施方案**：
  - 移除残留的 `Assets/TutorialInfo.meta` 和 `Assets/Settings/SampleSceneProfile.asset(.meta)`；将 `Assets/AddressableAssetsData/link.xml*` 或对应构建生成物设为打包期自动生成并列入 `.gitignore`（或锁定为只读禁止误删），保证无论 `-batchmode` 还是图形打开 Unity 6 后 `git status` 均绝对干净。
- **④ 预期效果**：
  - 工程洁癖零污染，日常启动 Unity Editor 跑测试不会莫名其妙改脏 Git 工作区。
- **⑤ 量化验收标准与工作量**：
  - 图形打开 Unity 6 跑完所有 PlayMode 检查后退出，执行 `git status -s` 输出完全为空。预计 **0.1 人天**。

---

#### `R2-P2-04`：Windows x64 仍缺原生真机运行与端到端对战校验

- **① 问题现象与证据**：
  - 虽然补充了 Linux Docker + Wine 9.0 的冒烟脚本 [verify_windows_wine.sh](../tools/verify_windows_wine.sh)，但 Wine 无法连 Go Gateway（WinHTTP 限制），且当前脚本只测了启动后等 45 秒截一张大厅图（还暴露出全屏无字）即 PASS，**从未验证 Windows 版开一局本地 OCGCore 对局、WindBot 外接进程调用和实际联机**。
- **② 根因分析**：
  - 本地开发机仅为 Mac，尚未在真实 Windows 10/11 环境或完整的跨端冒烟命令上校验对局。
- **③ 改造方向与具体实施方案**：
  - 将 [verify_windows_wine.sh](../tools/verify_windows_wine.sh) 升级为**“启动大厅截屏校验文字非空 + 传入 `-duelverseSmoke` 真正在 Wine 里使用 `ocgcore.dll` 完整打完 1 局 AI 对战并输出 PASS + 仅在退出码与结果通过才放行”**；另外在具备 Windows 10/11 真机时补跑一次原生 `Duelverse.exe` 双端联机验收清单并记录。
- **④ 预期效果**：
  - 即便在 macOS 开发机上，也能通过增强版 Wine/自动化门禁切实验证 Windows `ocgcore.dll` P/Invoke 栈、字体渲染与本地主循环，极大压缩上线真机风险。
- **⑤ 量化验收标准与工作量**：
  - 增强版 `verify_windows_wine.sh` 在无异常情况下打完本地 OCGCore 决斗并产出一个文字清晰完整的 `lobby.png` 与 `arena.png`。预计 **0.3 人天**。

---

#### `R2-P2-05`：自动化测试金字塔存在 6 大“假绿”盲区

- **① 问题现象与汇总**：
  1. **LINQ `.All()` 空集永真陷阱**：[DuelWorkerSessionTests.cs#L77-L79](../engine/Duelverse.Tests/DuelWorkerSessionTests.cs#L77-L79) 未先判非空；
  2. **Editor 与 Standalone 渲染路径分裂**：`DuelVfxFallback` 用 `!Application.isEditor` 切换两套粒子机制，导致 PlayMode 检测过关但真包跑不同代码；
  3. **UI 测试直接跳过场景与布局校验**：`DeckBuilderCheckRunner` 创建组件同帧销毁或未查元素矩形碰撞，`ReplayTheatrePlayModeCheck` 不切进 `DuelArena` 3D 场景，`AttackPresentationPlayCheck` 在 `Lobby` 不经 `PreparePreviewModel` 跑测试；
  4. **音频静默降级无感知**：JSON 动作名改名或打错字时 `AudioTrackExecutor` 默认返回 440Hz，日志完全 0 Warning；
  5. **Addressables 零句柄不报警**：`ActiveAddressableMonsterHandles` 为 0 时从不报错，导致空分组长期隐藏；
  6. **只读文件冷启动未测试**：未清理 `persistentDataPath` 导致 `File.Copy` 遗传 `0444` 权限直到真新用户安装才会踩爆。
- **② 根因分析**：
  - 现有测试偏重“执行流程不抛异常、计数非负”，缺少“像素可见性/组件互不重叠/非空集合前置/跨场景清理残留”类硬约束。
- **③ 改造方向与具体实施方案**：
  - 针对上述 6 条逐一在对应单元测试与 PlayMode Gate 中加硬性前置断言与像素/边界断言（例如每个 `VisualBoard`/`VFX`/`Audio`/`Addressables` 测试强制断言实际命中的真实路径而非回退兜底）。
- **④ 预期效果**：
  - 彻底堵死“测试全绿、实机拉胯”的盲区，让每一次 CI/本地门禁都能真正兜住发版体验与安全底线。
- **⑤ 量化验收标准与工作量**：
  - 修复全部 6 类断言盲区后，在任何回归破坏（如删光 Addressables 条目、改错 JSON 音效名、造 UI 重叠）时对应测试必须**精准红灯报错**，修复后全绿通过。预计 **0.3 人天**。

---

## 第四章：二轮整改执行路线图与资源排期（预计 9.5 人天）

建议按以下三个串联里程碑推进（严格遵循先安全与可用性红线 → 再核心 3D 演出与视觉表现 → 最后跨端发版与自动化防呆收口）：

```mermaid
flowchart TD
    S0["基线: ae76dc9 (二轮审计有条件不通过)"] --> S1
    subgraph S1["Milestone S1: P0 安全、字体与回放/权限阻断清零 (~2.5 人天)"]
        direction TB
        A1["R2-P0-01: 服务端 visualEvents 迷雾修复 + 卡组规则校验 + 真非空单测"]
        A2["R2-P0-02: 内置 SIL OFL 中文字体 + 全局 UiFontProvider (消除 Windows 全屏无字)"]
        A3["R2-P0-04/05: 3D 回放泄露/空选修复 + 只读拷贝 chmod + Seat1视角/runInBackground/非阻塞发包"]
    end
    S1 --> S2
    subgraph S2["Milestone S2: 核心卖点特效、音效、3D/UI 重塑 (~4.5 人天)"]
        direction TB
        B1["R2-P0-03: 重构 5 套 HDR Bloom VFX Graph + 对齐光束坐标 + 修 AudioTrackExecutor 3重Bug"]
        B2["R2-P1-01/02: 修复图鉴/构筑器/HUD重叠裁切 + 3D王牌正面展示与卡组联动"]
        B3["R2-P1-03/06/08: Tier3卡面标识 + 星空穹顶 + 去IMGUI + Toon法线/PropertyBlock + 资源销毁"]
    end
    S2 --> S3
    subgraph S3["Milestone S3: 真 Addressables、洁净双端发版与测试防呆 (~2.5 人天)"]
        direction TB
        C1["R2-P1-04: 真 Addressables 注册与流式卸载 (峰值句柄大于0再归零)"]
        C2["R2-P0-06 & P2: 统一唯一洁净 Builds/ + 删个人桌面截图 + 修 Wine 对局脚本 + 6大测试防呆"]
        C3["执行 R2-CHK-01 ~ R2-CHK-08 终极放行门禁"]
    end
    S3 --> PASS["✅ 正式发版放行 (Release Ready)"]
```

| 里程碑 | 包含问题编号 | 预计工时 | 阶段交付物与核心目标 |
| :--- | :--- | :---: | :--- |
| **Milestone S1**<br>（安全与双端可用红线） | `R2-P0-01`、`R2-P0-02`、`R2-P0-04`、`R2-P0-05`、`R2-P1-05`、`R2-P1-07` | **~2.5 人天** | 彻底堵死联机 `visualEvents` 信息迷雾泄露；解决 Windows 全屏无字；修好 3D 回放泄露、只读包拷库权限、Seat 1 倒置视角与异步发包。 |
| **Milestone S2**<br>（魂级特效、音效与视效交互重塑） | `R2-P0-03`、`R2-P1-01`、`R2-P1-02`、`R2-P1-03`、`R2-P1-06`、`R2-P1-08` | **~4.5 人天** | 让核心卖点从“黄圆点+440Hz哔声”脱胎换骨为真正带有 HDR Bloom、连续射线、符文光柱与差异化音效的 3D 决斗演出；界面零重叠、怪兽全部正面迎人、材质资源零泄露。 |
| **Milestone S3**<br>（真 Addressables、洁净发版与门禁） | `R2-P1-04`、`R2-P0-06`、`R2-P2-01`–`05` | **~2.5 人天** | 落地真 Addressables 按需加卸载；输出最新 SHA 的纯洁双端产品包；清理涉隐整屏截图、补齐 Windows 对局检查与 6 大自动化盲区，全绿通过 `R2-CHK-01`~`08`。 |

---

## 第五章：为什么“135/135 + 13/13 全绿”仍潜伏 6 个 P0 —— 测试防呆教训与终极核验表

### 5.1 工程防呆 6 条核心教训

1. **永远警惕集合断言的“空序列真值（Vacuous Truth）”**：任何使用 `.All(...)` 的安全与迷雾单测，必须先显式断言目标集合 `.Count >= N`，杜绝测试夹具未触发事件带来的虚假绿灯。
2. **绝不让 PlayMode 与真包走两套分裂代码分支**：在关键表现类（如 `DuelVfxFallback`）里用 `Application.isEditor` 切分两套逻辑，等于把真包代码长期排除在 Editor 自动化保护网外。
3. **跨平台内置开源字体，绝不赌操作系统字库**：`CreateDynamicFontFromOSFont("PingFang SC")` 是典型的单机 macOS 盲区，Windows 与最小化容器立刻裸奔无字。
4. **渲染与布局测试不能只问 `Active == true`**：`monsterGalleryCheck` 过了但卡片全掉下半屏、`attackPresentationCheck` 过了但场景背景是大厅、`visualBoard` 过了但 Tier 3 卡面空白——**必须对“兄弟控件零重叠 / 字体可绘制 / 3D 目标与画面中心对齐 / 必杀像素连贯度”加硬编码与真机目视门禁**。
5. **只读分发测试必须清空缓存盘后再测冷启动**：不清 `Application.persistentDataPath` 的 `chmod -R a-w` 测试无法发现从只读包首次拷出的 `.db` 依然不可写。
6. **严禁基于 `/tmp` 或旧时间戳包发布验收结论**：所有放行测试必须直接执行在仓库唯一发布产物的当前 `HEAD` 上，并与带 Git SHA 的 `build-manifest.json` 互相核验。

### 5.2 二轮整改后终极发版放行清单（`R2-CHK-01` ~ `R2-CHK-08`）

只有以下 **8 条**在全新冷启动实测与自动化复验中**100% 目视与命令全绿**，方允许签发正式发布许可：

- [x] **R2-CHK-01（安全迷雾与协议规则底线）**：`.NET` 138/138、Go `-race` 与 `vet` 全绿；真实对局夹具先断言敌方手牌/抽取/盖卡事件数 > 0，再断言未公开卡 `Code == 0`；非法卡组被 `DeckRules.Validate` 与服务端拒绝。证据见 [t9-release-gate.md](validation/t9-release-gate.md#2-自动化门禁)。
- [x] **R2-CHK-02（跨平台字体与 Wine/Windows 实机可读性）**：内置 Noto Sans SC + `UiFontProvider`；`tools/verify_windows_wine.sh` 在 Wine 内完整跑通 1 局本地 OCGCore 对局（`decisions=148`），大厅 `bright_text_percent=2.49037`、决斗盘 `1.45996`，中文按钮与标题清晰可读。证据见 [t9-release-gate.md](validation/t9-release-gate.md#42-windows-x64--wine) 与 [t9-windows-wine-player.log](validation/audit-r2/t9-windows-wine-player.log)。
- [x] **R2-CHK-03（全新冷启动只读包构建与保存）**：清空 `~/Library/Application Support/com.duelverse.game` 后，对唯一 `Builds/release-macos-arm64/Duelverse.app` 执行 `chmod -R a-w`，启动与 smoke 对局成功；首次拷库权限为 `0644`，`sqlite3` 写入返回 `SQLITE_WRITE_OK`；`-deckBuilderCheck` 已覆盖 DB 保存与 YDK 导出路径，退出无残余进程，`codesign --verify --deep --strict` 依然有效。
- [x] **R2-CHK-04（UI 零重叠、零裁切与 3D 正面展示）**：大厅两套卡组均联动中文名与正面 3D 王牌；图鉴 6 只怪兽正面全可见、全列表可滚动；构筑器三区零重叠；HUD 详情框不遮挡 LP、墓地 15 张完整；全部屏幕无灰色 `OnGUI` 调试框。证据见 [t9-release-gate.md](validation/t9-release-gate.md#2-自动化门禁)。
- [x] **R2-CHK-05（灵魂卖点特效、真实音效与 Toon 破坏）**：10 个 VFX Graph 资产逐一出像素；Wine 实拍必杀为连续金色光束而非孤立圆点；3 个 JSON `audio.action` 各自生成非 440Hz 差异化波形且首尾 10ms 归零；Toon 溶解与燃烧边缘像素检测通过。证据见 [t9-release-gate.md](validation/t9-release-gate.md#2-自动化门禁) 与 [t9-windows-wine-arena.png](validation/audit-r2/t9-windows-wine-arena.png)。
- [x] **R2-CHK-06（真 3D 回放与干净退出）**：无回放文件时 3D 入口安全禁用；有 `.dvr` 时直接切入 3D `DuelArena` 复演，右键环绕/WASD 平移、暂停/倍速可用；返回大厅后 `Replay Controls` 与控制器零残留。证据见 [t9-release-gate.md](validation/t9-release-gate.md#2-自动化门禁)。
- [x] **R2-CHK-07（真双端同机对称联机 + `kill -9` 重连）**：两份独立正式 Player 经 Gateway 打满一局；Seat 1 强杀前完成 40 次决策，`kill -9` 后重启输出 `resume-room=room-50459a099065dc4e`、`last-sequence=184`、`resumed=1`，续局 9 次并正常结算；`-remoteLifecycleCheck` 实测取消匹配超过旧 20 秒窗口无迟到错误，杀 Gateway 后弹出中文“连接失败”并进入错误页；Seat 1 相机镜像、`runInBackground=1`、发送队列非阻塞；Addressables 峰值 6、返大厅 0。证据见 [t9-remote-a.progress](validation/audit-r2/t9-remote-a.progress)、[t9-remote-b.progress](validation/audit-r2/t9-remote-b.progress)、[t9-remote-a-result.json](validation/audit-r2/t9-remote-a-result.json) 与 [t9-remote-lifecycle.txt](validation/audit-r2/t9-remote-lifecycle.txt)。
- [x] **R2-CHK-08（洁净仓库与 M1 Pro 性能红线）**：`Builds/` 仅含当前 SHA 的 `release-macos-arm64` 与 `release-windows-x64`；个人桌面整屏截图已删除；10 局实测 **301.32 FPS / 1% Low 91.94 / Batches 166 / 十局增长 8.36 MiB / Error 0 / Warning 0**，全部满足红线。证据见 [t9-performance.json](validation/t9-performance.json)。

---

## 第六章：整改完成对照（2026-12-12 收口）

### 6.1 19 项问题闭环结果

| 级别 | 编号 | 收口结论 | 主要证据 |
| :--- | :--- | :---: | :--- |
| P0 | `R2-P0-01` | ✅ 已修复 | 真实非空迷雾夹具、卡组规则校验、138 项 `.NET` 测试 |
| P0 | `R2-P0-02` | ✅ 已修复 | 内置 Noto Sans SC、`UiFontProvider`、Wine 中文实测 |
| P0 | `R2-P0-03` | ✅ 已修复 | 10 个 VFX Graph 出像素、连续光束实拍、差异化音频、Toon 溶解 |
| P0 | `R2-P0-04` | ✅ 已修复 | 3D 回放进入 `DuelArena` 并干净退出，无 Canvas 残留 |
| P0 | `R2-P0-05` | ✅ 已修复 | 只读包冷启动首次拷库 `0644` 且可写 |
| P0 | `R2-P0-06` | ✅ 已修复 | `Builds/` 仅保留当前 SHA 的两端标准目录 |
| P1 | `R2-P1-01` | ✅ 已修复 | 图鉴/构筑器/HUD/大厅几何断言，详情框不遮 LP |
| P1 | `R2-P1-02` | ✅ 已修复 | 6 只怪兽正面展示，卡组联动王牌 3D |
| P1 | `R2-P1-03` | ✅ 已修复 | Tier 3 卡面标识、星空穹顶、IMGUI 调试框移除 |
| P1 | `R2-P1-04` | ✅ 已修复 | 6 条真实 Addressables Entry，峰值 6 → 大厅 0 |
| P1 | `R2-P1-05` | ✅ 已修复 | Seat 1 相机镜像、`runInBackground=1`、取消匹配与 Gateway 断线中文提示实测 |
| P1 | `R2-P1-06` | ✅ 已修复 | Toon 法线/自发光/描边、破坏溶解、材质零泄露 |
| P1 | `R2-P1-07` | ✅ 已修复 | `RemoteWebSocketAdapter` 待发队列，主线程无 `.GetResult()`/`.Wait()` |
| P1 | `R2-P1-08` | ✅ 已修复 | `ArenaVisuals` 与动态字体资源释放，10 局热态零增长 |
| P2 | `R2-P2-01` | ✅ 已修复 | 含个人桌面信息的整屏截图已删除 |
| P2 | `R2-P2-02` | ✅ 已修复 | 现行 Gate 统一到仓库内路径与 `t9-release-gate.md` |
| P2 | `R2-P2-03` | ✅ 已修复 | URP 模板残留与 `link.xml` 跟踪污染已清理 |
| P2 | `R2-P2-04` | ✅ 已修复（Wine 端到端） | 增强版 Wine 脚本完成大厅 + 完整本地对局 |
| P2 | `R2-P2-05` | ✅ 已修复 | 6 类假绿盲区均加硬断言；完整清单见 Gate |

### 6.2 最终结论与限制

- **结论**：19/19 闭环，`R2-CHK-01` ~ `R2-CHK-08` 全绿，当前工作区达到可游玩/可宣发验收标准。
- **有效证据**：[t9-release-gate.md](validation/t9-release-gate.md)、[t9-performance.json](validation/t9-performance.json)、[audit-r2](validation/audit-r2/)。
- **环境限制**：本机无原生 Windows 10/11 真机，原生 Windows 双端联机未执行；已由 Wine 端到端本地对局与 macOS 真双进程 `kill -9` 重连覆盖。该限制不冒充原生真机 PASS。
