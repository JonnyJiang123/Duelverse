# T-4.2：3D 怪兽图鉴与演出实验室

大厅新增“3D 怪兽图鉴”入口。实验室使用独立的 RenderTexture 场景，不进入决斗，也不会创建或修改 `AuthoritativeDuelState`。目录通过发布安全资源清单引用现有六只模型：`90000001`、`90000002`、`90000003`、`90000004`、`90000005`、`90000009`。

观察台支持鼠标拖拽环绕、滚轮缩放，并可分别触发待机、召唤、必杀、受击和破坏动作。召唤与必杀使用与正式决斗相同的 `PresentationResolver`、`PresentationDirector`、Animator 和 VFX 轨道；Socket 开关会在模型挂点与演出目标之间绘制辅助线。另有“连播全部必杀”按目录顺序预览六只怪兽。

Unity 6000.3.30f1 / Metal PlayMode 验证了六份模型与 Animator 全部可见、摄像机环绕和缩放生效、五类动作入口可用、Socket 辅助线创建并清理，以及六只怪兽的必杀连播全部完成。关闭实验室后观察台对象和渲染资源退出场景，时间缩放恢复为 1。成功标记为：

```text
MONSTER_GALLERY_PLAYMODE_PASSED six models, orbit/zoom, five actions, sockets and all ultimates
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

复验命令：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath client/UnityProject \
  -duelArenaCheck -monsterGalleryCheck \
  -executeMethod DuelArenaPlayModeCheck.BeginMonsterGallery \
  -logFile /tmp/duelverse-t42-gallery4.log
```
