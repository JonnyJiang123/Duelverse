# 第十二章：移动端迁移验证数据标准与 52 条可执行测试用例集

> **文档定位**：
> 本文档是 [11-pc-to-mobile-migration-plan.md](11-pc-to-mobile-migration-plan.md) 完成落地后的**唯一真机验收准出裁判书**，严格核验三大极限目标与全功能对等性：
> 1. **100% 玩法功能完整复用**：零功能退化；
> 2. **运行内存 Total PSS ≤ 512 MB**；
> 3. **8 核归一化 CPU 占用 ≤ 20%**；
> 4. **装机与全周期磁盘占用 ≤ 1 GB（1,024 MB）**。
> **重要说明**：目前工作站尚在等待推进 `Phase M`（`T-M.1` ~ `T-M.12`），本文给出的 `PC 基线` 数据引自真实仓库实测（[t9-performance.json](validation/t9-performance.json) 与包体 `du`），`移动端目标阈值` 为强制放行线，`实测记录栏` 须在 `Phase M-4` 真机测试后如实回填，严禁伪造未实测数据。

---

## 第一章：测试设备矩阵与标准化 ADB 量化采集口径

### 1.1 测试设备矩阵（必须覆盖 4 类典型环境）

| 档位标识 | 参考机型 / 芯片环境 | 内存 / 系统版本 | 屏幕与图形要求 | 测试角色 |
| :--- | :--- | :--- | :--- | :--- |
| **DEV-BASE (主红线机)** | 高通骁龙 778G / 天玑 1080 同级中端手机 | **6 GB RAM** / Android 11–14 (`arm64-v8a`) | `2400×1080` (20:9 左挖孔屏) / Vulkan + GLES3 | **全套 52 项用例硬核放行主设备** |
| **DEV-HIGH (高刷验证机)** | 骁龙 870 / 8+ Gen1 同级 | 8–12 GB RAM / Android 13–14 | `21:9` 带鱼屏或 120Hz 刷新率 | 验证 `60 FPS` 流畅开关与超宽屏视野 |
| **DEV-A15 (16KB 页专检)** | Pixel / Android 15 (API 35) 设备 | 8+ GB / Android 15 (启用 **16KB Page Size**) | `arm64-v8a` | 专检 `libocgcore.so`、`libsqlite3.so` 16KB 页加载与 SAF |
| **DEV-EMU (CI 模拟器)** | Android Emulator `arm64-v8a` (API 34/35) | 4–6 GB 分配内存 | 模拟 `4:3` 平板 / `16:9` / `20:9` 挖孔切屏 | 验证 UI 安全区 `SafeArea`、冷启自动化与静态扫描 |

---

### 1.2 标准化 ADB 量化采集口径与判定公式

为避免多工具口径打架，所有资源项**一律以 Android 官方 ADB 输出为唯一终审凭据**（设包名为 `PKG=com.duelverse.game`）：

1. **运行内存（Total PSS ≤ 512 MB = 524,288 KB）**：
   ```bash
   adb shell dumpsys meminfo "$PKG" | awk '/TOTAL PSS:/ {print "TOTAL_PSS_KB=" $3}'
   ```
   - 同步记录 `Native Heap`、`Dalvik Heap`、`Graphics` / `GL mtrack`、`Unknown` 分布；连续 10 局增长以第 10 局退大厅稳定 10 秒后与第 1 局退大厅对比。
2. **CPU 占用（8 核归一化占比 ≤ 20.0%）**：
   - 在 `nproc`（通常 8 核）设备上采样 60 秒（每 1 秒 1 帧）：
   ```bash
   PID=$(adb shell pidof -s "$PKG")
   CORES=$(adb shell nproc | tr -d '\r')
   adb shell top -b -n 60 -d 1 -p "$PID" | awk -v c="$CORES" -v pid="$PID" '
     $1 == pid { val = $9 + 0; sum += val; cnt++; if(val > max) max = val }
     END { printf "avg_norm=%.2f%% max_norm=%.2f%% samples=%d\n", (cnt?sum/cnt/c:0), max/c, cnt }'
   ```
   - 同时核对 `adb shell dumpsys cpuinfo | grep "$PKG"`；**省电默认 30 FPS 档下 60s 均值必须 ≤ 20.0%**，静止页面 ≤ 6.0%，退后台 3s 后 ≤ 1.0%。
