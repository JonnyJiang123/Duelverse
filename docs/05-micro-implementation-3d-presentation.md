# 第五章：微观实现（下）— URP Mobile 3D 决斗场、轻量演出引擎、资产管线与进程内 AI

> **写给小白的话**：  
> PC 版本在苹果芯片上轻松跑出 301 FPS，但手机端是受电池散热、统一内存带宽与 **RAM ≤ 512 MB / CPU ≤ 20% / Disk ≤ 1 GB** 严格约束的环境！这一章告诉你：如何在 **100% 保留电影级运镜、攻宣打断、三级 3D 怪兽与高智商 WindBot AI** 的前提下，把渲染、粒子、字体、音频、物理步进和 AI 彻底调教成"手游极低资源占用形态"。

---

## 5.1 Unity 6 LTS + URP Mobile (`Vulkan / OpenGLES3`) 3D 决斗场规范

### 5.1.1 决斗盘 3D 世界坐标规范 (`BoardLayoutConfig`, 100% 复用)

以桌面中心 `(0, 0, 0)` 为原点，每张格位标准投影尺寸为 `1.8 × 2.6` 单位（实际防遮挡微缩标格 `1.7 × 1.8`），并支持对 `16:9` ~ `21:9` 手机横屏根据 `Camera.aspect` 自动修正相机 FOV 与推拉距离，保证边角墓地/除外不切出屏幕：

| 区域名称 (`Loc + Seq`) | Team 0（己方，面向 +Z）坐标 `(X, Y, Z)` | Team 1（敌方，面向 -Z）坐标 `(X, Y, Z)` | 移动端表现说明 |
| :--- | :--- | :--- | :--- |
| **主怪兽区 `MZONE [0..4]`** | `(-4.3, 0, -2.0)` ~ `(+4.3, 0, -2.0)`（步长 `+2.15`） | `(+4.3, 0, +2.0)` ~ `(-4.3, 0, +2.0)`（镜像对称） | 攻击表示朝向对手；守备横置 `90°` + 轻量淡蓝护盾环 |
| **魔陷区 `SZONE [0..4]`** | `(-4.3, 0, -4.9)` ~ `(+4.3, 0, -4.9)`（步长 `+2.15`） | `(+4.3, 0, +4.9)` ~ `(-4.3, 0, +4.9)`（镜像对称） | 立体悬空全息牌框，盖卡贴地（碰撞体保持未旋转防侧挡） |
| **额外怪兽区 `EMZ [5, 6]`** | 左 `(-2.15, 0, 0)`，右 `(+2.15, 0, 0)` | 双方共用中心两格 | 王牌怪兽底座光圈 |
| **场地魔法区 `FZONE`** | `(-6.8, 0, -2.0)` | `(+6.8, 0, +2.0)` | 场地与除外区拉大间隔防重叠（已验证安全间距） |
| **主卡组 / 额外卡组** | 主卡组 `(+6.8, 0, -4.9)`；额外 `(-6.8, 0, -4.9)` | 主卡组 `(-6.8, 0, +4.9)`；额外 `(+6.8, 0, +4.9)` | 随剩余张数动态变化堆叠高度 |
| **墓地 / 除外区** | 墓地 `(+6.8, 0, -2.0)`；除外 `(+6.8, 0.05, +0.2)` | 墓地 `(-6.8, 0, +2.0)`；除外 `(-6.8, 0.05, -0.2)` | 点击呼出大图滑动浏览弹窗（无桌面悬停负担） |

### 5.1.2 移动端 URP (`Mobile_RPAsset` / `Mobile_Renderer`) 与功耗极限调优表

下表对比并替换 PC 高刷配置，是守住 **Total PSS ≤ 512 MB** 与 **CPU ≤ 20%** 的核心配置：

