# T-4.4：BYOC 用户卡包与优先级合并

`CardPackLoader.ScanRoots` 会同时扫描内置 `content/packs/` 与用户 `content/user_packs/`，按 `priority` 从低到高形成稳定顺序，并拒绝重复 `packId`。运行目录加载使用同一顺序合并：

- 卡牌数据库按卡号覆盖，高优先级卡包优先。
- 原生卡牌数据与 Lua 脚本通过 `CompositeCardRepository` 反向查询，高优先级优先。
- 卡牌演出绑定与演出模板通过 `PresentationResolver.LoadDirectories` 覆盖；同 ID 模板会同时替换旧属性回退索引。
- 所有卡包内有效 YDK 会合并进大厅卡组列表。

验收夹具包含第 25 张原创普通怪兽 `90000025`（“BYOC 第 25 张测试卡”），优先级 200；它还把 `90000001` 的召唤演出覆盖为 `summon_byoc`。

Unity 6000.3.30f1 / Metal PlayMode 将用户包临时放入 `content/user_packs/` 并重载目录，验证合并卡池为 25 张、用户演出覆盖生效、构筑器可搜索并保存含三张测试卡的新卡组。该卡组随后在大厅选中并通过组合原生仓库启动真实对局，权威快照中出现 `90000025`。检查结束后删除临时用户包、测试卡组和 YDK，并确认运行时恢复为 1 个内置卡包。成功标记：

```text
BYOC_PLAYMODE_PASSED priority card/presentation merge, builder search, save and native duel
DUEL_ARENA_PLAYMODE_CHECK PASS warnings/errors=0
```

纯 C# 优先级合并测试通过，全套 `dotnet test engine/Duelverse.sln --no-restore` 为 131/131。

复验命令：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath client/UnityProject \
  -duelArenaCheck -byocCheck \
  -executeMethod DuelArenaPlayModeCheck.BeginByoc \
  -logFile /tmp/duelverse-t44-byoc3.log
```
