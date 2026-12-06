# T-3.4：卡通着色与溶解验证

`Assets/Game/Presentation/Duelverse_ToonLit.shadergraph` 是 URP Shader Graph；同目录提供示例材质 `Duelverse_ToonLit.mat`。主光方向用于双色阶明暗，视角与法线用于边缘发光，对象空间三维噪声控制裁剪及灼烧边缘。该起步材质使用自定义双色阶光照，不计算 URP 的实时阴影和附加光照。

材质的 Base Map 和 Base Color 控制原色，Dissolve 控制 0（完整）至 1（完全消失），Edge Width、Noise Scale、Rim Strength 和 Edge Color 控制溶解亮边与轮廓。动画可通过 `MaterialPropertyBlock.SetFloat("_Dissolve", value)` 为单个 Renderer 设置进度，避免修改共享材质。

在 Unity 6000.3.30f1、macOS Metal 中，对 `90000001.prefab` 执行 PlayMode 离屏渲染：溶解 0、0.5、1 分别为 6385、3206、0 个非背景像素；中间状态识别 1663 个灼烧色像素。测试监听 PlayMode 内的错误和警告，未观察到错误或警告。

复验（从仓库根目录；Unity 路径按本机安装位置调整）：

```sh
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath "$PWD/client/UnityProject" -toonShaderCheck \
  -logFile /tmp/duelverse-t34-play.log
```

成功时日志包含 `TOON_RENDER_COUNTS` 和 `TOON_PLAY_CHECK_PASSED`，进程退出码为 0。
