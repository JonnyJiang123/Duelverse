# T8 整改后 — 最终发版验收（Release Gate）

> **历史文档说明**：本文记录 T8 时点的验收结果，保留当时的 `135/135`、`13/13` 与性能数字用于对照，不再作为当前发版依据。文中曾使用的临时 Clone、`/tmp` 目录与 `release-windows-x64-r2` 均已清理，不构成任何现行 Gate 依赖。当前有效发版验收见 [t9-release-gate.md](t9-release-gate.md)。

验证日期：2026-12-06
基线提交：`b14afff`（Clean Clone 验证）→ `22bdba7`（T-5.5 发版文档）→ `8bf1a2b`（T8 整改）
Clean Clone：历史临时目录（已清理，不构成当前 Gate 依赖；递归克隆时三个子模块提交一致）

## 1. 环境与回归

| 项 | 结果 |
| --- | --- |
| `tools/check_env_macos.sh` | 全绿 |
| 原生内核（macOS arm64 / Windows x86-64 PE） | 构建成功，`ocgcore.dll` / `sqlite3.dll` 为 PE32+ x64 |
| WindBot / Duel Worker（双平台） | 构建成功 |
| `dotnet test engine/Duelverse.sln` | 135/135 通过 |
| `go vet ./...` | 通过 |
| `go test -race -count=1 ./...` | 通过 |
| Unity PlayMode 套件 | 13/13 PASS，见 [t8-playmode-suite.md](t8-playmode-suite.md) |

## 2. macOS 正式包

最终包（历史记录）：`client/UnityProject/Builds/release-macos-arm64/Duelverse.app`

| 检查 | 结果 |
| --- | --- |
| 架构 | `lipo -archs` = `arm64` |
| 签名 | `codesign --verify --deep --strict` 通过 |
| 原生内核 | `Contents/PlugIns/libocgcore.dylib` 存在 |
| Notice | 56 个文件，含 `Duelverse-LICENSE-AGPL-3.0-or-later.txt`、`ocgcore-LICENSE.txt`（AGPL-3.0-or-later）与各第三方许可证 |
| 默认启动 | 实测进入大厅（DUELVERSE / 当前卡组 / 快速开战），实拍 [rchk-final-lobby.png](audit/rchk-final-lobby.png) |
| 日志 | `$HOME/Library/Logs/Duelverse/Duelverse/Player.log` 无 Error / Exception / SIGSEGV |
| 退出 | 无残留进程 |
| `git status` | 干净（构建不污染工作区） |

## 3. Windows x64 包

最终包（历史记录）：`client/UnityProject/Builds/release-windows-x64/`（当前代码重建，含 `PlayerRemoteSmokeRunner`；当时临时 `release-windows-x64-r2` 目录已清理）

| 检查 | 结果 |
| --- | --- |
| `Duelverse.exe` / `UnityPlayer.dll` | 存在，PE32+ x64 |
| `ocgcore.dll` / `sqlite3.dll` | 存在，仅依赖 `KERNEL32.dll` + UCRT |
| WindBot worker | 随包（`Duelverse_Data/StreamingAssets/Duelverse/tools/windbot/Duelverse.WindBotWorker.exe`） |
| Notice | 56 个文件 |
| **Wine 9.0 兼容层实跑** | **通过**：D3D11 渲染、MonoManager 程序集加载、PhysX 初始化、主循环 35–65 秒稳定、大厅 3D 模型与 UI 渲染、日志零异常 |
| 复现脚本 | `tools/verify_windows_wine.sh`（Ubuntu 24.04 amd64 + Wine 9.0 + Xvfb + Mesa 软件渲染） |
| 实拍 | [windows-wine-lobby.png](audit/windows-wine-lobby.png) |
| 日志 | [windows-wine-player.log](audit/windows-wine-player.log) |

> **口径**：以上为 **Linux amd64 容器 + Wine 9.0 兼容层**实跑，验证了 PE 加载、Unity 引擎初始化、D3D11 渲染管线、Mono 程序集、PhysX 与主循环稳定。Wine 的 WinHTTP WebSocket 栈无法连接宿主 Gateway，联机对局由 macOS 双进程（R-CHK-06）与 13 项 PlayMode 覆盖。**原生 Windows 10/11 真机运行仍未执行**（本机无 Windows 真机/虚拟机）。

## 4. 修复说明

### 4.1 Unity 资产规范化（`b14afff`）

Clean Clone 后 Unity 6 会把 7 个已跟踪资产规范成 Unity 自身格式，导致工作区变脏。已将规范化结果纳入仓库并新增 `.gitattributes`：

- `*.asset` / `*.meta` / `*.prefab` / `*.unity`：`-whitespace`
- 其他文件：正常检查 whitespace，通用文字文件 LF

### 4.2 T8 性能与资源整改（`8bf1a2b`）

详见 [t8-performance.md](t8-performance.md) 与 [t8-remediation-matrix.md](t8-remediation-matrix.md)。要点：

- 卡面纹理 7,864,320 B → 81,920 B（−98.96%）
- 热路径键/遍历 −95.1%
- 平均 FPS 213.55 → 322.30（**+50.9%**），1% Low 129.84，Batches 116，十局内存增长 1.34 MiB
- 关闭 SSAO / Depth / Opaque 全屏拷贝后 GPU 帧时间 3.23 → 2.35 ms

### 4.3 R-CHK-06 真双进程强杀重连

两份独立 Development `.app` 进程经 Gateway 联机：

- A：`seat=1 winner=1 decisions=51 resumed=false passed=true`
- B：30 次决策后被 `kill -9`，重启输出 `resume-room=room-edccaf8770489e21 last-sequence=225`
- B 续局：`seat=0 resumed=1 decisions=6 winner=1 passed=true`

证据：`audit/rchk06-a-result.json`、`audit/rchk06-b-result.json`。历史原始进程日志与进度文件已清理；当前 T9 `kill -9` 证据见 [t9-release-gate.md](t9-release-gate.md#44-真双进程联机与-kill--9-重连)。

## 5. 开源合规

- `LICENSE`：AGPL-3.0-or-later
- `THIRD_PARTY_NOTICES.md`：完整声明 ocgcore / Go / Unity 包 / NUnit 等第三方义务
- 扫描确认无 Konami、Master Duel、MDPro3 资产混入；`content/packs/astral_genesis/` 仅原创 24 卡
- `.gitignore` 排除 `Library/`、`Temp/`、`Obj/`、`Builds/`、`content/user_packs/`、原生库与 worker 发布目录
- Git 跟踪中无 `Builds/`、`Library/`、原生 DLL/Dylib、worker publish

## 6. 结论

macOS 正式包、自动化门禁与 R-CHK-06 全部通过；Windows x64 当前包已经 Wine 9.0 兼容层实跑（D3D11/Mono/PhysX、大厅渲染、稳定主循环、零异常），原生 Windows 真机复跑仍待有 Windows 环境时补齐。
