# 第五章：微观实现（下）— 3D 决斗场、电影演出引擎、M1 Pro 资产管线与 AI 联机

> **写给小白的话**：  
> 第四章装好了"规则发动机"，这一章装的是让所有玩家一眼惊艳的**"外观与超级跑车电影级演出系统"**。  
> 在这里你会拿到：决斗盘上每个格子放哪里、Unity URP 在 M1 Pro 上怎么设才稳跑 60 帧、攻击被反击时动画怎么丝滑打断、不用买万元显卡怎么用云端 + 本地 Blender CLI 批处理怪兽模型、以及前期怎么自己写一个聪明的人机陪练机器人。

---

## 5.1 Unity 6 LTS + URP (Metal) 3D 决斗场搭建规范

### 5.1.1 决斗盘 3D 世界坐标规范 (`BoardLayoutConfig`)

为了让程序自动飞卡、怪兽精准落在格子里、摄影机知道朝哪边拍，**整个决斗盘以桌面中心 `(0, 0, 0)` 为原点，每张卡格尺寸设为 `1.8 × 2.6` 单位（间距 `0.35`）**：

| 区域名称 (`Loc + Seq`) | Team 0（己方，面向 +Z）坐标 `(X, Y, Z)` | Team 1（敌方，面向 -Z）坐标 `(X, Y, Z)` | 朝向与表现说明 |
| :--- | :--- | :--- | :--- |
| **主怪兽区 `MZONE [0..4]`** | `(-4.3, 0, -2.0)` ~ `(+4.3, 0, -2.0)`（步长 `+2.15`） | `(+4.3, 0, +2.0)` ~ `(-4.3, 0, +2.0)`（镜像对称） | 攻击表示 Y 轴 `0°/180°`；守备表示旋转 `90°` + 淡蓝护盾特效 |
| **魔陷区 `SZONE [0..4]`** | `(-4.3, 0, -4.9)` ~ `(+4.3, 0, -4.9)`（步长 `+2.15`） | `(+4.3, 0, +4.9)` ~ `(-4.3, 0, +4.9)`（镜像对称） | 魔法/陷阱显示为立体悬空全息牌框，盖卡贴地背面向上 |
| **额外怪兽区 `EMZ [5, 6]`** | 左 `(-2.15, 0, 0)`，右 `(+2.15, 0, 0)` | 双方共用中心两格，谁占用即归谁控制 | 连接/同调王牌怪兽高台底座微发光 |
| **场地魔法区 `FZONE`** | `(-6.8, 0, -2.0)` | `(+6.8, 0, +2.0)` | 激活时触发场地天空盒与地面纹理渐变切换 |
| **主卡组 / 额外卡组** | 主卡组 `(+6.8, 0, -4.9)`；额外 `(-6.8, 0, -4.9)` | 主卡组 `(-6.8, 0, +4.9)`；额外 `(+6.8, 0, +4.9)` | 动态堆叠厚度随剩余张数变化 |
| **墓地 / 除外区** | 墓地 `(+6.8, 0, -2.0)`；除外 `(+6.8, 0.05, +0.2)` | 墓地 `(-6.8, 0, +2.0)`；除外 `(-6.8, 0.05, -0.2)` | 悬浮半透明灵魂漩涡标记，点击弹出查看列表 |

### 5.1.2 MacBook M1 Pro (16GB) URP 渲染与 VFX 黄金参数表

在 Unity `URP-HighFidelity` 资产中按以下配置调校，可在 M1 Pro 上实现画质与 60FPS 的最佳平衡：