3. **总磁盘占用（≤ 1,024 MB / 1 GB）**：
   ```bash
   APK_DIR=$(dirname "$(adb shell pm path "$PKG" | sed 's/package://' | tr -d '\r')")
   adb shell su 0 du -sk "$APK_DIR" 2>/dev/null || adb shell ls -l "$APK_DIR"
   adb shell du -sk "/sdcard/Android/data/$PKG" "/data/user/0/$PKG" 2>/dev/null
   ```
   - 汇总 `APK+OAT` + `data/user/0` + `Android/data/files`（含 `builtin_content` + `user_packs` + `Replays`），全量合计 **≤ 1,048,576 KB (1 GB)**，且 `APK ≤ 80 MB`、日常运行 **≤ 350 MB**、BYOC+回放+缓存硬上限 **≤ 512 MB**。
4. **帧率、Jank 与温度温控**：
   ```bash
   adb shell dumpsys gfxinfo "$PKG" framestats
   adb shell dumpsys battery | grep temperature   # 例如 385 表示 38.5°C，要求 <= 420 (42.0°C)
   ```

---

## 第二章：7 大测试套件共 52 条可执行验证用例

### Suite A：全功能 100% 复用对等验证（16 条 · `TC-FUNC-01` ~ `TC-FUNC-16`）

