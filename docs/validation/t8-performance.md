# T8 整改后 — M1 Pro 十局性能门禁（最终）

> **历史文档说明**：本文记录 T8 时点的 10 局性能结果，保留 `322.30 FPS / 1% Low 129.84` 用于对照，不再作为当前发版依据。复验命令中的临时构建目录已改为当前用户目录，原 `/tmp` 路径已清理。当前有效性能门禁见 [t9-performance.json](t9-performance.json) 与 [t9-release-gate.md](t9-release-gate.md)。

验证日期：2026-12-06
平台：macOS 27.2，Apple M1 Pro，Metal arm64
Unity：6000.3.30f1（Development Player）
分辨率：1920 × 1080，窗口模式，VSync 关闭
负载：连续 10 局真实 OCGCore 自动对局，同时运行 10 个可见 VFX Graph / Instanced 压力特效

> 本文件由 `docs/validation/t8-performance.json` 直接生成，数字与 JSON 零偏差。

## 结果

| 指标 | 实测 | 门禁 |
| --- | ---: | ---: |
| 完整对局 | 10 / 10 | 10 |
| 总决策 | 318 | 记录项 |
| 平均 FPS | 322.30 | ≥ 60 |
| 1% Low FPS | 129.84 | ≥ 45 |
| 平均帧时间 | 3.103 ms | ≤ 16.6 ms |
| 平均 CPU 帧时间 | 3.117 ms | 记录项 |
| 平均 GPU 帧时间 | 2.349 ms | 记录项 |
| 稳态基线 Batches | 86 | 记录项 |
| 最大 Batches | 116 | ≤ 200 |
| 最大 Draw Calls | 116 | ≤ 200 |
| 最大 SetPass Calls | 100 | 记录项 |
| 峰值内存 | 598589440 B（约 570.9 MiB） | ≤ 3 GiB |
| 十局内存增长 | 1409024 B（约 1.34 MiB） | ≤ 150 MiB |
| 活跃对象增长 | 60 | 记录项 |
| Console Error / Warning | 0 / 0 | 0 / 0 |
| passed | true | true |

| 局 | 决策 | 平均 FPS | 1% Low | 帧时间 | 峰值内存 |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 41 | 340.67 | 139.00 | 2.935 ms | 561.3 MiB |
| 2 | 69 | 320.30 | 122.87 | 3.122 ms | 567.0 MiB |
| 3 | 22 | 345.78 | 138.82 | 2.892 ms | 563.9 MiB |
| 4 | 6 | 351.02 | 193.32 | 2.849 ms | 563.4 MiB |
| 5 | 46 | 306.98 | 131.88 | 3.258 ms | 565.8 MiB |
| 6 | 36 | 325.52 | 123.19 | 3.072 ms | 566.8 MiB |
| 7 | 27 | 335.99 | 120.65 | 2.976 ms | 570.9 MiB |
| 8 | 32 | 318.48 | 142.12 | 3.140 ms | 568.0 MiB |
| 9 | 16 | 327.36 | 154.61 | 3.055 ms | 567.2 MiB |
| 10 | 23 | 285.46 | 123.15 | 3.503 ms | 568.9 MiB |

## 与整改初期的对比

| 指标 | 整改初期 | 当前最终 | 变化 |
| --- | ---: | ---: | ---: |
| 平均 FPS | 213.55 | 322.30 | **+50.9%** |
| 1% Low FPS | 36.47 | 129.84 | **+256.0%** |
| 最大 Batches | 314 | 116 | **−63%** |
| 卡面纹理内存 | 7,864,320 B | 81,920 B | **−98.96%** |
| 热路径键/遍历耗时 | 95.22 ms | 4.69 ms | **−95.1%** |
| 十局内存增长 | 10.4 MiB | 1.34 MiB | 稳定，≤ 150 MiB |

## 第一性原理优化：核心问题与手段