| 配置项 | 推荐值 | M1 Pro 16GB 调优原因 |
| :--- | :--- | :--- |
| **Graphics API** | **Metal (Apple Silicon 原生)** | 严禁开 OpenGL；Unity 6 自动启用 Metal 并支持 Compute Shaders |
| **Render Scale** | `1.0` (1080p) / Retina 屏上限限制为 `1080p` | 3024×1964 全原生 Retina 分辨率会让 GPU 像素填充率翻 3 倍，游戏内限制分辨率或 Render Scale `0.85` 即可稳 60FPS |
| **Anti-Aliasing** | **MSAA 2x**（或关闭 MSAA 开 PostFX SMAA） | 在带 Bloom 的 3D 卡牌桌面中，SMAA 比 4x MSAA 更省统一内存带宽 |
| **Shadow Resolution** | **Main Light 2048，仅 1 盏主光开软阴影** | 卡牌桌面范围小（20m×20m），2048 单级级联阴影已经极度锐利 |
| **HDR & Post-Processing** | **开启 HDR + Bloom (Threshold 1.1, Intensity 0.35) + ACES Tonemapping** | 让剑气、魔法阵与龙嘴蓄力发光产生《魂师对决》般绚丽霓虹溢出感 |
| **VFX Graph 粒子预算** | 单次必杀粒子上限 **≤ 2,500**；**备选 Shuriken 保底** | M1 Pro 14/16 核 GPU 能稳跑数千 GPU 粒子；同时每类模板准备轻量化常规 Particle System 备胎 |
| **二次元材质 Shader** | Shader Graph 制作 `Duelverse_ToonLit` | 核心三要素：**双色阶阴影（Ramp）+ 菲涅尔边缘光（Rim Light）+ 溶解消散（Dissolve Noise）** |

### 5.1.3 三级视觉降级工厂 (`MonsterVisualFactory`)

当场上出现一只怪兽时，工厂按下面顺序查找并返回实体对象：

```text
查询 duelverse.db 中 card_asset (card_id, skin_id)
  ├─ Tier 1 (英雄专属 3D): Addressables 加载专属 Prefab + 专属 Animator + 专属必杀演出 JSON
  ├─ Tier 2 (骨架模板 3D): 加载轻量化模型 Prefab + 绑定 6 大共享动作模板之一 + 属性通用演出 JSON
  └─ Tier 3 (全息立体卡): 实例化通用 3D 浮空全息卡座 (含立体卡面 + 飘浮能量环 + 属性底光)
```

> **保底承诺**：就算玩家自己塞了 10,000 张来自外部卡包的新卡，没有一张有模型，游戏也绝不会报空指针或变成白方块，而是全部优雅地呈现在 3D 浮空全息卡座上！

---

## 5.2 数据驱动电影级演出调度引擎 (`PresentationDirector`)

### 5.2.1 核心模块协作流

```mermaid
flowchart LR
    Raw["OcgMessage 原始事件<br/>(MSG_SUMMONING / MSG_ATTACK / MSG_DAMAGE)"] --> Agg["SemanticEventAggregator<br/>(将碎消息聚合成语义意图)"]
    Agg --> Resolver["PresentationResolver<br/>(查表: 卡牌专属 → 模板 → 属性默认)"]
    Resolver --> Sched["PresentationScheduler<br/>(时间轴播放 / 倍速 / 暂停 / 跳过)"]
    Sched --> Tracks["5 大独立轨道执行器 (ITrackExecutor)"]
    Tracks --> Cam["Cinemachine 镜头组"]
    Tracks --> Anim["Animator 骨骼动作"]
    Tracks --> VFX["VFX Graph / 粒子"]
    Tracks --> Audio["BGM / 音效 / 顿帧 Hitstop"]
    Tracks --> UIFX["伤害飘字 / 决斗广播横幅"]
```

### 5.2.2 攻宣蓄力悬挂与连锁打断状态机（核心逻辑代码骨架）

这段逻辑彻底解决了"游戏王动作随时可能被对手盖卡打断"的历史难题：