| 配置项 | **Android 移动端强制配置值** | 对照旧 PC 配置变化与省电/省内存原因 |
| :--- | :--- | :--- |
| **Graphics API** | **Vulkan 优先，自动回退 OpenGL ES 3.2** | 现代 Android `arm64-v8a` 驱动下 Vulkan CPU Draw Call 调度开销比 GLES 低 30%–45% |
| **HDR & 后处理** | **关闭 HDR (`m_SupportsHDR: 0`, SDR RGBA8)**；**禁用全屏 Bloom/DOF** | 关闭 HDR 半精度 FP16 帧缓冲直接砍半 Framebuffer 显存带宽与 TBDR 瓦片内存，改用材质自发光颜色实现霓虹高光 |
| **Render Scale** | **`0.75 ~ 0.85`**（上限锁至 **720p–900p** 内部渲染像素） | 在 2400×1080 / 2K 手机屏幕上降低 50%+ 像素着色开销，UI Canvas 依然保持原生锐利分辨率 |
| **Anti-Aliasing** | **MSAA Off (`m_MSAA: 1`)** | 消除手机 Tile GPU 多重采样 Flush 功耗；UI 靠原生分辨率保证边缘清晰 |
| **Shadow Configuration** | **Main Light `512` 阴影，1 级级联，`ShadowDistance = 24`，关闭软阴影** | 20m×20m 决斗桌面在手机屏幕上 512 阴影已够用，关 `PCF Soft` 减少 4–9 倍阴影纹理采样 |
| **附加灯光** | **禁用每像素附加光阴影与冗余附加灯**（仅 1 盏主光 + 环境光球谐） | 防止多光源循环乘以全场景网格拉爆 GPU |
| **TBDR StoreActions** | **`m_StoreActionsOptimization: 1` (Discard)** + `UseNativeRenderPass` | 告诉手机 Mali/Adreno GPU 深度缓冲区用完即弃，不回写主存，大幅降热降耗 |
| **Shader 精度与变体** | `Duelverse_ToonLit.shader` 片元改用 **`half` 精度**；构建钩子剔除 Fog/SSAO/ProbeVolume 死变体 | 减少着色器缓存与常驻内存，提升中端机 ALU 吞吐一倍 |
| **VFX 粒子策略** | **全量走单层对象池化 Shuriken**，单特效上限 **≤ 600 粒子**；**移动端剥离 VFX Graph Compute** | 从根本上消除 GPU Compute 调度和 `DuelVfx.cs` 原双层重复开销，省 40–65 MB 内存 |
| **帧率与按需渲染** | 默认 **`targetFrameRate = 30`**（设置页可选 60）；静止场景 **`OnDemandRendering.renderFrameInterval = 2`** | 静态大厅/构筑/己方长考期间实际渲染 15 FPS，归一化 CPU 压至 **≤ 6%–10%** |
| **物理步进治理** | **`Physics.simulationMode = SimulationMode.Script`**（`fixedDeltaTime = 0.05f`）；保留 `RaycastNonAlloc` 仅响应点击瞬间 | 消除每帧空转物理引擎与持续射线遍历 |
| **离屏 RenderTexture** | 大厅 `384×480` / 图鉴 `768×480`（16-bit depth）；仅旋转/动作播动时刷新，退页立即 `Release()` | 相比 PC 版 `1280×800×24bit` 常驻，立减 **~10 MB 显存与大量 Draw Calls** |
| **字体与音效** | **OS 系统 CJK 字体优先**（无时载入可选 1.4MB 子集）；**22050 Hz 单声道缓存 AudioClip** | 干掉 `7.9 MB` 完整字库常驻和运行时重复合成立体声 PCM 的 GC 尖峰 |

### 5.1.3 三级视觉降级工厂 (`MonsterVisualFactory`, 100% 复用)

```text
查询沙盒 duelverse_user.db 中 card_asset (card_id, skin_id)
  ├─ Tier 1 (英雄专属 3D): Addressables (ASTC压缩) 加载专属低面 Prefab + LODGroup + 专属 JSON
  ├─ Tier 2 (骨架模板 3D): 加载轻量化模型 Prefab + 6大共享动作 + 属性通用 JSON
  └─ Tier 3 (全息立体卡): 实例化通用 3D 浮空全息卡座 (实体卡面 + 飘浮能量环 + 属性色带)
```