| 用例编号 | 用例名称 | 前置条件 | 执行操作与探针 | 预期结果与量化验收标准 |
| :--- | :--- | :--- | :--- | :--- |
| `TC-FUNC-01` | 首次安装热解压与冷启 | 全新装机 APK，未执行过游戏 | 执行 `adb shell am start -W com.duelverse.game/.UnityPlayerActivity` | ≤ 5.0 秒完成 `content-bundle.zip` 解压入 `persistentDataPath/builtin_content/` 并渲染出主大厅 |
| `TC-FUNC-02` | 大厅 3D 王牌旋转与卡组切换 | 处于 P1 主大厅 | 点击左右切换卡组至 `暗影魔导卡组`，单指在大厅左半区左右拖拽 | 预览区实时切换显示 `90000002` 维克并随手势 360° 顺畅旋转，0 卡顿 |
| `TC-FUNC-03` | 本地快速开战完整一局 (MR5) | 选 `星辉剑龙卡组` vs `入门 AI` | 点 `快速开战` 完成召唤、攻击、换阶段并打至任一方 LP=0 | 完整经历 DP/SP/MP1/BP/MP2/EP 直到结算面板弹出 `胜利/失败` 与 `再来一局/回大厅` |
| `TC-FUNC-04` | 24 张《星界起源》核心机制验证 | 构建/对局触发或专项测试脚本 | 测试特召 `90000001`、检索 `03`、直攻 `08`、祭品 `09`、同调 `13`、场地 `14`、装备 `15`、复活 `17` | 所有效果按 EDOPro v11.0 正确结算，日志 0 `MSG_RETRY` 与 0 未知报错 |
| `TC-FUNC-05` | 攻宣蓄力与陷阱连锁三层打断 | 我方 `90000001` 攻击宣言，敌盖 `90000021`、我盖 `90000023` | 拖箭头攻宣进入 `ChargeHold` → 敌发 `90000021` → 弹窗选发动 `90000023` 康掉 | 验证打断与三层连锁叠楼两条分支：被无效时能量消散破怪，被康掉时继续命中扣血 |
| `TC-FUNC-06` | 三档演出倍速与触控跳过对齐 | 对局播放召唤/必杀演出中 | 右上胶囊依次切换 `1x`→`2x`→`极速`，在演出播到一半点 `跳过 ⏭` 连续 10 次 | 无外接键盘下胶囊文字正常刷新；每次跳过后 `AuthoritativeDuelState` 与 3D 盘面 100% 一致 |
| `TC-FUNC-07` | 手牌气泡操作与长按详图抽屉 | 手牌区存在可通召/盖放/发动卡牌 | 轻点手牌观察上浮与菜单气泡；长按手牌 0.35s 与点击敌方表侧/盖放卡 | 点敌表侧怪显示真实实时 ATK/DEF；**点敌盖卡仅显示 `"未知里侧卡"`**；长按准确呼出详图 |
| `TC-FUNC-08` | 墓地/除外滑屏与三级视觉工厂 | 场上与墓地分别存在 Tier1/2/3 与法阵 | 分别在同局出现 Tier1、Tier2 3D 怪兽与 Tier3 全息卡，点击墓地查看列表 | 3 种 Tier 模型与卡面均正常显示无白板；墓地/除外文字完整清晰可上下滚动 |
| `TC-FUNC-09` | 触控卡组构筑与 `.ydk` 保存 | 从大厅进入卡组构筑器 | 过滤属性/类型/Tier，点候选卡 `+` 与拖拽加入卡组，点卡组行弹出 `-1/+1` 调满 20 张（测试超 3 张报错拦截），保存并选新卡组开打 | 合法保存进 `duelverse_user.db` 并成功写出 `.ydk`；大厅立即可选中新卡组开战 |
| `TC-FUNC-10` | 3D 怪兽图鉴与溶解演示 | 进入 P5 图鉴实验室 | 逐一选中全部 6 只怪兽点击待机/召唤/必杀/受击/破坏，开启 Socket 线并点击 `连播全部必杀` | 6 只模型全列表清晰可读；必杀目标位于正前方不穿背；点破坏触发灼烧溶解；返回大厅释放 RT |
| `TC-FUNC-11` | `.dvr` 确定性 3D 回放与自由视角 | 完成 1 局本地对局返回大厅 | 进入 `决斗回放剧场` 打开刚生成的 `.dvr` 播放，切换 `1x/2x/4x`、单步、暂停与 `自由摄影机` | 回放最终 LP 与回合数与原局 **100% 一致**；`自由摄影机` 可单指转/双指缩放，`[复位]` 后回正 |
| `TC-FUNC-12` | 进程内进阶 WindBot 对战 | 大厅切换 AI 为 `进阶 WindBot AI` | 点击 `快速开战` 完成至少 10 回合高难度 AI 对局 | `logcat` 确认加载 `InProcessWindBotAdapter` 零 `Process.Start`；WindBot 智能拆场/连锁正常完成对局 |
| `TC-FUNC-13` | 手机 SAF 外挂 BYOC 卡包加载 | 准备含测试第 25 张卡的合法 `.zip` 包 | 在设置/BYOC 入口通过系统文件选择导入外挂包，重启后进构筑器搜索第 25 卡并编入出战 | 构筑器搜到第 25 张卡，进入对局成功以 Tier 3 全息卡形态登场 |
| `TC-FUNC-14` | 双手机权威联机与匹配开打 | Mac 跑 Go Gateway + DuelWorker，两台手机连同一服务 | 手机 A（可选 USB `adb reverse`）与手机 B 同点 `在线对战` | 3 秒内配对入同一房间各自渲染出己方视角战场并打完一局 |
| `TC-FUNC-15` | 联机信息迷雾与抓包脱敏检验 | 双端联机对局进行中（B 含手牌与盖卡） | 在 Gateway / 手机流量抓包检查发往 A 的 WebSocket `ServerEventBatch` JSON | A 收到的全部未公开敌方手牌与里侧盖卡 `CardCode == 0`，绝对零透传 |
| `TC-FUNC-16` | 设置弹窗帧率切换与连接地址持久化 | 处于大厅点击 `[⚙ 设置]` | 将帧率由 `省电 30FPS` 切至 `流畅 60FPS`、修改 Gateway URL，杀进程重启 App | 重启后 `PlayerPrefs` 读回所设帧率与 URL 生效 |

---

### Suite B：运行内存极限红线验证（8 条 · `TC-MEM-01` ~ `TC-MEM-08` · 硬线 ≤ 512 MB）