```csharp
using System;
using System.Threading;
using UnityEngine;

namespace Duelverse.Presentation
{
    public enum AttackTimelinePhase
    {
        Idle,
        ChargingToHold,  // 0.0s -> 0.8s 镜头推近 + 蓄力
        ChargeHoldLoop,  // 0.8s 定格呼吸循环，等待 OCGCore 连锁结论！
        AbortedDissipate,// 收到 MSG_ATTACK_DISABLED，能量消散！
        CommittingImpact // 收到 MSG_DAMAGE_STEP_START，爆发光束与受击！
    }

    public sealed class AttackPresentationController
    {
        public AttackTimelinePhase CurrentPhase { get; private set; } = AttackTimelinePhase.Idle;
        private CancellationTokenSource _cts;
        private Action _onInstantSyncCallback;

        // 第1步：收到 MSG_ATTACK 时立即进入蓄力并停在 Hold 循环
        public async void BeginAttackDeclaration(
            MonsterView attacker,
            MonsterView targetOrNull,
            AttackTimelineAsset timelineConfig,
            float speedMultiplier,
            Action onInstantSync)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            _onInstantSyncCallback = onInstantSync;
            CurrentPhase = AttackTimelinePhase.ChargingToHold;

            // 播前 0.8 秒特写镜头 + 蓄力动作 + 口部汇聚粒子
            attacker.PlayTrigger("Charge");
            await WaitScaledSeconds(timelineConfig.HoldStartTime, speedMultiplier, _cts.Token);
            if (_cts.IsCancellationRequested) return;

            // 进入待命循环，直到外部告诉我们"被无效"还是"命中"
            CurrentPhase = AttackTimelinePhase.ChargeHoldLoop;
            attacker.SetBool("IsHoldingCharge", true);
        }

        // 第2A步：收到 MSG_ATTACK_DISABLED（被对手反击陷阱/雷击无效）
        public async void AbortAttackWithDissipate(MonsterView attacker, float speedMultiplier)
        {
            if (CurrentPhase == AttackTimelinePhase.Idle) return;
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            CurrentPhase = AttackTimelinePhase.AbortedDissipate;
            attacker.SetBool("IsHoldingCharge", false);
            attacker.PlayTrigger("ChargeCancel"); // 粒子崩散 + 镜头切回全景
            await WaitScaledSeconds(0.6f, speedMultiplier, _cts.Token);
            CurrentPhase = AttackTimelinePhase.Idle;
        }

        // 第2B步：收到 MSG_DAMAGE_STEP_START / MSG_DAMAGE（攻击确认命中！）
        public async void CommitImpactAndDamage(
            MonsterView attacker,
            MonsterView targetOrNull,
            int damageAmount,
            AttackTimelineAsset timelineConfig,
            float speedMultiplier)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            CurrentPhase = AttackTimelinePhase.CommittingImpact;
            attacker.SetBool("IsHoldingCharge", false);
            attacker.PlayTrigger("ReleaseAttack"); // 发射光束/劈砍 + Hitstop 0.08s 顿帧
            await WaitScaledSeconds(timelineConfig.ImpactToEndDuration, speedMultiplier, _cts.Token);

            _onInstantSyncCallback?.Invoke(); // 对齐权威 LP 与送墓表现
            CurrentPhase = AttackTimelinePhase.Idle;
        }

        // 第3步：玩家在任何瞬间按 Space 跳过演出 -> 零延迟瞬间对齐权威状态
        public void ForceSkipNow()
        {
            _cts?.Cancel();
            CurrentPhase = AttackTimelinePhase.Idle;
            _onInstantSyncCallback?.Invoke();
        }

        private static async System.Threading.Tasks.Task WaitScaledSeconds(
            float seconds, float speed, CancellationToken token)
        {
            float elapsed = 0f;
            float target = seconds / Mathf.Max(0.1f, speed);
            while (elapsed < target && !token.IsCancellationRequested)
            {
                elapsed += Time.deltaTime;
                await System.Threading.Tasks.Task.Yield();
            }
        }
    }
}
```

### 5.2.3 可直接落地的演出 JSON 配置示例

#### 1) 卡牌演出绑定文件 `content/packs/astral_genesis/presentations/card_90000001.json`

```json
{
  "schemaVersion": 1,
  "cardId": 90000001,
  "skinId": "default",
  "tier": 1,
  "modelAddress": "monsters/hero/astral_blade_dragon",
  "rigTemplate": "winged_dragon",
  "presentation": {
    "summon": "summon.light.hero_dragon",
    "attack": "attack.90000001.astral_burst_stream",
    "skill": "skill.90000001.sky_slash",
    "destroy": "destroy.light.shatter"
  },
  "sockets": {
    "attackOrigin": "Socket_Mouth",
    "chargeOrigin": "Socket_Chest",
    "hitTarget": "Socket_Hit"
  }
}
```

#### 2) 必杀技多轨时间轴剧本 `content/packs/astral_genesis/presentations/attack_astral_burst.json`

