# T-3.8：攻击演出分支状态机

`AttackPresentationController` 将攻击演出限制为 `Idle → ChargeHoldLoop → CommittingImpact → Completed` 或 `ChargeHoldLoop → AbortedDissipate`。攻击宣言先播放蓄力模板，时间轴结束后保持蓄力姿态并以 Animator 速度做呼吸循环；只有在收到伤害步骤开始的权威事件后才提交命中。收到攻击无效事件时立即停止蓄力、触发 Destroy、播放暗属性消散火花，并拒绝之后的误命中提交。状态机只控制演出，不写入 `AuthoritativeDuelState`。

`DuelPresentationBridge` 在引擎回调外排队语义事件，攻击事件不再等待其他演出结束才处理。被无效时保留视觉对象直到消散演出完成，再与已经更新的权威快照对齐。配置中的 `90000021` 作为 `AttackNegated` 的致因卡 ID 传给状态机。

Unity 6000.3.30f1 / Metal PlayMode 验证：蓄力后等待超过原 0.8 秒模板仍处于 `ChargeHoldLoop`；`90000021` 输入后进入 `AbortedDissipate`、胸部挂点出现 `NegationSparks_Dark`，之后提交命中被拒绝；第二次攻击确认命中后进入 `CommittingImpact`、嘴部出现光束，最终进入 `Completed`。测试无 Console Error/Warning，时间缩放恢复 1，真实竞技场桥接测试也通过。命令行复验：`-attackPresentationCheck` 与 `-presentationBridgeCheck`。
