# AGENTS.md — Duelverse AI Coding 助手与开发者协作铁律

> **本文件的作用**：当你使用 Antigravity、Cursor、Claude Code、Codex 等 AI 编程工具在 Duelverse 仓库中写代码时，AI 必须无条件遵守以下边界、规范与工作流，防止"AI 乱改 Unity 大工程导致编译崩坏、协议错位或踩中版权与性能雷区"。

---

## 1. 核心架构红线（Absolute Rules）

### 1.1 严禁破坏程序集边界（Assembly Definition 依赖铁律）
Unity 工程必须按以下单向依赖层级组织，**禁止出现反向依赖或循环依赖**：

```text
Duelverse.Core            (纯 C#，严禁引用 UnityEngine / UnityEditor！)
  ↑
Duelverse.Protocol        (纯 C#，EDOPro v11.0 二进制解包与消息 DTO，严禁引用 UnityEngine！)
  ↑
Duelverse.EngineAdapter   (纯 C#，`IDuelEngineAdapter` 与 `libocgcore` P/Invoke 封装，严禁引用 UnityEngine！)
  ↑
Duelverse.Presentation    (可引用 UnityEngine、Timeline、Cinemachine、VFX、Addressables)
  ↑
Duelverse.UI & Duelverse.App (游戏界面、场景入口、依赖注入装配)
```

- **为什么**：只要 `Core` / `Protocol` / `EngineAdapter` 保持纯 C#，我们就可以在终端里用 `dotnet test` 在 **1 秒内** 跑完几百条规则与协议单元测试，而不必每次等 Unity 漫长的 Domain Reload。
- **AI 自检**：在编写 `Core`、`Protocol`、`EngineAdapter` 目录下任何 `.cs` 文件时，顶部出现 `using UnityEngine;` 即属违规（唯一的例外是跨平台 AOT 宏包裹下的 `[AOT.MonoPInvokeCallback]` 属性，可通过条件编译 `#if UNITY_5_3_OR_NEWER` 或独立 shim 处理）。

### 1.2 严禁修改权威规则状态于表现层
- **任何 HP 扣减、卡牌位置移动、攻防数值变更、胜负判定，只能来自 `IDuelEngineAdapter` 吐出的权威事件或查询结果**。
- `PresentationDirector`（演出调度器）与 UI 只读取状态快照并播放动画；**跳过演出（Skip）或倍速播放绝对不能改变最终决斗盘面状态**。

### 1.3 协议版本铁律：仅对接 `edo9300/ygopro-core` v11.0
- 严禁从 `YGOProUnity_V2`、`YGOPro1` 或基于 Fluorohydride 老内核的开源项目中直接复制二进制消息解包代码！
- **差异关键点**：
  - 消息流采用 `[uint32 size][uint8 msg_type][payload]` 分帧；
  - `loc_info` 固定 10 字节：`controler(u8) + location(u8) + sequence(u32) + position(u32)`；
  - `OCG_CardData.race` 为 `uint64`；`peffect->description` 为 `uint64`；大部分列表计数为 `uint32`；
  - 唯独 `MSG_SELECT_BATTLECMD` 中可攻击怪兽的 `sequence` 为 `uint8`，紧跟 `uint8 direct_attackable`。
- 若遇到未解析的 `msg_type`，**必须按 `size` 跳过并记录 Warning 日志，不得抛出未捕获异常崩溃**。

### 1.4 苹果芯片（macOS arm64）P/Invoke 安全铁律
- 原生动态库文件名为 `libocgcore.dylib`（P/Invoke 导入名写 `"ocgcore"`），`CallingConvention = CallingConvention.Cdecl`。
- 传给 C++ 的 C# 委托（`OCG_DataReader`、`OCG_ScriptReader`、`OCG_LogHandler`、`OCG_DataReaderDone`）**必须**：
  1. 使用 `static` 方法 + `[AOT.MonoPInvokeCallback(typeof(...))]`；
  2. 通过 `GCHandle.Alloc(this)` 传给 `payload` 找回实例，并在 `Dispose()` 中 `GCHandle.Free()`；
  3. 用独立字段持久引用托管 Delegate，防止被 GC 垃圾回收引发 `SIGSEGV` 闪退；
  4. 在 `cardReaderDone` 回调中释放 `cardReader` 阶段 `Marshal.AllocHGlobal` 分配的 `setcodes` 内存。
- `OCG_DuelOptions.seed[4]` 绝对不能全为 `0`（否则触发 `OCG_DUEL_CREATION_NULL_RNG_SEED`）。

---

## 2. 版权与开源合规红线

