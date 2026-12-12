# T-5.4 — M1 Pro 十局性能门禁

> **历史文档说明**：本文记录 T-5.4/T54 时点的性能结果，保留用于前后对照，不再作为当前发版依据。末尾 `t54-metal-hud.png` 因含开发者个人桌面信息已在 `R2-P2-01` 中删除；当前有效性能证据见 [t9-performance.json](t9-performance.json) 与 [t9-release-gate.md](t9-release-gate.md)。

验证日期：2026-12-06
平台：macOS 27.2，Apple M1 Pro，Metal arm64
Unity：6000.3.30f1
分辨率：1920 × 1080，窗口模式，VSync 关闭
负载：连续 10 局真实 OCGCore 自动对局，同时运行 10 个压力特效

## 结果

| 指标 | 实测 | 门禁 |
| --- | ---: | ---: |
| 完整对局 | 10 / 10 | 10 |
| 平均 FPS | 316.06 | ≥ 60 |
| 1% Low FPS | 115.20 | ≥ 45 |
| 平均帧时间 | 3.164 ms | ≤ 16.6 ms |
| 最大 Batches | 190 | ≤ 200 |
| 最大 Draw Calls | 190 | ≤ 200 |
| 最大 SetPass Calls | 95 | 记录项 |
| 峰值内存 | 560,431,104 B（约 534.5 MiB） | ≤ 3 GiB |
| 十局内存增长 | 10,633,216 B（约 10.1 MiB） | ≤ 150 MiB |
| 活跃对象增长 | 55 | 记录项 |
| Console Error / Warning | 0 / 0 | 0 / 0 |

| 局 | 决策 | 平均 FPS | 1% Low | 帧时间 | 峰值内存 |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 38 | 330.44 | 101.25 | 3.026 ms | 532.1 MiB |
| 2 | 69 | 289.26 | 118.21 | 3.457 ms | 530.4 MiB |
| 3 | 48 | 324.52 | 107.71 | 3.081 ms | 529.2 MiB |
| 4 | 39 | 317.68 | 86.34 | 3.148 ms | 530.0 MiB |
| 5 | 34 | 305.74 | 79.24 | 3.271 ms | 530.8 MiB |
| 6 | 28 | 336.07 | 204.65 | 2.976 ms | 531.0 MiB |
| 7 | 49 | 320.97 | 153.01 | 3.116 ms | 532.1 MiB |
| 8 | 12 | 318.74 | 224.43 | 3.137 ms | 533.0 MiB |
| 9 | 48 | 313.09 | 150.67 | 3.194 ms | 533.3 MiB |
| 10 | 49 | 331.11 | 114.79 | 3.020 ms | 534.5 MiB |

## 修复

- 启用 URP GPU Resident Drawer，并在 Graphics 设置中选择 `BatchRendererGroup Variants = Keep All`，确保 Player 构建保留 URP Lit 的 `DOTS_INSTANCING_ON` 变体。
- 修复 `InstancedParticle.shader` 的 Metal 保留字与 URP `SRPDefaultUnlit` pass 标记，拒绝使用不受支持的 Shader 生成性能结果。
- 将程序运行时临时生成、缺少 DOTS 路径的文字和粒子 Renderer 固定为传统渲染路径；可参与 GPU Driven 的 URP Lit 网格继续使用 GPU Resident Drawer。
- 全息卡牌与场景底板不投射实时阴影，避免 hologram 面板和静态底座产生无收益的 shadow pass。
- 十局批次脚本持续采样 FrameTiming、CPU/GPU 帧时间、FPS、1% Low、Batches、Draw Calls、SetPass、进程 RSS、Unity 内存与对象数量，并在结果文件和完整 Player 日志中复核 Console。

## 复验

```sh
tools/run_t54_performance_macos.sh --build
rg "ERROR:|Shader error|Missing DOTS|wrong cbuffer" docs/validation/t54-player.log
```

最终命令退出码为 0，`passed=true`。证据文件：

- `docs/validation/t54-performance.json`
- `docs/validation/t54-player.log`
- `docs/validation/t54-build.log`
- 原 `docs/validation/t54-metal-hud.png`（已因隐私清理删除）