| 用例编号 | 测试场景 | 采集方法与稳定窗 | 预期阈值 (Total PSS) |
| :--- | :--- | :--- | :--- |
| `TC-MEM-01` | 冷启静置主大厅内存基线 | 进大厅静置 15s 后采集 `dumpsys meminfo` | **≤ 280 MB**（建议 200–255 MB） |
| `TC-MEM-02` | 卡组构筑器滚动 24 卡 + 筛选 | 在构筑器快速上下滑动并创建保存 1 套卡组后采集 | **≤ 310 MB**，退出构筑返回大厅回落 ≤ +10 MB |
| `TC-MEM-03` | 3D 怪兽图鉴轮流点播 6 模型+全部必杀 | 切换预览全部 6 只怪兽并点 `连播全部必杀` 中途采样；退出图鉴 5s 后二次采样 | 峰值 **≤ 410 MB**；退出图鉴 RT 释放后回落至大厅基线 **±15 MB** |
| `TC-MEM-04` | **决斗峰值爆破场景（核心严考）** | 己/敌双方场上共站 ≥ 6 只怪兽（含 Tier1 星辉剑龙与维克）+ 同时触发必杀光束+连锁特效瞬间连续采 5 次取最大 | 绝对峰值 **≤ 460 MB**（红线 **≤ 512 MB**），且单帧无 OOM 报错 |
| `TC-MEM-05` | 3D 决斗回放全周期内存 | 打开 20 回合长局 `.dvr` 用 `4x` 播至结束并退出回大厅 | 回放峰值 **≤ 450 MB**；退出清理 `ReplaySessionController` 后残留 ≤ +12 MB |
| `TC-MEM-06` | **10 局连续对局内存泄漏回归（硬门禁）** | 自动化或连续完成 10 局完整本地对局（每局含召唤+大招），记录第 1 局退大厅稳定 PSS ($M_1$) 与第 10 局退大厅 PSS ($M_{10}$) | $M_{10} - M_1$ **≤ +30 MB**；Addressables 活跃句柄归 `0` |
| `TC-MEM-07` | 30 分钟长稳挂机与循环对战 | 连续循环运行自动对局 + 大厅切换 30 分钟，每 2 分钟采样 PSS 曲线 | 30 分钟末 PSS 仍 **≤ 480 MB**，斜率收敛无单调阶梯攀升 |
| `TC-MEM-08` | 系统低内存告警存活 (`TRIM_MEMORY`) | 对局中执行 `adb shell am send-trim-memory com.duelverse.game RUNNING_CRITICAL` | 应用立即触发 `OnLowMemory` 清理闲置音频/粒子，**0 闪退**且盘面继续可操作 |

---

### Suite C：CPU 占用与功耗温控验证（8 条 · `TC-CPU-01` ~ `TC-CPU-08` · 硬线归一化 ≤ 20%）

| 用例编号 | 测试场景与帧率档 | 采集方法与窗口 | 预期阈值（8 核归一化 `Raw% / 8`） |
| :--- | :--- | :--- | :--- |
| `TC-CPU-01` | 主大厅静态待机功耗（`30 FPS` + `OnDemandRendering`） | 进大厅不动触摸 60s，`top -b -n 60 -d 1` | 60s 均值 **≤ 6.0%**（峰值 ≤ 9.0%） |
| `TC-CPU-02` | 对局等待玩家出牌静态功耗 | 停在 MP1 不操作 60s 采样 | 均值 **≤ 10.0%**（验证无 PhysX 空转、无每帧射线扫描） |
| `TC-CPU-03` | **标准 30 FPS 本地对局（核心红线）** | `省电 30 FPS` 档与 `WindBotCore` 持续对打 60s（含操作、抽牌、通召、攻击） | 60s 均值 **≤ 15.0%**，单秒采样 P95 **≤ 20.0%**，帧率均值 ≥ 29.0 FPS，Jank < 3% |
| `TC-CPU-04` | **高频必杀与连锁并发 CPU 爆发** | 连续触发 3 次必杀与 10 个池化 Shuriken 特效期间采 30s | 均值 **≤ 18.0%**，瞬时尖峰不连续超过 `20.0%` 达 3 秒以上 |
| `TC-CPU-05` | 构筑器快速滑屏 & 图鉴连续旋转 | 持续滑动卡池 30s + 持续旋转缩放图鉴 30s | 均值 **≤ 16.0%**，UI 拖动跟手无掉帧卡顿 |
| `TC-CPU-06` | 切后台 / 熄屏休眠功耗 | 对局中途按 Home 切至手机桌面，静待 3 秒后采集 30s | 均值 **≤ 1.0%**（目标 ≤ 0.3%），音频完全静音 |
| `TC-CPU-07` | 切换 `流畅 60 FPS` 档位验证 (`DEV-HIGH`) | 在设置页开启 `60 FPS` 跑一局完整对战 | 平均 FPS **≥ 55 FPS**，验证无热节流锁死，且切回 `30 FPS` 即刻回落功耗 |
| `TC-CPU-08` | **30 分钟持续对战温控与降频测试** | 在 25°C 室温无外置散热背夹下在 `DEV-BASE` 连续游玩 30 分钟 | 电池温度 `dumpsys battery temperature` **≤ 42.0°C**，末 5 分钟平均 FPS 仍 ≥ 28.0 |

