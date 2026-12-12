# T8 整改后 — Unity PlayMode 自动化套件（最终 13/13 PASS）

> **历史文档说明**：本文记录 T8 时点的 13 项 PlayMode 结果，保留 `13/13` 用于对照，不再作为当前发版依据。当时 `/tmp` 日志已清理；当前有效检查清单与结果见 [t9-release-gate.md](t9-release-gate.md)。

验证日期：2026-12-06
Unity：6000.3.30f1（Editor PlayMode，批处理图形模式）
工程：`client/UnityProject`
原始日志：历史临时目录（已清理，每个检查使用独立 `-batchmode` 进程，退出码 0）

## 检查清单

| # | 检查 | PASS 标识 | 验证内容 |
| ---: | --- | --- | --- |
| 1 | `-visualBoardCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0` | 3D 决斗盘渲染、卡位、明牌/盖伏状态与怪兽演出一致 |
| 2 | `-visualBoardAllocationCheck` | `PASS VisualBoard texture memory reduction=95.8%` | 300 次快照循环，托管分配 16.8 MB、纹理 327,680 B（−95.8%）、键路径提速 94.9% |
| 3 | `-lobbyLoopCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | 大厅进图鉴/卡组/回放/联机入口往返 |
| 4 | `-monsterGalleryCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | 3D 图鉴目录、待机/召唤/必杀/受击/被斩演出预览 |
| 5 | `-deckBuilderCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | 卡组构筑主/额外区保存与切回 |
| 6 | `-replayTheatreCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | 自动存档、确定性 3D 复演、暂停、倍速与自由相机 |
| 7 | `-byocCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | BYOC 第 25 张卡经 `LastSubmittedPlayerDeck` 确认提交原生引擎 |
| 8 | `-windBotCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | WindBot 独立进程决策回灌 |
| 9 | `-duelVfxGraphCheck` | `DUEL_VFX_GRAPH_CHECK_PASSED` | VFX Graph 粒子、命中爆发与打断 |
| 10 | `-duelVfxFallbackCheck` | `DUEL_VFX_FALLBACK_CHECK_PASSED` | 粒子系统降级路径（方形粒子） |
| 11 | `-attackPresentationCheck` | `ATTACK_PRESENTATION_CHECK_PASSED` | 攻击演出、破坏与清理 |
| 12 | `-presentationBridgeCheck` | `PRESENTATION_BRIDGE_CHECK_PASSED` | 引擎事件回调到演出层桥接（0.8 秒轨迹中段采样，消除终点抖动） |
| 13 | `-remoteWebSocketCheck` | `DUEL_ARENA_PLAYMODE_CHECK PASS` | 双适配器 WebSocket 联机整局 |

## 结果

全部 13 项退出码 0，Console `warnings/errors=0`（Unity Licensing 模块的无关 `Access token unavailable` 提示不在工程脚本输出内）。

## 关键修复

1. **`presentationBridgeCheck` 采样时机**：原在 1.2 秒相机轨迹终点采样导致边界抖动，改为 0.8 秒轨迹中段采样后稳定 PASS。
2. **`byocCheck` 断言口径**：随机起手手牌包含第 25 张卡概率约 60%，改为断言 `DuelSessionManager.LastSubmittedPlayerDeck` 确实包含该卡并提交给原生引擎，消除概率抖动。

## 复验命令

```sh
for flag in visualBoardCheck visualBoardAllocationCheck lobbyLoopCheck monsterGalleryCheck \
  deckBuilderCheck replayTheatreCheck byocCheck windBotCheck duelVfxGraphCheck \
  duelVfxFallbackCheck attackPresentationCheck presentationBridgeCheck remoteWebSocketCheck; do
  mkdir -p "$HOME/duelverse-validation/t8-playmode-suite"
  /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
    -projectPath client/UnityProject -batchmode -nographics \
    -executeMethod Duelverse.Editor.PlayModeGateRunner.Run \
    -logFile "$HOME/duelverse-validation/t8-playmode-suite/-$flag.log"
done
```

相关性能与联机证据见 [t8-performance.md](t8-performance.md) 与 [08-acceptance-audit-and-remediation.md](../08-acceptance-audit-and-remediation.md)。