> **移动端内存释放承诺**：退出对局/图鉴返回大厅时，**必须立即**归还池化粒子 → 卸载模型 → 调用 `Addressables.ReleaseInstance` → 执行 `Resources.UnloadUnusedAssets()`（每 2 局或返大厅），保证 10 局连打 PSS 增长 **≤ +30 MB**。

---

## 5.2 数据驱动电影级演出调度引擎 (`PresentationDirector`)

### 5.2.1 核心模块协作流（移动端池化执行器改造）

```mermaid
flowchart LR
    Raw["OcgMessage 原始事件"] --> Agg["SemanticEventAggregator"]
    Agg --> Resolver["PresentationResolver\n(读取沙盒 unpacked presentations/*.json)"]
    Resolver --> Sched["PresentationDirector\n(触控1x/2x/极速 + 跳过同步)"]
    Sched --> Tracks["5 大独立轨道执行器 (ITrackExecutor)"]
    Tracks --> Cam["Cinemachine 镜头组"]
    Tracks --> Anim["Animator 骨骼动作"]
    Tracks --> VFX["VfxPool Shuriken 池化粒子"]
    Tracks --> Audio["Cached 22kHz AudioTrackExecutor"]
    Tracks --> UIFX["伤害飘字 / 轻触觉 Haptics"]
```

### 5.2.2 攻宣蓄力悬挂与连锁打断状态机（100% 逻辑复用）

支持 `ChargingToHold` → `ChargeHoldLoop`（呼吸定格等待 `MSG_SELECT_CHAIN` 结论）→ `AbortedDissipate`（被 `90000021` 无效时立即消散）或 `CommittingImpact`（命中爆发 + `0.08s` Hitstop）。无论玩家点击右上角 **`跳过 ⏭`** 还是手机遭遇来电切后台（`OnApplicationPause(true)` 自动调用 `ForceSkipNow()` 并 `SynchronizeAfterStep()`），视觉盘面永远与权威状态 100% 一致：

```csharp
// 核心枚举与接口保持与 PC 验证版本 100% 一致
public enum AttackTimelinePhase
{
    Idle,
    ChargingToHold,   // 镜头推近 + 蓄力
    ChargeHoldLoop,   // 等待 OCGCore 连锁结论
    AbortedDissipate, // 收到 MSG_ATTACK_DISABLED，能量消散
    CommittingImpact  // 收到 MSG_DAMAGE_STEP_START，爆发命中
}
```

### 5.2.3 演出 JSON 配置示例（100% 跨平台共享）

- `content/packs/astral_genesis/presentations/card_90000001.json` 与 `attack_astral_burst.json` 无需改任何格式，只需将 `vfx` 执行器在移动端指向对象池化的 Shuriken 预制体映射表，已有演出剧本 **零修改 100% 复用**。

---

## 5.3 Android 移动端 3D 怪兽资产极限瘦身流水线

### 5.3.1 资产来源与剥离原则
- **剥离测试包**：`Assets/Game/Monsters/PoC/`（5.1 MB）严禁打包进 Android Release APK/Addressables；仅保留 `Assets/Game/Monsters/AstralGenesis/` 及公共模板。
- **三角面与骨骼双降级**：相较 PC 版 25k/12k 与 70 根骨骼，移动端为了保证同场 10 怪流畅且不发热，**硬性收紧资产红线**。

### 5.3.2 移动端资产红线对照表

| 资产级别 / 模板 | 适用怪兽 | 7 个标准动作 State | 移动端三角面红线 | 移动端骨骼 & 权重 | Android 贴图与压缩格式 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Tier 1 (英雄专属)** | 星辉剑龙、大魔导 | `Idle`, `Summon`, `Charge`, `ReleaseAttack`, `Hit`, `Defend`, `Destroy` | **LOD0 ≤ 12,000** / **LOD1 ≤ 6,000** | **≤ 48 根**，2 权重 (`skinWeights=2`) | BaseColor ≤ **1024** (`ASTC 6x6`)；Normal/Mask ≤ **256** (`ASTC 8x8`) |
| **Tier 2 (模板级)** | 幼龙、卫士、猎犬、石像 | 同上 7 个标准状态 | **≤ 6,000 Tris** | **≤ 40 根**，2 权重 | 全部贴图 ≤ **512×512** (`ASTC 6x6 / 8x8`) |
| **Tier 3 (全息卡)** | 其余怪兽/魔陷 | 浮空立体框 + 卡面视差 | **≤ 300 Tris** | 无骨骼 | 共用图集与低分卡面纹理 (`ASTC 6x6`) |