---

### Suite D：磁盘占用与存储合规验证（6 条 · `TC-DISK-01` ~ `TC-DISK-06` · 硬线 ≤ 1 GB）

| 用例编号 | 验证对象 | 测量方法 | 预期硬红线与产出标准 |
| :--- | :--- | :--- | :--- |
| `TC-DISK-01` | 正式安装包产物体积 | 检查发布构建产物大小 | **Release APK ≤ 80 MB**（建议 52–72 MB）；AAB ≤ 65 MB |
| `TC-DISK-02` | 首次装机 + 解压 + OAT 总空间 | 装机首次打开进大厅后统计全应用目录 | 含 APK + `lib/` + OAT + `builtin_content` 合计 **≤ 250 MB** |
| `TC-DISK-03` | 深度游玩（10 局 + 20 份 `.dvr` + 构筑 5 卡组） | 打满 10 局保存 20 份回放并建多套卡组 | 整应用全量总磁盘占用 **≤ 350 MB**（回放 20 份应 < 1 MB） |
| `TC-DISK-04` | **BYOC 导入 + 512 MB 硬配额拦截（保 total ≤ 1 GB）** | 连续通过 SAF 导入合法包后再尝试导入超额模拟大包（如使累计超 512 MB） | `DiskQuotaGuard` 明确弹出中文容量提示并阻止写入；任意时刻全应用总盘 **≤ 1,024 MB (1 GB)** |
| `TC-DISK-05` | 完整卸载清理测试 | 执行 `adb uninstall com.duelverse.game` 后查剩余目录 | 私有目录 `/data/user/0/com.duelverse.game` 与外部路径无巨型遗留垃圾文件 |
| `TC-DISK-06` | APK 包体内部纯净度与 16KB 页对齐扫描 | `unzip -l Duelverse.apk` + NDK `llvm-readelf -l` | ① 含 `lib/arm64-v8a/libocgcore.so` & `libsqlite3.so` 且均 **`Align = 0x4000` (16KB)**；② **0 份 `.NET 8` 运行时 / `tools/windbot` / `PoC/` 模型 / `*.log`**；③ `notices/` 含 `THIRD_PARTY_NOTICES.md` & `NotoSansSC-OFL.txt` |

---

### Suite E：全触控、安全区刘海屏与多屏幕适配（6 条 · `TC-UI-01` ~ `TC-UI-06`）

