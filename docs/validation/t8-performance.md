# T8 整改后 — M1 Pro 十局性能门禁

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
| 总决策 | 289 | 记录项 |
| 平均 FPS | 251.82 | ≥ 60 |
| 1% Low FPS | 114.53 | ≥ 45 |
| 平均帧时间 | 3.971 ms | ≤ 16.6 ms |
| 平均 CPU 帧时间 | 3.964 ms | 记录项 |
| 平均 GPU 帧时间 | 3.289 ms | 记录项 |
| 大厅基线 Batches | 74 | 记录项 |
| 最大 Batches | 163 | ≤ 200 |
| 最大 Draw Calls | 163 | ≤ 200 |
| 最大 SetPass Calls | 118 | 记录项 |
| 峰值内存 | 610058240 B（约 581.8 MiB） | ≤ 3 GiB |
| 十局内存增长 | 11436032 B（约 10.9 MiB） | ≤ 150 MiB |
| 活跃对象增长 | 60 | 记录项 |
| Console Error / Warning | 0 / 0 | 0 / 0 |
| passed | true | true |

| 局 | 决策 | 平均 FPS | 1% Low | 帧时间 | 峰值内存 |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 40 | 227.42 | 95.97 | 4.397 ms | 574.4 MiB |
| 2 | 15 | 241.16 | 117.94 | 4.147 ms | 572.2 MiB |
| 3 | 35 | 263.65 | 130.89 | 3.793 ms | 572.8 MiB |
| 4 | 31 | 272.43 | 185.39 | 3.671 ms | 581.8 MiB |
| 5 | 47 | 255.36 | 130.00 | 3.916 ms | 575.5 MiB |
| 6 | 36 | 249.12 | 154.07 | 4.014 ms | 573.3 MiB |
| 7 | 12 | 278.56 | 223.19 | 3.590 ms | 572.0 MiB |
| 8 | 26 | 254.28 | 120.69 | 3.933 ms | 573.4 MiB |
| 9 | 31 | 248.54 | 136.69 | 4.024 ms | 581.0 MiB |
| 10 | 16 | 230.69 | 115.36 | 4.335 ms | 579.2 MiB |

## 第一性原理优化

1. **卡面纹理**：旧路径为每张卡生成独立 256×320 RGBA 纹理（24 张 = 7,864,320 B）；整改后共享一张纹理、逐卡色调用 MaterialPropertyBlock，实测 327,680 B，**降低 95.8%**。
2. **键与遍历**：`Dictionary<string, CardView>` + 每帧字符串插值 + LINQ 数组改为 `HashSet<CardKey>` 结构键与单遍计数，复用 `neededKeys` / `removeBuffer`；基准 **提速 95.1%**。
3. **静态几何**：32 个格位与 4 条边饰合并为单网格，材质从每渲染器实例化改为两种共享材质，关闭无收益实时阴影；最大 Batches 由整改初期 314 降至 163。
4. **VFX 预热**：第一局计量前以 30 帧预热全部 VFX Graph / decal 变体，把着色器编译移出测量窗口；1% Low 从整改初期 36.47 提升到 114.53。

## 复验

```sh
DUELVERSE_PLAYER_TARGET=macos-arm64 DUELVERSE_PLAYER_DEVELOPMENT=1 \
DUELVERSE_CLEAN_OUTPUT=1 \
DUELVERSE_PLAYER_OUTPUT=/tmp/t8-perf-build/DuelversePerf.app \
~/.unity/bin/unity build client/UnityProject --target StandaloneOSX \
  --execute-method DuelversePlayerBuilder.Build \
  --output /tmp/t8-perf-build/DuelversePerf.app --no-provenance

DUELVERSE_PERF_RESULT=/tmp/t8-performance.json \
DUELVERSE_PERF_STRESS_EFFECTS=10 \
/tmp/t8-perf-build/DuelversePerf.app/Contents/MacOS/Duelverse -duelversePerformance
```

最终命令退出码为 0，`passed=true`。证据文件：

- `docs/validation/t8-performance.json`
- `docs/validation/t8-allocation.json`
- `docs/validation/audit/t8-arena-vfx.png`
