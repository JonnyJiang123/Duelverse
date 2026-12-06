# T-3.5：光／暗通用粒子效果

五种效果为 SummonCircle、ChargeOrb、EnergyBeam、ImpactBurst、NegationSparks，均提供 Light 和 Dark。`DuelVfx.Create(kind, element, parent)` 优先使用 `Resources/DuelVfx` 中的 VFX Graph；不支持计算着色器、无图资源或显式指定 `forceFallback: true` 时使用 Shuriken。光束沿对象本地 +Z 方向，循环效果由调用方停止或销毁；`DuelVfx.Stop(effect, true)` 可清除粒子。

每张 GPU 图的粒子容量为 512；每套 Shuriken 的两个粒子系统总容量为 440–730，均低于每效果 2500 的上限。GPU 图由项目编辑器构建器从基本节点生成；粒子外观为程序生成的起步效果，后续可迭代美术表现。

验证：Unity 6000.3.30f1、Apple M1 Pro 16 GB、Metal；分别采样十种 GPU 图的可见像素，十种 Shuriken 组合验证发射、容量和清除，PlayMode 内均无 Error/Warning。独立 Development Player 以 1920×1080 渲染目标同时播放 40 个效果，并每 0.75 秒重启爆发型效果；预热后测量约 10 秒，vSync 关闭。GPU 图：589.57 平均应用帧／秒、99 百分位帧时 5.79 ms，589987 个非背景像素，40/40 采样区覆盖；Shuriken：747.05 应用帧／秒、99 百分位帧时 3.59 ms，568013 个非背景像素，40/40 采样区覆盖。两次均无应用警告或错误。这是独立压力场景的应用帧率，并非显示器实际刷新率或完整对局场景的帧率保证。

复验：Unity 命令行 `-duelVfxGraphCheck` 或 `-duelVfxFallbackCheck`；执行编辑器方法 `DuelVfxBenchmarkBuilder.Build` 后运行 `Builds/DuelVfxBenchmark.app/Contents/MacOS/Duelverse`，附加 `-fallback` 测试 Shuriken。结果输出到 player 日志及 `/tmp/duelverse-t35-performance.txt`。