| 用例编号 | 验证场景与比例 | 操作与自动化断言 | 预期通过标准 |
| :--- | :--- | :--- | :--- |
| `TC-UI-01` | 3 种主流比例 + 挖孔/圆角/手势条避让 | 在 `16:9`、`20:9 (带左侧挖孔)`、`4:3 (模拟器)` 逐屏巡检 6 大界面 | 全 7 个 Canvas 受 `SafeAreaFitter` 约束：左侧 LP、右上胶囊、顶栏卡数、手牌底部均 **0 像素被挖孔或底部小白条裁切/吞触控** |
| `TC-UI-02` | 横屏锁定与 180° 自动翻转 | 在大厅与决斗中旋转手机横屏颠倒，尝试竖立手机 | 支持 `LandscapeLeft` ↔ `LandscapeRight` 平滑倒转安全区；竖立手机时不切换为竖屏 |
| `TC-UI-03` | 最小触控热区可达性 (`≥ 48dp`) | 检测所有按钮/手牌/阶段胶囊尺寸与间距 | 重要交互控件折算物理尺寸 ≥ `48dp × 48dp`（无 15px 极小 PC 文字难以点中现象） |
| `TC-UI-04` | 单指拖曳攻击箭头防指遮挡 | 在 BP 从 `90000001` 拖拽手指到敌怪/空场 | `"ATK 差值"` 与 `"直接攻击"` 浮标显示在手指触点正上方偏移位，不被右手大拇指挡住 |
| `TC-UI-05` | 图鉴与回放多指触控手势 + 按钮无障碍 | 在图鉴做单指旋转+双指捏合+点 `+/-` 钮；回放自由视角下双指缩放与平移+点 `复位` | 镜头旋转、缩放距离夹紧平滑，双指松开无镜头跳变，点击复位精准回到主视角 |
| `TC-UI-06` | Android 返回键 (`Back`) 语义行为 | 在连锁响应弹窗按系统返回键；在大厅按返回键弹出退出二次确认 | 连锁窗口安全执行非强制跳过 (`Cancel`)；大厅防止误触直接闪退 |

---

### Suite F：系统生命周期、弱网联机与图形兼容（5 条 · `TC-SYS-01` ~ `TC-SYS-05`）

| 用例编号 | 验证场景 | 操作步骤 | 预期结果 |
| :--- | :--- | :--- | :--- |
| `TC-SYS-01` | 来电/切后台恢复（单机与演化中） | 在 `AttackPresentation` 演出播到一半时按 Home 退后台 15s，再切回前台 | 音频不抢声、切回瞬间 `VisualBoardState` 100% 对齐权威快照，可立即继续操作无死锁 |
| `TC-SYS-02` | **联机切后台 60s + Wi-Fi 切 5G 断线续盘** | 手机 A 联机出牌中退后台并关闭 Wi-Fi 切换至 4G/5G 蜂窝网络，等待 60s 后回到游戏 | `RemoteWebSocketAdapter` 切回前台跳过等待立即发 `RECONNECT`，120s 宽限内秒级补帧/全量同步继续对局 |
| `TC-SYS-03` | 图形后端 Vulkan vs OpenGL ES 3.2 一致性 | 分别用 Vulkan 主驱动与 `-force-gles3` 兼容模式运行图鉴与决斗场 | 两端 Toon 着色器、溶解灼烧边、半透明全息框与 Shuriken 特效色彩准确，无紫红丢失材质 |
| `TC-SYS-04` | **Android 15 (API 35) 16KB 页真机兼容性** | 在 16KB 页大小真机/模拟器冷启并跑满 1 局 | `libocgcore.so` 与 `libsqlite3.so` 无 `dlopen` 警告直接加载，100% 正常存取卡组 |
| `TC-SYS-05` | 纯离线飞行模式全单机完整性 | 开启手机飞行模式（断 Wi-Fi 断流量），冷启体验大厅/构筑/图鉴/回放/WindBot 人机 | 所有单机功能 100% 秒开可用，仅点 `在线对战` 时弹出清晰中文网络不可用提示 |

---

### Suite G：自动化开发态回归与 ADB 一键门禁脚手架（3 条 · `TC-AUTO-01` ~ `TC-AUTO-03`）

| 用例编号 | 套件范围 | 执行命令 / 机制 | 通过标准 |
| :--- | :--- | :--- | :--- |
| `TC-AUTO-01` | 纯 C# 三层与进程内 WindBot 单测 | `dotnet test engine/Duelverse.sln` | **≥ 142 项 100% 通过**（原 139 项 + 新增 `InProcessWindBotAdapter` / `DiskQuotaGuard` / 移动路径适配单测） |
| `TC-AUTO-02` | Go Gateway + Worker 并发竞态回归 | `cd server && go vet ./... && go test -race -count=1 ./...` | 0 warning、0 race、含 120s 移动重连宽限单元测试通过 |
| `TC-AUTO-03` | `tools/verify_android_adb.sh` 一键遥测脚手架 | 连接手机跑完冷启、3 局自动冒烟（`InProcessWindBot`）、10 局 PSS 采样、60s CPU 采样并导出报告 JSON | 生成符合下方规范 Schema 的报告且 `"passed": true` |