```json
{
  "schemaVersion": 1,
  "id": "attack.90000001.astral_burst_stream",
  "duration": 3.0,
  "holdPoint": 0.85,
  "skippable": true,
  "tracks": [
    { "time": 0.00, "type": "camera",    "asset": "cam_dragon_low_closeup", "blend": 0.25 },
    { "time": 0.05, "type": "animation", "target": "attacker", "trigger": "Charge" },
    { "time": 0.15, "type": "vfx",       "asset": "vfx_light_charge_orb", "socket": "Socket_Mouth" },
    { "time": 0.20, "type": "audio",     "asset": "sfx_dragon_charge_roar" },
    { "time": 0.85, "type": "hold_gate", "note": "在此定格呼吸等待连锁确认，无连锁或连锁未无效则放行" },
    { "time": 0.90, "type": "camera",    "asset": "cam_over_shoulder_beam", "blend": 0.15 },
    { "time": 0.95, "type": "animation", "target": "attacker", "trigger": "ReleaseAttack" },
    { "time": 1.15, "type": "vfx",       "asset": "vfx_astral_energy_beam", "socket": "Socket_Mouth", "aimAt": "target.Socket_Hit" },
    { "time": 1.55, "type": "hitstop",   "duration": 0.08, "timeScale": 0.05 },
    { "time": 1.60, "type": "vfx",       "asset": "vfx_light_impact_burst", "socket": "target.Socket_Hit" },
    { "time": 1.65, "type": "audio",     "asset": "sfx_explosion_heavy" },
    { "time": 2.65, "type": "camera",    "asset": "cam_duel_tactical_overview", "blend": 0.35 }
  ]
}
```

---

## 5.3 MacBook M1 Pro (16GB + 512GB) 专属 3D 怪兽资产生产流水线

> **再强调一次红线**：千万别去 16GB M1 Pro 本地折腾需要 24GB NVIDIA 显存的 TRELLIS.2 或本地炼丹环境！我们把流水线科学拆成**"资源获取（云端/CC0） + 本地 M1 Pro 全自动标准化质检"**两步：

### 5.3.1 三阶段 3D 资产来源路线

| 阶段 | 获取途径 | 预算 | 覆盖对象 |
| :--- | :--- | :---: | :--- |
| **Phase 0 ~ Phase 2** | **CC0 免费低模开源资源库**（Quaternius Ultimate Monsters、Kenney Assets）+ **Mixamo 免费自动绑骨动作** | **¥0** | 快速跑通 24 张原型卡里的 6 只出场怪兽与动作联调 |
| **Phase 3（英雄王牌）** | **云端 AI 生成 3D**（腾讯混元 3D Web 免费额度 / Tripo3D / Meshy 生成基础网格 → Replicate UniRig 或 Mixamo 自动蒙皮绑骨；或 AutoDL ¥2/小时租卡跑 TRELLIS.2） | **¥0 ~ ¥300** | 精细打磨《星辉剑龙》与《暗影灾厄大魔导》两只 Tier 1 英雄级怪兽 |
| **本地清洗入库（全阶段）** | **Mac M1 Pro 本地运行 Blender 4.5 LTS 无头 Python CLI 脚本** | **¥0** | 无论模型来自 CC0 还是云端 AI，**100% 经过同一套本地脚本自动修网格、定原点、减面、查挂点** |

### 5.3.2 六大标准骨架模板与 M1 Pro 资产红线

| 骨架模板 (`rigTemplate`) | 适用怪兽例 | 7 个标准动作 State | 5 个标准挂载空物体 (Sockets) | 三角面数红线 (M1 Pro) |
| :--- | :--- | :--- | :--- | :--- |
| `winged_dragon` | 龙族、翼兽 | `Idle`, `Summon`, `Charge`, `ReleaseAttack`, `Hit`, `Defend`, `Destroy` | `Socket_Root`, `Socket_Chest`, `Socket_Mouth`, `Socket_Weapon`, `Socket_Hit` | Tier 1 ≤ **25,000** / Tier 2 ≤ **12,000** |
| `humanoid` | 战士、魔法师、天使 | 同上 7 个（人形可完美复用 Mixamo 动作！） | 同上 5 个 | 同上 |
| `quadruped` | 兽族、猎犬 | 同上 7 个 | 同上 5 个 | ≤ **12,000** |
| `mecha` | 机械、电子界 | 同上 7 个 | 同上 5 个 | ≤ **15,000** |
| `serpent` | 海龙、爬虫 | 同上 7 个 | 同上 5 个 | ≤ **12,000** |
| `floating` | 精灵、幽灵、石像 | 同上 7 个（无需腿部骨骼） | 同上 5 个 | ≤ **10,000** |

### 5.3.3 M1 Pro 本地 Blender CLI 自动化质检与加工脚本 (`asset-pipeline/scripts/process_monster.py`)

小白用法：在终端敲一句命令，**3 秒自动把云端下载下来的乱七八糟模型变成符合 Duelverse 决斗盘规范的标准 `.glb` 模型**，并打印出面数/骨骼体检单：