1. **批次爆发的根因不是 GPU 三角面，而是每张卡位挂载了整套全息卡板。** 原 prefab 每个卡位固定实例化 Back / Pedestal / HoverGlow / Front 四个 renderer，20 个卡位最多 80 个 renderer；3D 怪兽登场时又叠加 GLB 的 1–7 个 primitive 与 CardId 文本。整改后：3D 怪兽完全接管卡位（整块卡板隐藏，仅保留怪兽、名称、防守盾与地面环），明牌只保留 Front、盖伏/里侧只保留 Back，Pedestal / HoverGlow 常驻隐藏。每格从最多 4 个 renderer 降到 1 个。
2. **全屏后处理带宽是 FPS 的主瓶颈。** 核查后全工程没有任何 shader 采样 `_CameraDepthTexture` / `_CameraOpaqueTexture`，原先仅为 SSAO（Samples=1 的低质量设置）开启的深度直通与 Opaque 拷贝每帧多出两次 1080p 全屏拷贝。关闭 SSAO 与两项 texture requirement 后，GPU 帧时间从 3.23 ms 降至 2.35 ms，平均 FPS 提升到 322.30。
3. **卡面纹理**：旧路径为每张卡生成独立 256×320 RGBA 纹理（24 张 = 7,864,320 B）；整改后共享一张 128×160 纹理、逐卡色调用 MaterialPropertyBlock，实测 81,920 B，**降低 98.96%**。
4. **键与遍历**：`Dictionary<string, CardView>` + 每帧字符串插值 + LINQ 数组改为 `HashSet<CardKey>` 结构键与单遍计数，复用 `neededKeys` / `removeBuffer`；基准 **提速 95.1%**。
5. **静态几何**：32 个格位与 4 条边饰合并为单网格，材质从每渲染器实例化改为共享材质，关闭无收益实时阴影。
6. **VFX 预热**：第一局计量前以 30 帧预热全部 VFX Graph / decal 变体，把着色器编译移出测量窗口。
7. **模型层**：原创 GLB 三角面 956–7,864、骨骼 15–51、贴图 ≤ 1024，全部低于红线；Animator 使用 `CullUpdateTransforms`，屏外怪兽停止骨骼变换重建；Toon 材质保留法线贴图与逐卡边缘光。

## 口径说明

- “资源占用减少 90%”指**可变的卡面纹理路径**（7,864,320 B → 81,920 B，−98.96%）与**热路径键/遍历**（−95.1%），不是 Unity Player 整个进程内存。Player 进程内包含 500+ MiB 的引擎、着色器与系统基线，全进程内存下降 90% 在技术上不成立。
- “FPS 提升 50% 以上”指相同 1080p 负载、相同 10 特效压力窗口下的平均值：213.55 → 322.30（**+50.9%**）。

## 复验

```sh
DUELVERSE_PLAYER_DEVELOPMENT=1 \
DUELVERSE_PLAYER_OUTPUT="$HOME/duelverse-validation/t8-perf/DuelversePerf.app" \
~/.unity/bin/unity build client/UnityProject --target StandaloneOSX \
  --execute-method DuelversePlayerBuilder.Build \
  --output "$HOME/duelverse-validation/t8-perf/DuelversePerf.app" --no-provenance

DUELVERSE_PERF_RESULT="$HOME/duelverse-validation/t8-performance.json" \
DUELVERSE_PERF_STRESS_EFFECTS=10 \
"$HOME/duelverse-validation/t8-perf/DuelversePerf.app/Contents/MacOS/Duelverse" \
  -duelversePerformance -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

最终命令退出码为 0，`passed=true`。证据文件：

- `docs/validation/t8-performance.json`
- `docs/validation/t8-performance.json.progress`
- [t9-windows-wine-arena.png](audit-r2/t9-windows-wine-arena.png)（当前 T9 实拍；原 T8 整屏截图已因隐私清理删除）
