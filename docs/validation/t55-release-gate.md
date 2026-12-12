# T-5.5 发版 Gate 验证

> **历史文档说明**：本文记录 T-5.5 时点的 Clean Clone 与双端构建结果，保留 `133/133` 等历史数字用于对照；当时临时 Clone 目录与 `/tmp` 路径已清理，不构成当前 Gate 依赖。当前有效发版验收见 [t9-release-gate.md](t9-release-gate.md)。

验证日期：2026-12-06（Asia/Shanghai）

## 基线

- Duelverse 根提交：`b14afff`（`Preserve Unity canonical asset formatting`）
- `engine/ocgcore`：`e7f3e9b461c09c1aca63a291883bb33ac21d6f58`（`v11.0-106-ge7f3e9b`）
- `engine/ocgcore/lua/src`：`6e22fedb74cf0c9b6656e9fce8b7331db847c605`
- `engine/windbot-ignite`：`3539531b381316d1e045040c899bfa295a77a9f2`
- Clean Clone：历史临时目录（已清理，不构成当前 Gate 依赖）
- 克隆完成后根仓库为 `master...origin/master`，没有本地修改；三个递归子模块均处于上述固定提交。

本次从 Clean Clone 的完整流程运行验证，没有复用源工作区的 `Library/`、`Builds/`
或已发布 worker 目录。

## 环境与构建

`tools/check_env_macos.sh` 全绿通过：macOS Apple Silicon arm64、Apple Command
Line Tools、Apple clang++、make、Homebrew、Premake5、MinGW-w64、Git、Git LFS、
SQLite、Python 3.12、.NET 8 SDK、Go 与 Unity CLI 均可用，磁盘剩余 263.8 GiB。

原生组件在最终 Clone 中重新构建并核验：

- macOS `engine/ocgcore/bin/release/libocgcore.dylib`：arm64，`codesign
  --verify --strict` 通过。
- macOS Duel Worker 与 WindBot Worker：arm64 自包含可执行文件。
- Windows x64 `ocgcore.dll` 与 `sqlite3.dll`：PE32+ x86-64。
- Windows x64 Duel Worker 与 WindBot Worker：PE32+ x86-64。

纯 C# 与 Gateway 验证：

- `dotnet test engine/Duelverse.sln --no-restore --verbosity minimal`：133/133
  通过，0 失败。
- `go test -race ./...`：Gateway 与 Protocol 包通过。
- `go vet ./...`：通过。

## macOS Player

构建命令：

```sh
~/.unity/bin/unity build client/UnityProject \
  --target StandaloneOSX \
  --execute-method DuelversePlayerBuilder.Build \
  --output "$PWD/client/UnityProject/Builds/release-macos-arm64/Duelverse.app" \
  --no-provenance \
  --timeout 1800
```

首次导入 4,935 个资产，完整 Player 构建耗时 190,311 ms，结果为
`Build Finished, Result: Success.`。产物位于：

`client/UnityProject/Builds/release-macos-arm64/Duelverse.app`

核验结果：

- App 大小约 209 MiB；主程序与 `Contents/PlugIns/libocgcore.dylib` 均为 arm64。
- 主程序、嵌套 dylib 与 `lib_burst_generated.bundle` 通过
  `codesign --verify --deep --strict`。
- 包内包含 56 个 notice 文件。根 `LICENSE`、
  `THIRD_PARTY_NOTICES.md`、AGPL-3.0 全文、ocgcore 与 WindBot 许可证均存在；
  根许可证和第三方声明与包内副本逐字节一致。
- 从最终 Clone 的产物直接启动成功。12 秒后进程仍在前台运行，Metal 设备为
  `Apple M1 Pro (high power)`；`Player.log` 包含正常引擎初始化，
  没有 Error、Exception、SIGSEGV、crash 或 fatal 记录；退出后无残留进程。

- 构建日志：`docs/validation/t55-macos-final-build.log`
- 大厅证据：`docs/validation/t55-macos-final-lobby.png`

## Windows x64 Player

构建命令：

```sh
DUELVERSE_PLAYER_TARGET=windows-x64 \
DUELVERSE_PLAYER_OUTPUT="$PWD/client/UnityProject/Builds/release-windows-x64/Duelverse.exe" \
~/.unity/bin/unity build client/UnityProject \
  --target StandaloneWindows64 \
  --execute-method DuelversePlayerBuilder.Build \
  --output "$PWD/client/UnityProject/Builds/release-windows-x64/Duelverse.exe" \
  --no-provenance \
  --timeout 1800
```

完整 Player 构建耗时 174,256 ms，结果为
`Build Finished, Result: Success.`。产物目录约 188 MiB，确认包含：

- `Duelverse.exe`
- `UnityPlayer.dll`
- `ocgcore.dll`
- `sqlite3.dll`
- `Duelverse_Data/StreamingAssets/Duelverse/tools/windbot/Duelverse.WindBotWorker.exe`
- WindBot 所需 `sqlite3.dll`
- 56 个 notice 文件，根许可证与第三方声明和包内副本逐字节一致

所有上述可执行文件与 DLL 均为 PE32+ x86-64。当前 Apple Silicon macOS 未安装
Wine，因此本轮只完成 Windows x64 构建、包结构与依赖验证，没有声称完成
Windows 实机运行。

构建日志：`docs/validation/t55-windows-final-build.log`

## 开源与仓库合规

- 根 `LICENSE` 明确声明 AGPL-3.0-or-later，并包含完整 AGPL-3.0 条款。
- `THIRD_PARTY_NOTICES.md` 覆盖 Unity、Unity 包、.NET 8、SQLite、
  gorilla/websocket、edo9300/ygopro-core、Lua、Project Ignis 脚本、
  WindBot-Ignite 与 Quaternius CC0 模型。
- 包内声明归档共 56 个文件，覆盖本项目与打包运行时的许可证和第三方声明。
- Git 跟踪的模型和图片限于已声明的 Quaternius CC0 资产、原创 VFX/场景所需资源
  与验收截图；没有发现 Konami 卡图、Master Duel 拆包资源或闭源商用音效/贴图。
  源码扫描命中的 `Konami`、`Master Duel`、`MDPro3` 与 `YGOProUnity` 字符串仅存在于
  风险说明、版权边界和研究文档中。
- 跟踪文件中最大单文件为 2.700 MiB；Git 中没有 `Library/`、`Temp/`、`Obj/`、
  `Builds/`、原生 DLL/Dylib、可执行文件或 worker publish 目录。
- `.gitignore` 已排除 Unity 生成目录、构建产物、用户卡包、原生插件、worker
  发布目录及临时模型/日志；`.gitattributes` 将 Unity 自身的 YAML 序列化格式设为
  权威，避免 Clean Clone 首次构建把未修改资产误报为 whitespace 差异。
- macOS 与 Windows 两次 Player 构建完成后，最终 Clean Clone 的
  `git status --short --branch` 仍只有 `## master...origin/master`；
  `git diff --check` 通过。

## 结论

T-5.5 的全部可执行验收项通过。07 清单的 T-0.1 至 T-5.5 已全部完成；第六章
P0-G1 至 P5-G4 与 6.4 合规清单均有对应任务记录或本次最终 Clean Clone 证据。
Windows x64 的最终运行限制已如实记录为本机缺少 Wine，不影响其构建验证范围。