### 5.3.3 Blender CLI 自动化减面调用参数更新 (`process_monster.py --mobile`)

```bash
/Applications/Blender.app/Contents/MacOS/Blender --background --python asset-pipeline/scripts/process_monster.py -- \
  --input raw/astral_dragon.glb \
  --output client/UnityProject/Assets/Game/Monsters/AstralGenesis/90000001/astral_blade_dragon.glb \
  --target-height 2.8 \
  --max-tris 12000 \
  --max-bones 48 \
  --report asset-pipeline/reports/astral_blade_dragon_mobile.json
```

> **`MonsterAssetPostprocessor.cs` 同步收紧**：对 `Android` PlatformTextureSettings 强制设 `overridden = true`、BaseColor `maxTextureSize = 512`（Hero 白名单 `1024`）、Normal/Mask `maxTextureSize = 256`、`format = ASTC_6x6` / `ASTC_8x8`、`isReadable = false`、`mipChain = true`。

---

## 5.4 进程内 WindBot AI 与移动弱网联机设计

### 5.4.1 Phase 1–3 入门 AI + Phase 4 进阶 `Duelverse.WindBotCore`（进程内零子进程改造）

1. **为什么废弃外部进程方案？**：原桌面版 `WindBotAdapter.cs` 拉起 70 MB 的独立 `.NET 8` `Duelverse.WindBotWorker` 进程。Android 10+ 禁止从沙盒执行二进制，且 70 MB 包体和 ~60 MB 独立进程内存直接破坏手机资源红线。
2. **进程内无损迁移方案 (`Duelverse.WindBotCore`)**：
   - 将原 `WindBotSession.cs`（302 行）与 `windbot-ignite/ExecutorBase` 纯 C# AI 策略源代码放入独立 `.asmdef` **`Duelverse.WindBotCore`**（零 `UnityEngine` / 零 `System.Diagnostics.Process` 依赖）；
   - 新增实现 `IDuelBot` 的 **`InProcessWindBotAdapter`**，直接从 `builtin_content/packs/astral_genesis/cards.cdb` 加载卡表进同一内存空间，用 C# 内存对象（替代原 Base64/管道文本协议）与 `DuelSessionManager` 实时交互；
   - **效果**：100% 保留 WindBot 高阶决策能力、**立省 70 MB 磁盘与 ~60 MB 内存**、消除了跨进程管道延迟与僵尸进程泄露风险！

### 5.4.2 Phase 5 移动端联机 (`Go Gateway + Duel Worker`) 弱网与切后台增强

1. **本地真机连调试服**：电脑跑 `go run ./cmd/gateway -addr 127.0.0.1:8080 -duel-worker ...`，USB 手机执行 `adb reverse tcp:8080 tcp:8080` 后在设置填入 `ws://127.0.0.1:8080/ws` 即可双机实测；同局域网填 `-addr 0.0.0.0:8080` 与手机所见电脑局域网 IP。
2. **手机后台切换与网络漂移（Wi-Fi ↔ 5G）重连机制**：
   - **客户端**：`DuelSessionManager` 监听 `OnApplicationPause(bool paused)`；退后台后不立即判定死链；回到前台时调用 `RemoteWebSocketAdapter.ReconnectImmediately()`，带持久化 `OnlineSessionRecord`（`roomId`, `reconnectToken`, `lastRoomSequence`）立即发 `RECONNECT`；
   - **服务端**：`server/gateway/rooms.go` 建议将移动宽限延长至 **120 秒**（当前为 90s），保留每席位 256 条补发窗口或按 `viewerTeam` 脱敏的全量权威快照下发，实现 100% 断线无损续盘。