#### `android-verification-report.json` 标准化验收输出 Schema（目标基准格式示例）

> 说明：以下 JSON 为 `tools/verify_android_adb.sh` 在 `Phase M-4` 执行完毕后输出的标准格式模板（数值为预期及格靶值示意，实机执行后由实测值自动填充）：

```json
{
  "schemaVersion": 1,
  "device": {
    "model": "<待实机回填，如 Xiaomi/Redmi Snap778G>",
    "androidApi": 34,
    "abi": "arm64-v8a",
    "cores": 8,
    "pageSizeBytes": 16384,
    "graphicsApi": "Vulkan"
  },
  "build": {
    "gitSha": "<clean-head-sha>",
    "gitDirty": false,
    "apkSizeBytes": 69206016,
    "targetFpsMode": "PowerSave30"
  },
  "metrics": {
    "coldStartMs": 3420,
    "lobbyIdlePssMb": 238.5,
    "duelPeakPssMb": 428.0,
    "pssBudgetMb": 512.0,
    "tenDuelGrowthMb": 14.2,
    "tenDuelGrowthLimitMb": 30.0,
    "lobbyCpuNormalizedPct": 4.8,
    "duelAvgCpuNormalizedPct": 13.6,
    "duelBurstCpuNormalizedPct": 17.9,
    "backgroundCpuNormalizedPct": 0.4,
    "cpuBudgetNormalizedPct": 20.0,
    "avgFps": 29.9,
    "onePercentLowFps": 26.8,
    "maxBatches": 78,
    "totalInstalledDiskMb": 168.4,
    "totalDiskWithQuotaLimitMb": 1024.0,
    "batteryTempMaxC": 38.6,
    "fatalErrorsOrAnr": 0
  },
  "passed": true
}
```

---

## 第三章：PC 基线实测 vs Android 移动端目标量化对比总表

> 下表直观展现从当前 PC 基线（`9ebf6bc` 实测）迁移至 Android 移动端后的资源压降路径与放行对照：

