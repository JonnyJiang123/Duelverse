# R3 三轮审计整改验收（工作区）

验证日期：2026-12-12（Asia/Shanghai）  
审计输入：[10-r3-acceptance-audit.md](../10-r3-acceptance-audit.md)  
平台：MacBook Pro M1 Pro / 16 GB / macOS / Unity 6000.3.30f1 / Metal arm64

> 本文记录 14 项 R3 问题的源码整改、干净 `HEAD` 重建与最终复验。14 项均已闭环；
> 提交链：`68535c8`（整改）→ `2ea6e57`（Wine 复验证据）→ `9ebf6bc`（门禁定稿）
> → `7cf61a9`（干净包重建收尾）→ `5e09e4a`（最终门禁 SHA 定稿）。
> 最终双端发布包从干净 `HEAD`（`5e09e4a`）重建，manifest 实测 `gitDirty=false`、
> `gitSha=5e09e4a…`，并在该包上完成 macOS 正常/只读隔离冒烟与 Wine 双分辨率复验。

## 1. 自动化门禁

| 门禁 | 当前结果 |
| --- | --- |
| `dotnet test engine/Duelverse.sln --no-restore` | **139 / 139 通过**，0 失败 |
| `cd server && go vet ./...` | 通过 |
| `cd server && go test -race -count=1 ./...` | `gateway` / `proto` 通过 |
| `-toonShaderCheck` | `intact=6385 mid=2897 gone=0 intactBurn=0 burn=411`；`TOON_PLAY_CHECK_PASSED` |
| `-duelVfxGraphCheck` | 10 个资产均 `pixels >= 804`；光束 `coverage=1.000`；`DUEL_VFX_GRAPH_CHECK_PASSED` |
| `-duelVfxFallbackCheck` | `DUEL_VFX_FALLBACK_CHECK_PASSED` |
| `-attackPresentationCheck` | 必杀长度按炮口到目标距离校验（`<=1.05x`）、Abort 与重播通过；`ATTACK_PRESENTATION_CHECK_PASSED` |
| `-monsterGalleryCheck` | 6 模型、列表文字、视口 `[8%,92%]`、必杀目标正前方、动作/Socket/全部必杀通过；`warnings/errors=0` |
| `-deckBuilderCheck` | `DECK_BUILDER_PLAYMODE_PASSED`；`warnings/errors=0` |
| `-replayTheatreCheck` | 自动存档、确定性复演、3D 回放、自由相机与清理通过；顶部回放条 `covered=0` 棋盘格；`warnings/errors=0` |
| `-audioPresentationCheck` | 10 份模板、7 个差异化 action；`AUDIO_PRESENTATION_CHECK_PASSED` |
| `-duelHudCheck -visualBoardCheck` | HUD、Seat 1 镜像、Tier 3 魔陷卡名/卡面、异步攻转守 `PendingCard` 与原生对局通过；`warnings/errors=0` |
| `-hologramCheck` | 24 张卡 ID、卡面纹理、未知卡兜底与 CC0 模板通过；`warnings/errors=0` |
| `AddressablesAudit` | `ADDRESSABLES_AUDIT_PASSED entries=6` |
| `-remoteBannerCheck` | 重连横幅出现、错误页切换清除、`Hide()` 后 0 残留；`warnings/errors=0` |
| `-remoteLifecycleCheck` | 真实 Gateway：取消匹配与断线中文错误路径通过 |
| `git diff --check` | 通过 |
| `git ls-files '*.progress' '*.peak'` | 0 个跟踪项 |
| `bash -n tools/verify_windows_wine.sh` | 通过 |
| 脏树发布构建 | 预期拒绝：`Refusing release build from a dirty worktree`（需显式 `DUELVERSE_ALLOW_DIRTY=1` 才能做非发布冒烟构建） |
| 自研 `.cs` 行数 | 本轮触及文件均 `< 400` 行；`DuelWorkerSession` 已拆分可见性逻辑 |

## 2. R3 问题闭环