```bash
/Applications/Blender.app/Contents/MacOS/Blender --background --python asset-pipeline/scripts/process_monster.py -- \
  --input raw/astral_dragon.glb \
  --output client/UnityProject/Assets/Game/Monsters/Hero/astral_blade_dragon.glb \
  --target-height 2.8 \
  --max-tris 25000 \
  --report asset-pipeline/reports/astral_blade_dragon.json
```

完整可执行 Python 脚本：

```python
import bpy
import sys
import json
import argparse
from mathutils import Vector

def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description="Duelverse 3D Monster Standardizer")
    parser.add_argument("--input", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--target-height", type=float, default=2.6)
    parser.add_argument("--max-tris", type=int, default=25000)
    parser.add_argument("--max-bones", type=int, default=70)
    parser.add_argument("--report", required=True)
    return parser.parse_args(argv)

def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def count_tris_and_bones():
    total_tris = 0
    total_bones = 0
    meshes = [obj for obj in bpy.data.objects if obj.type == 'MESH']
    armatures = [obj for obj in bpy.data.objects if obj.type == 'ARMATURE']
    for m in meshes:
        depsgraph = bpy.context.evaluated_depsgraph_get()
        eval_mesh = m.evaluated_get(depsgraph).to_mesh()
        eval_mesh.calc_loop_triangles()
        total_tris += len(eval_mesh.loop_triangles)
        m.evaluated_get(depsgraph).to_mesh_clear()
    for a in armatures:
        total_bones += len(a.data.bones)
    return total_tris, total_bones, meshes, armatures

def normalize_scale_and_origin(target_height):
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    if not meshes:
        return
    min_z = float('inf')
    max_z = float('-inf')
    min_x, max_x = float('inf'), float('-inf')
    min_y, max_y = float('inf'), float('-inf')
    for obj in meshes:
        for corner in obj.bound_box:
            world_pt = obj.matrix_world @ Vector(corner)
            min_x, max_x = min(min_x, world_pt.x), max(max_x, world_pt.x)
            min_y, max_y = min(min_y, world_pt.y), max(max_y, world_pt.y)
            min_z, max_z = min(min_z, world_pt.z), max(max_z, world_pt.z)

    height = max(0.001, max_z - min_z)
    scale_factor = target_height / height
    center_x = (min_x + max_x) * 0.5
    center_y = (min_y + max_y) * 0.5

    roots = [o for o in bpy.data.objects if o.parent is None]
    for r in roots:
        r.location -= Vector((center_x, center_y, min_z))
        r.scale *= scale_factor
    bpy.context.view_layer.update()

def decimate_if_needed(max_tris, current_tris, meshes):
    if current_tris <= max_tris or current_tris == 0:
        return
    ratio = max(0.05, (max_tris * 0.95) / current_tris)
    for m in meshes:
        mod = m.modifiers.new(name="AutoDecimate", type='DECIMATE')
        mod.ratio = ratio
        bpy.context.view_layer.objects.active = m
        bpy.ops.object.modifier_apply(modifier=mod.name)

def ensure_sockets(target_height):
    required_sockets = {
        "Socket_Root": (0.0, 0.0, 0.0),
        "Socket_Chest": (0.0, 0.0, target_height * 0.55),
        "Socket_Mouth": (0.0, -0.35, target_height * 0.80),
        "Socket_Weapon": (0.5, -0.3, target_height * 0.50),
        "Socket_Hit": (0.0, 0.0, target_height * 0.50),
    }
    created = []
    for name, pos in required_sockets.items():
        if name not in bpy.data.objects:
            empty = bpy.data.objects.new(name, None)
            empty.empty_display_type = 'PLAIN_AXES'
            empty.empty_display_size = 0.2
            empty.location = pos
            bpy.context.scene.collection.objects.link(empty)
            created.append(name)
    return created

def main():
    args = parse_args()
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=args.input)

    normalize_scale_and_origin(args.target_height)
    tris_before, bones, meshes, _ = count_tris_and_bones()
    decimate_if_needed(args.max_tris, tris_before, meshes)
    tris_after, bones_after, _, _ = count_tris_and_bones()
    created_sockets = ensure_sockets(args.target_height)

    bpy.ops.export_scene.gltf(
        filepath=args.output,
        export_format='GLB',
        export_apply=True
    )

    report = {
        "input": args.input,
        "output": args.output,
        "trisBefore": tris_before,
        "trisAfter": tris_after,
        "bones": bones_after,
        "autoCreatedSockets": created_sockets,
        "passed": tris_after <= args.max_tris and bones_after <= args.max_bones
    }
    with open(args.report, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(json.dumps(report, ensure_ascii=False))
    if not report["passed"]:
        sys.exit(2)

if __name__ == "__main__":
    main()
```

