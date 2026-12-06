# T-4.5：WindBot-Ignite 本地回环 AI

## 固定版本与构建

- 上游：`ProjectIgnis/WindBot-Ignite`
- 固定提交：`3539531b381316d1e045040c899bfa295a77a9f2`
- 子模块：`engine/windbot-ignite/`
- 工作进程：`engine/Duelverse.WindBotWorker/`
- Mac 运行时：14 核 M1 Pro 上使用 .NET SDK 8.0.428，目标 `osx-arm64`。

构建命令：

```sh
./tools/build_windbot_macos.sh
```

该脚本初始化固定版本的子模块，将 WindBot 的高层决策源码编入
`Duelverse.WindBotWorker`，并发布为自包含的单文件 arm64 进程：
`tools/windbot/publish/Duelverse.WindBotWorker`。发布目录由 `.gitignore`
忽略；Clean Clone 只保留可复现的构建脚本和源码。

## 接口边界

`WindBotAdapter` 实现现有 `IDuelBot`。每个本地对局启动一个持久子进程，通过
stdin/stdout 传递脱敏后的 `AuthoritativeDuelState` 和提示 DTO，再返回
`DuelResponseDto`。它不接触 `IntPtr`，也不把宿主进程的未脱敏状态发送给
AI。宿主退出、结算或返回大厅时关闭 stdin，并等待进程自行退出。

worker 将玩家 1 的权威状态映射为 WindBot 的本地玩家 0 视角。召唤、战斗、
连锁、选卡、祭品、位置、格位和合计选择都经过固定版本的
`ExecutorBase/Game/GameAI.cs` 决策路径。攻击、格位和召唤索引再转换回
OCGCore v11 响应。

## 自动验证

纯 C# 集成测试实际启动 DLL 工作进程，构造 1800 ATK 对 1200 ATK 的有利战斗；
WindBot 返回 `ATTACK`，且释放后进程不再运行：

```sh
dotnet test engine/Duelverse.Tests/Duelverse.Tests.csproj \
  --filter FullyQualifiedName~WindBotAdapterTests
```

Unity 大厅级 PlayMode 验证使用：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath "$PWD/client/UnityProject" \
  -duelArenaCheck -windBotCheck \
  -logFile /tmp/duelverse-t45-play.log
```

本次结果：

```text
T45_WINBOT_START
T45_WINBOT_PASS decisions=39
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

测试通过大厅按钮将【入门 AI】切换为【进阶 WindBot AI】，启动真实原生对局，
完成 39 个玩家侧决策直至权威结算，再返回大厅并确认适配器已释放。检查结束后
没有残留 `Duelverse.WindBotWorker` 进程。

## 运行要求

用户可见的大厅新增“AI 对手”切换按钮，选择会写入
`Duelverse.AiDifficulty` PlayerPrefs。macOS 应用构建器会把发布后的 worker、
AGPL 许可证与第三方声明复制进 `StreamingAssets/Duelverse/`。开发环境若 worker
尚未构建，游戏会明确提示先执行 `tools/build_windbot_macos.sh`，不会静默降级。
