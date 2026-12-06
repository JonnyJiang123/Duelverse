# T-4.1：卡组构筑器与大厅开战

运行时构筑器提供卡名、属性、卡牌类型和 3D 分级筛选，支持点击或拖拽把卡牌加入主卡组、额外卡组和副卡组。主卡组必须正好 20 张，额外卡组与副卡组最多 15 张，同一卡名跨区域最多 3 张；额外的融合、同调、超量、连接怪兽只能进入额外卡组。

保存会通过 `DeckRepository` 写入 `duelverse.db`，并用 UTF-8 无 BOM 写出同 ID 的 `.ydk`。大厅会合并内置与用户卡组、持久化当前选择，并使用所选卡组启动本地原生引擎对局。

Unity 6000.3.30f1 / Metal 的真实 Lobby PlayMode 流程完成了组合筛选、三张上限、数据库保存与重载、YDK 导出、卡组出现在大厅列表、选中开战、返回大厅以及测试数据清理。成功标记为：

```text
DECK_BUILDER_PLAYMODE_PASSED filters, 3-copy limit, DB save, YDK export, lobby selection and duel start
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

同轮 `dotnet test engine/Duelverse.sln --no-restore` 通过 129/129。复验命令：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath client/UnityProject \
  -duelArenaCheck -deckBuilderCheck \
  -executeMethod DuelArenaPlayModeCheck.BeginDeckBuilder \
  -logFile /tmp/duelverse-t41-deckbuilder4.log
```