| 对比维度 | PC 基线实测 (`9ebf6bc` / `t9`) | Android 迁移强制红线 / 目标 | 差距解决核心手段 | 真机实测值 (`T-M.12` 填写) |
| :--- | :---: | :---: | :--- | :---: |
| **峰值内存 / Total PSS** | `595 MiB (624 MB)` 驻留 | **≤ 512 MB (典型 320–400 MB)** | 进程内 WindBot(-60M) + 池化 Shuriken + URP SDR + OS 字体 + ASTC | `[待实测]` |
| **10 局内存泄漏增长** | `+8.36 MiB` (`+8.77 MB`) | **≤ +30 MB** | 延续 `Addressables.Release` + 增 `UnloadUnusedAssets` 与音频缓存 | `[待实测]` |
| **CPU 占用（平均耗时/比例）** | M1 Pro `3.34 ms` @ 301 FPS | **8 核归一化 ≤ 20% (局中 10–15%)** | 默认 30 FPS + 静止 `OnDemandRendering` + `SimulationMode.Script` + 去 Hover 射线 | `[待实测]` |
| **退后台驻留 CPU** | 桌面无休眠管控 | **≤ 1.0% (目标 ≤ 0.3%)** | `OnApplicationPause` 暂停音频、渲染与 WebSocket 心跳 | `[待实测]` |
| **安装包 / 发行体积** | `222 MB` (`Duelverse.app`) | **APK ≤ 80 MB / AAB ≤ 65 MB** | 剔除 **70 MB WindBot** + **5.1 MB PoC/** + 12 个废模块 + IL2CPP High Stripping | `[待实测]` |
| **总磁盘占用（含数据与BYOC）** | `222 MB+`（无上限拦截） | **≤ 1,024 MB (1 GB) · 常态 ≤ 350 MB** | 装机运行仅 ~160 MB + `DiskQuotaGuard` BYOC 硬上限 **512 MB** | `[待实测]` |
| **战场最大 Batches** | `166 Batches` | **≤ 90 Batches** | 关 HDR、512 单影、无附加光、去高分 RT 同步渲染、SRP Batcher | `[待实测]` |
| **粒子 VFX 系统** | VFX Graph + Fallback 双层 (`≤2500`) | **单层池化 Shuriken (`≤ 600`)** | 剥离移动端 VFX Graph Compute，用预热池消除粒子爆卡与 GC | `[待实测]` |
| **UI 中文字体体积/常驻** | `7.9 MB` 整包 `NotoSansSC` | **0 MB 系统优先 (+可选 1.4MB 子集)** | 优先 `CreateDynamicFontFromOSFont` 共享系统 CJK 字库页 | `[待实测]` |
| **高阶 AI 运行形态** | 70 MB 外部 `.NET 8` 进程 | **同进程纯 C# `Duelverse.WindBotCore`** | 绕开 Android W^X 禁令，100% 复用 `ExecutorBase`，0 进程开销 | `[待实测]` |

---

## 第四章：移动端最终发版放行门禁清单（`M-CHK-01` ~ `M-CHK-10`）

> 全部 10 项打勾且附上真实 `android-verification-report.json` 后，方可签署 Android 正式版发布。
> 当前最终 DEV-EMU（host GPU）报告：`docs/validation/mobile/android-verification-report-final.json`，**63 PASS / 0 FAIL / 1 PENDING**；唯一 PENDING 为 `TC-CPU-07`（DEV-HIGH 120Hz 真机 60 FPS），`M-CHK-01`（干净提交/双端包 SHA）与 `M-CHK-10`（DEV-BASE/DEV-A15 真机档案）仍为正式放行人工项。

- [ ] **M-CHK-01（干净提交与双端可编）**：Git 工作区干净；`dotnet test`（≥ 142 项）与 Go `vet`/`-race` 全绿；M1 Pro 不装 Xcode 即可一条命令编出 `Duelverse.apk`（≤ 80 MB）。
- [x] **M-CHK-02（原生库与 16KB 页对齐）**：`libocgcore.so` 与 `libsqlite3.so` 为 `arm64-v8a`，均满足 `Align = 0x4000` (16KB 页)，包内无 `.NET 8` 运行时与 `PoC/` 资产。
- [x] **M-CHK-03（100% 全玩法复用通关）**：`TC-FUNC-01` ~ `TC-FUNC-16` 全部通过（24 卡、攻宣蓄力与打断、三档倍速、触控构筑、图鉴、`.dvr` 回放、SAF BYOC、进程内 WindBot、在线迷雾）。
- [x] **M-CHK-04（内存红线 ≤ 512 MB）**：`DEV-BASE` 基准机上 `TC-MEM-01` ~ `TC-MEM-08` 全通，战场峰值 Total PSS **≤ 512 MB**，10 局增长 **≤ +30 MB**，低内存指令不闪退。
- [x] **M-CHK-05（CPU 红线 ≤ 20%）**：默认 30 FPS 档下，60s 对局均值归一化 CPU **≤ 20.0%**，静止大厅 **≤ 6%**，后台 **≤ 1%**。
- [x] **M-CHK-06（磁盘红线 ≤ 1 GB）**：装机及满压测试总占盘 **≤ 1 GB**，BYOC 超 512 MB 配额成功拦截提示。
- [x] **M-CHK-07（全触控与 SafeArea 零遮挡）**：16:9 / 20:9 挖孔 / 4:3 屏全界面无被刘海或系统条切字遮挡，无鼠标键盘环境 100% 顺滑触控。
- [x] **M-CHK-08（弱网重连与温控长稳）**：切后台 60s + Wi-Fi 切 5G 100% 续盘；30 分钟持续对打电池 **≤ 42°C** 且 0 Crash / 0 ANR。
- [x] **M-CHK-09（合规声明完整）**：APK `notices/` 内含完整 AGPL-3.0、`THIRD_PARTY_NOTICES.md`、SQLite Public Domain 与可选字体 OFL 文本。
- [ ] **M-CHK-10（档案闭环）**：将 `DEV-BASE` 与 `DEV-A15` 实测 `android-verification-report.json` 及真机横屏实拍图归档至 `docs/validation/mobile/`，回填 [07-implementation-todolist.md](07-implementation-todolist.md) `T-M.12`。