1. **严禁写入或搬运侵权资产**：禁止从 `MDPro3`、Master Duel 拆包资源或网络图站抓取 Konami 原画、3D 模型、BGM、语音放入本仓库。可以参考 `MDPro3` 的交互设计理念与 `YGOProUnity_V2` 的架构思路，但所有代码必须重新实现，所有内置资源必须为**原创或 CC0 / MIT 开源许可资产**。
2. **卡片数据分离**：`content/packs/astral_genesis/` 仅存放原创 24 卡数据与脚本；外部卡包必须通过用户本地导入目录（BYOC）加载，不随主仓库二进制分发第三方数据库。
3. **AGPL-3.0 边界意识**：修改 `engine/ocgcore/` 或在服务端通过网络提供基于 `edo9300/ygopro-core` 的对局服务时，必须保留版权头并在 `THIRD_PARTY_NOTICES.md` 中完整声明 AGPL-3.0-or-later 开源义务。

---

## 3. MacBook M1 Pro (16GB + 512GB) 硬件性能红线

AI 在生成脚本、Shader、粒子特效或资产处理代码时，必须守住以下预算：

| 类别 | 硬性上限 | 违规后果与要求 |
| :--- | :--- | :--- |
| **英雄级 (Tier 1) 怪兽三角面数** | **≤ 25,000 Tris** | Blender 自动化脚本必须执行 `Decimate` 检查并报错拦截 |
| **模板级 (Tier 2) 怪兽三角面数** | **≤ 12,000 Tris** | 同场最多出现 10 只怪兽，总面数须控制在 ~120K 以内 |
| **单只怪兽骨骼数量** | **≤ 70 根** | 避免移动端/Apple Silicon 蒙皮计算瓶颈 |
| **怪兽贴图分辨率** | **≤ 1024 × 1024**（仅 BaseColor / Normal / MaskMap） | 严禁导入 4K 未压缩 PNG/TGA 塞爆 16GB 统一内存 |
| **VFX Graph 单次爆发粒子数** | **≤ 2,500 粒子** | 严禁设置数万粒子的全屏半透明重叠导致 Metal GPU 降帧 |
| **本地 AI 脚本限制** | **严禁要求本地 CUDA / torch-cuda** | `asset-pipeline/` Python 代码在本地仅执行几何处理与云端 API 调用 |
| **文件体量控制** | **单个 `.cs` 文件建议 ≤ 400 行** | 便于 AI 精准局部编辑，禁止生成上千行"上帝类" |

---

## 4. 代码风格与目录归属约定

- **仓库根结构**：
  - `client/UnityProject/`：Unity 6 LTS 客户端工程
  - `engine/ocgcore/`：`edo9300/ygopro-core` 子模块或源码（不直接手改上游源码，除非打独立 patch）
  - `engine/Duelverse.Core/`、`engine/Duelverse.Protocol/`、`engine/Duelverse.EngineAdapter/`：纯 C# 共享库与 NUnit 测试（既供 Unity 引用，也供 `dotnet test` 和 Phase 5 服务端共用）
  - `content/packs/astral_genesis/`：内置 24 卡 SQLite、Lua 脚本、演出 JSON
  - `asset-pipeline/`：Python + Blender CLI 资产清洗与校验流水线
  - `server/`：Phase 5 Go Gateway + C++ Duel Worker
  - `tools/`：一键编译、导表、环境检查脚本
- **JSON 与配置文件**：全部使用 **UTF-8 无 BOM**、2 空格缩进、明确字段版本 `"schemaVersion": 1`。
- **SQLite 数据库兼容性**：向兼容表 `texts` 插入数据时，`str1` 到 `str16` 必须填充空字符串 `""`，**严禁插入 `NULL`**。

---

## 5. AI Coding 标准工作流（每次修改必须遵守）

1. **先认领 Todo 编号**：每次开始开发前，先对照 [docs/07-implementation-todolist.md](docs/07-implementation-todolist.md) 明确本次只完成哪个任务（例如 `T-1.2`），一次只改 1~2 个聚焦模块，不要跨阶段乱建无用代码。
2. **先读接口再动手**：先阅读 `docs/03-macro-architecture.md` 和相关已有接口文件，确认不引入跨层依赖。
3. **修改后必跑验证**：
   - 修改纯 C# 逻辑（`Core` / `Protocol` / `EngineAdapter`）→ 必须运行 `dotnet test` 且全部通过；
   - 修改 `asset-pipeline/` → 必须用测试模型跑一次 Blender CLI 校验并检查 `validation_report.json`；
   - 修改 Unity 场景/预制体/Shader → 启动 PlayMode 确认无红字报错，检查 Console 零 Error、零 Warning 泄露。
4. **更新状态与总结**：完成验收标准后，在 `docs/07-implementation-todolist.md` 对应条目勾选 `[x]`，再推进下一条任务。
