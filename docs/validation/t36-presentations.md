# T-3.6：语义事件和演出配置

`SemanticEventAggregator` 接收规则层已解码事件和查看者可见的 `AuthoritativeDuelState` 快照，维护仅供定位演出的卡牌索引；召唤成功、攻击宣言、连锁、攻击无效、伤害步骤开始、怪兽破坏及伤害分别转换为语义事件，不修改权威状态。攻击宣言与命中分开，攻击被无效后不会再为该次攻击生成命中信号。召唤先记录声明，收到对应的成功消息后才派发。

`PresentationResolver.LoadDirectory` 从 UTF-8 JSON 读取版本 1 的 `card` 和 `template`。相同事件优先使用卡牌绑定，否则按属性（光 16、暗 32）查模板；未知映射返回 null。加载时拒绝重复 ID、重复映射、损坏的时间范围及不存在或事件类型不匹配的模板。增加卡牌演出只需增加卡牌绑定与模板 JSON；轨道字段供后续调度器使用。

Unity PlayMode 命令行参数 `-presentationResolverCheck` 检查实际卡包配置、召唤成功、分批攻击和连锁无效、卡牌专属及属性回退、独立新增绑定、无效引用拒绝以及权威快照不变；无 Console Error/Warning。运行日志标记 `PRESENTATION_RESOLVER_CHECK_PASSED`。