| 编号 | 当前状态 | 实现与证据 |
| --- | --- | --- |
| `R3-P0-01` | 源码闭环 | 图鉴列表与墓地/除外行文字改为四边 Stretch；`UiGeometryCheck` 强制 `>=180px`、可见字符和首选字宽；图鉴门禁 `warnings/errors=0` |
| `R3-P0-02` | 源码闭环 | Toon Shader 仅在 `_Dissolve > 0.001` 时采样噪声与灼烧；存活帧 `intactBurn=0`，半溶解 `burn=411`，完全溶解 `gone=0` |
| `R3-P0-03` | 源码闭环 | 白 RGB + Alpha 径向光束纹理、Additive 混合、`BeamLength` 接线、连续 LineRenderer 与速度拉伸粒子；VFX 10/10 出像素且连续性 `1.000`；图鉴目标跟随模型 forward |
| `R3-P0-04` | 源码闭环 | 回放条改为顶部 `820×86` 紧凑栏，避开双方 LP、手牌与阶段栏；按相机投影断言 32 格棋盘 `covered=0`；文字 BestFit、按钮居中；自由相机禁用或 `ESC` 恢复初始机位 |
| `R3-P1-01` | 源码闭环 | 瞬时重连与终态失败分离；恢复后自动隐藏横幅；新增 `-remoteBannerCheck` 验证切换错误页与 `Hide()` 后 0 残留；真实 Gateway 生命周期门禁通过 |
| `R3-P1-02` | 源码闭环 | 工具栏/状态 BestFit，构筑器“清空”与列表留距；图鉴舞台隔离至 `y=-4000`，6 模型包围盒投影强制落在视口 `[8%,92%]` |
| `R3-P1-03` | 源码闭环 | 水平 Additive 符文环、卡型色带与更大标签、未旋转悬停碰撞体、PendingCard/朝向同步、Astral Sky；表侧魔陷强制校验卡名与共享卡面纹理；场地/除外分离由投影几何门禁覆盖 |
| `R3-P1-04` | 源码闭环 | `DuelArena.unity` 的 `monsterPrefabs: []`；Addressables 仅注册 6 资产；共享材质缓存不再被战场销毁 |
| `R3-P1-05` | 源码闭环 | 服务端可见性统一为 `(Position & 0xA) != 0`，移动/位置/位置事件按事件当前位置判定；迷雾回归测试通过 |
| `R3-P1-06` | 闭环 | Build Manifest 增加 `gitDirty`；脏树默认拒绝发布；OFL 随包复制并校验；smoke 创建用户库、打开可写仓储并 `VerifyWritable()`；普通路径 `Duelverse/Duelverse` 与 CFFIXED 隔离路径 `com.duelverse.game` 均按日志实测；整改已提交，最终包从干净 `HEAD` 重建 |
| `R3-P2-01` | 源码闭环 | `NotoSansSC-OFL.txt` 复制进 `StreamingAssets/Duelverse/notices/`，构建后 `VerifyNotices()` 强制存在且非空 |
| `R3-P2-02` | 源码闭环 | 6 份通用演出模板与星辉剑龙专属蓄力模板均含音频（音频门禁 10 份模板）；图鉴“破坏”通过 `MonsterDissolveEffect` 演示溶解 |
| `R3-P2-03` | 源码闭环 | 新增零宽/裁切文字、存活 Toon 斑、VFX 像素/连续性、回放条棋盘遮挡、相机复位等门禁；BestFit 文本按最小字号校验；攻击检查隔离其他场景相机与根节点 |
| `R3-P2-04` | 闭环 | Wine 脚本在 `1280x800` 与 `1280x720` 均完成本地对局（`97`/`165` 次决策）；大厅、顶部 HUD、左下己方 LP 全可读，底部 8px 安全边距为 0 亮像素；历史 `.progress/.peak` 已停止跟踪；干净提交后复跑与实拍证据已入库（见第 4 节） |

### 2.1 收尾复验补强

在 14 项源码闭环后再次逐项复跑 PlayMode 门禁，并补掉两个遗漏：

- 回放条原先虽避开底部 HUD，但顶部位置仍覆盖 7 个棋盘格；现改为顶部 `820×86`
  紧凑栏，并按主相机投影 32 格卡位四角断言。4:3 最坏画布实测
  `REPLAY_BAR_GEOMETRY bar=162,442,316,33 covered=0`。
- `UiGeometryCheck.RequireTextVisible` 现对 `resizeTextForBestFit` 使用最小字号校验，
  不再把可缩放的顶部状态/手牌文本误判为溢出。
- 图鉴取景改为按包围球近侧计算距离，并新增 6 模型包围盒投影 `[8%,92%]` 断言；
  首轮实测抓到 `90000001` 底部 `viewport=-0.01` 裁切，修正后 6/6 通过。
- 战场新增表侧魔陷门禁：真实卡名（`星界契约法阵`）与共享卡面 `_BaseMap` 均非空。
- 必杀长度门禁按炮口到目标实际距离校验 `<=1.05x`；异步加载攻转守用例断言
  `PendingCard` 已更新为守备且护盾存在。
- 星辉剑龙专属 `charge_astral_dragon.json` 补入 `charge` 音频轨；音频门禁由
  9 份模板提升到 10 份，覆盖该专属蓄力演出。
- 复跑结果：Toon `intactBurn=0 burn=411 gone=0`；VFX 10/10 均 `>=804` 且光束
  `coverage=1.000`；图鉴、构筑器、HUD/战场、回放、音频全部 `EXIT=0` 且
  `warnings/errors=0`。
- 新增 `-remoteBannerCheck`：`REMOTE_BANNER_PLAYMODE_PASSED`；真实 Gateway 下
  `-remoteLifecycleCheck` 返回 `REMOTE_LIFECYCLE_CHECK_PASSED`。

## 3. 冒烟包实测

为避免 PlayMode 与正式 Player 行为不一致，本轮从干净 `HEAD`（`5e09e4a`）重建正式
macOS/Windows 发布包（`gitDirty=false`），在正式包上完成以下实测：