### 5.3.4 Unity 自动入库与内存释放策略
1. **贴图导入防爆内存 (`MonsterAssetPostprocessor.cs`)**：监听 `Assets/Game/Monsters/` 下新导入贴图，强制设 `maxTextureSize = 1024`，`textureCompression = Compressed`，防止某天拖进 4K 贴图吃光 16GB 统一内存。
2. **Addressables 按局释放**：只把当前对战双方卡组中真正会出场的怪兽异步预加载（`Addressables.LoadAssetAsync`），每局退回大厅时调用 `Addressables.Release` 卸载无用模型，保证连打 10 局内存不上涨！

---

## 5.4 人机对战 AI 与 Phase 5 联机演进设计

### 5.4.1 Phase 1–3 轻量纯 C# AI：`HeuristicDuelBot`

不用先折腾外部独立程序，先写一个 **150 行的智能打分陪练 Bot**，让游戏从第 4 周起就能直接开打完整一局：

| 遇到引擎询问类型 | `HeuristicDuelBot` 决策优先级策略（由高到低） |
| :--- | :--- |
| `MSG_SELECT_IDLECMD` | ① 优先特召高 ATK 怪兽 → ② 发动能炸对方或抽牌的魔法 → ③ 通常召唤场上当前 ATK 最高的可通召怪 → ④ 如手牌有陷阱且后场有空位则盖放陷阱 → ⑤ 进战斗阶段（第一回合无战阶则直接 EP） |
| `MSG_SELECT_BATTLECMD` | ① 遍历可攻击怪兽，若 `direct_attackable == 1` 或能打死敌方攻击表示怪兽则发起攻击 → ② 对打不过的防守墙暂不自杀攻击 → ③ 全部打完进 MP2 或 EP |
| `MSG_SELECT_CHAIN` | ① 若手里/场上盖有攻宣陷阱（如 `90000021`）且对方正在攻击我方怪/直接攻击，**必发动连锁**！ → ② 若对方发强力破坏效果且我有反击陷阱（`90000023`），**必连锁康掉**！ → ③ 否则返回 `-1`（不乱交资源） |
| `MSG_SELECT_CARD / TRIBUTE` | 按攻击力升序献祭弱怪，按攻击力降序选择敌方强怪作为破坏目标 |

### 5.4.2 Phase 4 进阶：`WindBot-Ignite` 对接方案
- **注意仓库分支**：必须采用 **`ProjectIgnis/WindBot-Ignite`**（已适配 EDOPro 协议），不要用老 `IceYGO/windbot`。
- **Mac 运行方式**：通过本地内存环回套接字或命令行管道启动（使用 Homebrew 安装的 `.NET SDK` 或 `mono` 运行 `WindBot`），让单机本地开启一个极简回环 Room，实现高难度多卡组人机。

### 5.4.3 Phase 5 联机服务端 (`Go Gateway + Duel Worker`) 核心设计与重连机制

当客户端已经打磨完美准备联网时，启用服务端工程 `server/`：

1. **核心 `.proto` 网络协议契约**：
   - `ClientCommand`：`{ duel_id, client_seq, response_bytes }`
   - `ServerEventBatch`：`{ duel_id, server_seq, frames_bytes, state_hash }`
   - `ReconnectRequest`：`{ duel_id, last_received_seq, auth_token }`
2. **独立进程隔离**：Go `RoomService` 通过 gRPC / Unix Domain Socket 拉起独立的 `duel-worker`（基于同一套 C++ `libocgcore` + C# 适配器）。某局 Lua 脚本异常崩掉不会炸掉整个匹配服。
3. **断线重连 100% 恢复方案**：
   - 玩家重连后向服务端报告 `last_received_seq`；
   - 若服务端内存中还留着该局事件流水，直接按 `server_seq > last_received_seq` 补发错过的事件帧；
   - 如果客户端已重启丢失内存盘面，服务端直接把按 `viewerTeam` **脱敏后的最新 `AuthoritativeDuelState` 全量快照**连同当前的待回答 `DuelPromptDto` 推回客户端，客户端直接跳回战场继续出牌！
