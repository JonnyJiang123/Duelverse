# T-3.7：演出总控与五类轨道

`PresentationDirector` 按模板时间轴调度 `camera`、`animation`、`vfx`、`audio`、`hitstop` 五类执行器。镜头轨道临时创建 Cinemachine Camera，并将焦点绑定到 `Socket_*`；动画轨道驱动共用 Animator Controller；VFX 优先用 T-3.5 的 GPU 图并在 `Socket_Mouth` 等挂点生成；音频轨道使用可清理的原生程序化起步音；顿帧轨道把时间缩放临时设为 0 并制造轻微屏幕震动。所有轨道均返回清理租约，重新播放、禁用或销毁总控时统一释放。

验证通过 Unity 6000.3.30f1 / Metal PlayMode：真实 `90000001.prefab` 召唤时摄像机确实切换；攻击时切到 `Socket_Mouth`、触发 `ReleaseAttack`，在挂点生成 EnergyBeam；ImpactBurst、音效、0.08 秒顿帧均触发且结束后时间缩放恢复为 1。事件通过真实竞技场 `VisualBoardState` 与 `DuelPresentationBridge` 的引擎回调路径进入总控，并且测试期间无 Console Error/Warning。命令行复验使用 `-presentationBridgeCheck`，成功后日志包含 `PRESENTATION_BRIDGE_CHECK_PASSED`。