- macOS build：`Duelverse macos-arm64 player built`；正常启动
  `DUELVERSE_PLAYER_SMOKE_PASS … winner=1`，
  `DUELVERSE_SQLITE_WRITE_OK path=…/Duelverse/Duelverse/duelverse_user.db`（权限 `0644`）。
- macOS 包体：`lipo -archs=arm64`，`codesign --verify --deep --strict` 通过；
  Addressables 仅含 `StandaloneOSX` bundle，包内无测试垃圾。
- 只读 `.app` + `CFFIXED_USER_HOME` 隔离启动：`DUELVERSE_PLAYER_SMOKE_PASS … winner=1`；
  实际库路径为 `.../Library/Application Support/com.duelverse.game/duelverse_user.db`，
  权限 `0644`，SQLite 建表/写/删返回 `ISOLATED_SQLITE_WRITE_OK`，`codesign --verify --deep --strict` 通过。
- Windows build：`Duelverse windows-x64 player built`；Wine 双分辨率完整对局通过。
- Windows 包体：`Duelverse.exe`、`ocgcore.dll`、`sqlite3.dll`、`UnityPlayer.dll`
  均为 PE32+ x86-64；Addressables 仅含 `StandaloneWindows64` bundle，包内无测试垃圾。
- 双端 `notices/NotoSansSC-OFL.txt` SHA256 均为
  `6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2`，
  与源码文件一致。
- 双端 `build-manifest.json` 实测均记录 `gitDirty: false` 且
  `gitSha=5e09e4acce322910cca7e3239ee6367057719798`（构建时 HEAD）。

冒烟日志实拍：`r3-final-macos-smoke.log`（正常路径）、
`r3-final-macos-readonly-smoke.log`（只读隔离）。

> macOS 的普通 `Application.persistentDataPath` 使用 `Duelverse/Duelverse`；使用
> `CFFIXED_USER_HOME` 做 Foundation 级隔离时，Unity 实际切换到 `com.duelverse.game`。
> 验收必须以 smoke 日志打印的真实路径和权限为准，不能凭目录名猜测。

## 4. Wine 双分辨率实测

从干净 HEAD `5e09e4a` 重建的正式 Windows 包上执行：

```sh
tools/verify_windows_wine.sh client/UnityProject/Builds/release-windows-x64 180
```

结果（最终复验，`DUELVERSE_WINE_ATTEMPTS=8`；前 3 次为 Rosetta/Wine 已知瞬态
启动崩溃，之后连续跑通双分辨率并完成本地对局）：

```text
lobby 1280x800 colors=2420 bright_text_percent=2.11926
arena 1280x800 colors=6017 bright_text_percent=0.97168
arena own_lp_bright_percent=1.36667 crop=420x100+0+700
arena bottom_edge_bright_percent=0 crop=1280x8+0+792
lobby 1280x720 colors=2090 bright_text_percent=1.56963
arena 1280x720 colors=7228 bright_text_percent=0.750651
arena own_lp_bright_percent=0.890476 crop=420x100+0+620
arena bottom_edge_bright_percent=0 crop=1280x8+0+712
PASS Wine Windows Player: lobby+arena readable at 1280x800 and 1280x720, own LP visible, local OCGCore duel completed
```

本次复验完成两次本地 OCGCore 对局并正常结束。脚本以窗口模式启动
Player，Xvfb 画布高度额外预留 40px，截图裁掉顶部 29px Wine 标题栏，并保留底部
8px 安全边距断言；每次重试前清空 player 日志，避免旧的 `LOBBY/ARENA` 标记让监控
提前截到未就绪画面。完整日志与实拍证据（已入库）：

- [完整日志](audit-r3/r3-final-wine.log)
- [1280×800 大厅](audit-r3/r3-final-wine-lobby-1280x800.png)
- [1280×720 大厅](audit-r3/r3-final-wine-lobby-1280x720.png)
- [1280×800 战场](audit-r3/r3-final-wine-arena-1280x800.png)
- [1280×720 战场](audit-r3/r3-final-wine-arena-1280x720.png)

原生 Windows 10/11 真机仍不在本机条件内；最终发版清单需继续透明注明。

## 5. 最终放行前检查

1. 整改与证据已提交（`68535c8` → `2ea6e57` → `9ebf6bc` → `7cf61a9` → `5e09e4a`）。
2. 已从干净 `HEAD`（`5e09e4a`）重建 macOS arm64 与 Windows x64 包。
3. 两份 `build-manifest.json` 实测均含 `gitDirty: false` 且
   `gitSha == 5e09e4a`（构建时 HEAD）。
4. 双端包内 `notices/NotoSansSC-OFL.txt` SHA256 与源码一致。
5. 只读 `.app` + 独立 `HOME` 下 `duelverse_user.db` 为 `0644` 且写出
   `SQLITE_WRITE_OK`（`r3-final-macos-readonly-smoke.log`）。
6. 正式包上已复跑 Wine 双分辨率门禁（`r3-final-wine.log` 与 4 张实拍截图）。
7. 原生 Windows 10/11 真机不在本机条件内，发版清单继续透明注明。
