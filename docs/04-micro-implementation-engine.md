# 第四章：微观实现（上）— M1 Pro 环境、OCGCore 编译、P/Invoke 协议与数据库

> **写给小白的话**：
> 这一章是本项目的**"发动机装配说明书"**。你不需要懂 C++ 底层原理，只要按顺序复制每一步命令和代码：
> 1. 在你的 MacBook Pro M1 Pro (16+512) 上配好清爽且不爆盘的工具链；
> 2. 把 C++ 规则裁判 `edo9300/ygopro-core` 编译成苹果芯片原生库 `libocgcore.dylib`；
> 3. 用我们写好的生产级 C# 翻译官代码（P/Invoke）连上它；
> 4. 建好 SQLite 数据库并跑通 24 张原创卡的 Lua 效果脚本！

---

## 4.1 MacBook Pro M1 Pro (16GB + 512GB) 保姆级开发环境搭建

### 4.1.1 软件清单与磁盘空间预算（总占用 ≈ 28 GB）

| 工具 / 软件 | 安装方式与精确版本 | 预计占盘 | 为什么这么选（避坑提示） |
| :--- | :--- | :--- | :--- |
| **Xcode 命令行工具** | `xcode-select --install` | ~2.5 GB | **绝对不要去 App Store 下载 35GB 的完整版 Xcode！** 只装命令行工具自带 Apple `clang++` 和 `make`，足够编译 `ocgcore` |
| **Homebrew & 基础编译套件** | `brew install premake git git-lfs sqlite python@3.12` | ~1.5 GB | `premake` 是编译 `edo9300/ygopro-core` 的专用构建器（它不用 CMake） |
| **.NET 8 SDK (`osx-arm64`)** | `brew install --cask dotnet-sdk` 或官网 ARM64 包 | ~0.8 GB | 用于在终端 1 秒跑完 `Duelverse.Tests` 纯 C# 单元测试，无需每次开 Unity |
| **Unity Hub + Unity 6 LTS** | Unity Hub 选 **Unity 6.0 LTS (`6000.0.x`) 或 6.3 LTS (`6000.3.x`) Silicon 版** | ~11.0 GB | 安装模块仅勾选 **`Mac Build Support (IL2CPP)`** 与文档（暂不勾选 Android/iOS 模块可省 8GB） |
| **VS Code + C# Dev Kit** | 官网下载 Apple Silicon 版 + 装 `C# Dev Kit` 插件 | ~1.2 GB | 比 JetBrains Rider 更省 16GB 统一内存，AI 插件生态极佳 |
| **Blender LTS** | 官网下载 **Blender 4.5 LTS / 5.2 LTS (Apple Silicon)** | ~0.9 GB | 用于本地后台跑 Python 脚本自动化减面、归一化、绑定 Socket 质检 |
| **代码仓库与 Unity `Library/`** | 本地克隆 `Duelverse` 后的工程缓存 | ~10.0 GB | 把 Unity 工程放在本地 SSD（不要放 iCloud 桌面同步文件夹，否则会锁文件崩溃！） |
| **全套开发工具合计** | — | **≈ 27.9 GB** | 512GB 硬盘剩余留出 100GB+ 绰绰有余 |

### 4.1.2 小白终端一键安装步骤（逐行复制执行）

打开 macOS 自带的「终端 (Terminal)」，按顺序运行：

```bash
# 第1步：安装 Apple 轻量级 C++ 编译器（只占2.5GB，弹窗点"安装"即可）
xcode-select --install

# 第2步：如未安装 Homebrew，先安装（国内可自行配置镜像源）
which brew || /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"

# 第3步：安装 Premake5、Git、SQLite、Python 3.12 与 .NET SDK
brew install premake git git-lfs sqlite python@3.12
brew install --cask dotnet-sdk
git lfs install
```

### 4.1.3 16GB 统一内存防卡顿黄金设置
1. **关闭浏览器海量标签页**：运行 Unity Editor（~4.5GB）+ VS Code（~1.5GB）时，将 Chrome/Safari 保持在 5 个标签页以内。
2. **Unity Hub 缓存路径清理**：只保留 1 个 Unity 6 LTS 版本，避免同时装多个编辑器版本吞噬磁盘。
3. **项目目录铁律**：建在 `/Users/<你的用户名>/dev/projects/Duelverse`，**千万不要放在 `~/Desktop` 或 `~/Documents`（若开启了 iCloud 云盘同步会导致 Unity 编译锁死）**。

### 4.1.4 环境一键自检脚本 `tools/check_env_macos.sh`

```bash
#!/usr/bin/env bash
set -euo pipefail

echo "=== Duelverse M1 Pro 开发环境自检 ==="
ARCH=$(uname -m)
echo "[1/6] 硬件架构: $ARCH"
[[ "$ARCH" == "arm64" ]] || { echo "❌ 警告: 当前终端运行在 Rosetta x86_64 下，请关闭终端的 Rosetta 选项!"; exit 1; }

echo "[2/6] Apple Clang 编译器:"
clang++ --version | head -n 1

echo "[3/6] Premake5 版本:"
premake5 --version

echo "[4/6] .NET SDK:"
dotnet --version

echo "[5/6] SQLite3 & Python3:"
sqlite3 --version
python3 --version

echo "[6/6] 检查可用磁盘空间 (建议 >= 40GB):"
df -h / | awk 'NR==2 {print "可用空间: " $4}'

if [ -d "/Applications/Blender.app" ]; then
  /Applications/Blender.app/Contents/MacOS/Blender --version | head -n 1
else
  echo "⚠️ 未在 /Applications 找到 Blender.app（Phase 3 前安装即可）"
fi

echo "✅ 基础环境检查通过！"
```

---

## 4.2 Apple Silicon `arm64` 编译 `libocgcore.dylib` 保姆级脚本

> **为什么需要自己编译？**
> 因为开源仓库只提供 C++ 源码（还带着内置 Lua 源码），而 Unity 只能加载已经编译好的原生二进制库。在 Mac 上，它是一个叫 **`libocgcore.dylib`** 的动态库。

经过我们对 `edo9300/ygopro-core` 的真实 `premake5.lua` 核查：
- 该库通过 Premake5 生成 `gmake2` Makefile；
- 必须带 `--recurse-submodules` 克隆，否则 `lua/` 子目录是空的；
- 动态库 Target 名称为 **`ocgcoreshared`**，在 Release 模式下输出到 `bin/release/libocgcore.dylib`；
- 编译完成后**必须执行 `codesign --force --sign -`**，否则 macOS Gatekeeper 会静默拦截 Unity 加载，抛出 `DllNotFoundException`。

保存以下内容为 `tools/build_ocgcore_macos.sh` 并运行 `chmod +x tools/build_ocgcore_macos.sh && ./tools/build_ocgcore_macos.sh`：

```bash
#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OCGCORE_DIR="$ROOT_DIR/engine/ocgcore"
UNITY_PLUGIN_DIR="$ROOT_DIR/client/UnityProject/Assets/Plugins/macOS"

# 建议锁定一个经过测试通过的 commit，保证长期可重现
UPSTREAM_REPO="https://github.com/edo9300/ygopro-core.git"

echo "=== [1/5] 准备 edo9300/ygopro-core 源码 (含 Lua 子模块) ==="
if [ ! -d "$OCGCORE_DIR/.git" ]; then
  git clone --recurse-submodules "$UPSTREAM_REPO" "$OCGCORE_DIR"
else
  git -C "$OCGCORE_DIR" submodule update --init --recursive
fi

cd "$OCGCORE_DIR"

echo "=== [2/5] 生成 gmake2 构建工程 (Premake5) ==="
premake5 gmake2

echo "=== [3/5] 使用 M1 Pro 全核编译 Release 动态库 ==="
CPU_CORES=$(sysctl -n hw.ncpu)
make -C build ocgcoreshared config=release -j"$CPU_CORES"

DYLIB_PATH="$OCGCORE_DIR/bin/release/libocgcore.dylib"
if [ ! -f "$DYLIB_PATH" ]; then
  echo "❌ 编译失败: 未找到 $DYLIB_PATH"
  exit 1
fi

echo "=== [4/5] 验证 Apple Silicon arm64 架构与 Ad-hoc 签名 ==="
lipo -info "$DYLIB_PATH"
xattr -cr "$DYLIB_PATH" || true
codesign --force --sign - "$DYLIB_PATH"
codesign --verify --verbose "$DYLIB_PATH"

echo "=== [5/5] 部署到 Unity Plugins 与纯 C# 测试输出目录 ==="
mkdir -p "$UNITY_PLUGIN_DIR"
cp -f "$DYLIB_PATH" "$UNITY_PLUGIN_DIR/libocgcore.dylib"

echo "✅ 成功生成并签名: $UNITY_PLUGIN_DIR/libocgcore.dylib"
echo "👉 提示: 首次导入 Unity 后，在 Project 窗口点击 libocgcore.dylib，Inspector 中勾选 Platform: macOS -> CPU: ARM64 -> Apply。"
```

> **Windows 队友交叉补充**：如果在 Windows PC 上开发，运行 `premake5 vs2022` 后用 Visual Studio 2022（或 MSBuild）编译 `ocgcoreshared` (`Release | x64`)，把产出的 `ocgcore.dll` 放到 `Assets/Plugins/Windows/x86_64/ocgcore.dll`。C# 里的 `[DllImport("ocgcore")]` 会由 Unity 自动按平台匹配 `.dylib` 或 `.dll`，**代码无需任何修改！**

---

## 4.3 C# P/Invoke 原生桥接完整生产级代码（100% 对齐 `ocgapi.h` v11.0）

> **小白科普：什么是 P/Invoke？**
> C++ 和 C# 说的是两种"语言"。`[DllImport("ocgcore")]` 就像给 C# 装了一个同声传译耳机，让 Unity 里的 C# 代码能直接把指令塞进 `libocgcore.dylib` 里跑。
> **注意两个苹果芯片致命细节**：
> 1. C++ 回调 C# 的方法必须全部是 `static` 并加上 `[MonoPInvokeCallback]`；
> 2. 必须用 `GCHandle` 锁住当前 C# 会话对象并把指针传给 `payload`，绝对不能让 C# 垃圾回收器在决斗中途把回调委托扫地出门，否则直接闪退 (`SIGSEGV`)！

### 4.3.1 原生结构体与导出函数声明 (`OcgNative.cs`)

以下结构体字段类型与内存顺序 **100% 逐字节核对自 `edo9300/ygopro-core` 仓库 `ocgapi.h` 与 `ocgapi_types.h` (v11.0)**：

```csharp
using System;
using System.Runtime.InteropServices;

namespace Duelverse.EngineAdapter.Native
{
    public enum OcgLogType : int
    {
        Error = 0,
        FromScript = 1,
        ForDebug = 2,
        Undefined = 3
    }

    public enum OcgDuelCreationStatus : int
    {
        Success = 0,
        NoOutput = 1,
        NotCreated = 2,
        NullDataReader = 3,
        NullScriptReader = 4,
        IncompatibleLuaApi = 5,
        NullRngSeed = 6
    }

    public enum OcgDuelStatus : int
    {
        End = 0,
        Awaiting = 1,
        Continue = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OcgCardData
    {
        public uint code;
        public uint alias;
        public IntPtr setcodes; // uint16_t* (以 0 结尾的数组，在 cardReaderDone 释放)
        public uint type;
        public uint level;
        public uint attribute;
        public ulong race;      // 注意：v11.0 是 uint64_t，切勿误写为 uint！
        public int attack;
        public int defense;
        public uint lscale;
        public uint rscale;
        public uint link_marker;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OcgPlayer
    {
        public uint startingLP;
        public uint startingDrawCount;
        public uint drawCountPerTurn;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OcgDataReaderDelegate(IntPtr payload, uint code, IntPtr dataPtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OcgDataReaderDoneDelegate(IntPtr payload, IntPtr dataPtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int OcgScriptReaderDelegate(IntPtr payload, IntPtr duel, [MarshalAs(UnmanagedType.LPStr)] string name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OcgLogHandlerDelegate(IntPtr payload, [MarshalAs(UnmanagedType.LPStr)] string text, int type);

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct OcgDuelOptions
    {
        public fixed ulong seed[4];
        public ulong flags;
        public OcgPlayer team1;
        public OcgPlayer team2;
        public IntPtr cardReader;     // OcgDataReaderDelegate
        public IntPtr payload1;
        public IntPtr scriptReader;   // OcgScriptReaderDelegate
        public IntPtr payload2;
        public IntPtr logHandler;     // OcgLogHandlerDelegate
        public IntPtr payload3;
        public IntPtr cardReaderDone; // OcgDataReaderDoneDelegate
        public IntPtr payload4;
        public byte enableUnsafeLibraries;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OcgNewCardInfo
    {
        public byte team;     // 0 or 1
        public byte duelist;  // original owner index
        public uint code;
        public byte con;
        public uint loc;
        public uint seq;
        public uint pos;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OcgQueryInfo
    {
        public uint flags;
        public byte con;
        public uint loc;
        public uint seq;
        public uint overlay_seq;
    }

    public static class OcgNative
    {
        // macOS 加载 libocgcore.dylib，Windows 加载 ocgcore.dll，DllImport 统一填 "ocgcore"
        private const string LibName = "ocgcore";

        public const ulong DUEL_MODE_MR5 =
            0x800UL | 0x2000UL | 0x4000UL | 0x8000UL | 0x20000UL;

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void OCG_GetVersion(out int major, out int minor);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int OCG_CreateDuel(out IntPtr outDuel, ref OcgDuelOptions options);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void OCG_DestroyDuel(IntPtr duel);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void OCG_DuelNewCard(IntPtr duel, ref OcgNewCardInfo info);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void OCG_StartDuel(IntPtr duel);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int OCG_DuelProcess(IntPtr duel);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr OCG_DuelGetMessage(IntPtr duel, out uint length);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern void OCG_DuelSetResponse(IntPtr duel, byte[] buffer, uint length);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern int OCG_LoadScript(
            IntPtr duel,
            byte[] buffer,
            uint length,
            [MarshalAs(UnmanagedType.LPStr)] string name);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint OCG_DuelQueryCount(IntPtr duel, byte team, uint loc);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr OCG_DuelQueryLocation(IntPtr duel, out uint length, ref OcgQueryInfo info);

        [DllImport(LibName, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr OCG_DuelQueryField(IntPtr duel, out uint length);
    }
}
```

### 4.3.2 内存安全会话封装与 `MonoPInvokeCallback` 跨平台兼容 (`OcgDuelHandle.cs`)

为了让这段纯 C# 代码**既能在命令行 `dotnet test` 中运行，又能在 Unity IL2CPP Apple Silicon 上安全工作**，我们加一段轻量兼容属性定义（不需要引入整个 `UnityEngine.dll`！）：

```csharp
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

#if !UNITY_5_3_OR_NEWER
namespace AOT
{
    // 在非 Unity 环境跑 dotnet test 时提供的轻量兼容特性占位
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MonoPInvokeCallbackAttribute : Attribute
    {
        public MonoPInvokeCallbackAttribute(Type type) { }
    }
}
#endif

namespace Duelverse.EngineAdapter.Native
{
    public interface ICardRepository
    {
        bool TryGetCardData(uint code, out CardRecord record);
        bool TryLoadScriptBytes(string scriptName, out byte[] utf8Bytes);
    }

    public sealed class CardRecord
    {
        public uint Code;
        public uint Alias;
        public ushort[] SetCodes = Array.Empty<ushort>();
        public uint Type;
        public uint Level;
        public uint Attribute;
        public ulong Race;
        public int Attack;
        public int Defense;
        public uint LScale;
        public uint RScale;
        public uint LinkMarker;
    }

    public sealed class OcgDuelHandle : IDisposable
    {
        private IntPtr _duelPtr;
        private GCHandle _selfHandle;
        private readonly ICardRepository _repo;
        private readonly Action<OcgLogType, string> _logger;

        // 必须长期持有 Delegate 引用，防止被 GC 垃圾回收引发原生回调崩溃！
        private static readonly OcgDataReaderDelegate s_cardReader = OnCardRead;
        private static readonly OcgDataReaderDoneDelegate s_cardReaderDone = OnCardReadDone;
        private static readonly OcgScriptReaderDelegate s_scriptReader = OnScriptRead;
        private static readonly OcgLogHandlerDelegate s_logHandler = OnLog;

        public OcgDuelHandle(ICardRepository repo, Action<OcgLogType, string> logger)
        {
            _repo = repo;
            _logger = logger;
            _selfHandle = GCHandle.Alloc(this);
        }

        public unsafe void CreateAndStart(ulong[] seeds4, uint[] team0Main, uint[] team1Main)
        {
            if (seeds4 == null || seeds4.Length != 4 ||
                (seeds4[0] == 0 && seeds4[1] == 0 && seeds4[2] == 0 && seeds4[3] == 0))
                throw new ArgumentException("seed[4] 不可全为 0，否则 OCGCore 会返回 NULL_RNG_SEED");

            var opts = new OcgDuelOptions
            {
                flags = OcgNative.DUEL_MODE_MR5,
                team1 = new OcgPlayer { startingLP = 8000, startingDrawCount = 5, drawCountPerTurn = 1 },
                team2 = new OcgPlayer { startingLP = 8000, startingDrawCount = 5, drawCountPerTurn = 1 },
                cardReader = Marshal.GetFunctionPointerForDelegate(s_cardReader),
                payload1 = GCHandle.ToIntPtr(_selfHandle),
                scriptReader = Marshal.GetFunctionPointerForDelegate(s_scriptReader),
                payload2 = GCHandle.ToIntPtr(_selfHandle),
                logHandler = Marshal.GetFunctionPointerForDelegate(s_logHandler),
                payload3 = GCHandle.ToIntPtr(_selfHandle),
                cardReaderDone = Marshal.GetFunctionPointerForDelegate(s_cardReaderDone),
                payload4 = GCHandle.ToIntPtr(_selfHandle),
                enableUnsafeLibraries = 0
            };

            for (int i = 0; i < 4; i++) opts.seed[i] = seeds4[i];

            int status = OcgNative.OCG_CreateDuel(out _duelPtr, ref opts);
            if (status != (int)OcgDuelCreationStatus.Success || _duelPtr == IntPtr.Zero)
                throw new InvalidOperationException($"OCG_CreateDuel 失败: {(OcgDuelCreationStatus)status}");

            // 在插入任何卡牌前，先加载核心常量与公共辅助 Lua 脚本
            LoadGlobalScript("constant.lua");
            LoadGlobalScript("utility.lua");

            AddDeckCards(0, team0Main);
            AddDeckCards(1, team1Main);
            OcgNative.OCG_StartDuel(_duelPtr);
        }

        private void LoadGlobalScript(string name)
        {
            if (_repo.TryLoadScriptBytes(name, out byte[] bytes))
                OcgNative.OCG_LoadScript(_duelPtr, bytes, (uint)bytes.Length, name);
        }

        private void AddDeckCards(byte team, uint[] cardCodes)
        {
            for (int i = 0; i < cardCodes.Length; i++)
            {
                var info = new OcgNewCardInfo
                {
                    team = team,
                    duelist = 0, // 每队主决斗者的索引均为 0；非零代表队内额外决斗者
                    code = cardCodes[i],
                    con = team,
                    loc = 0x01, // LOCATION_DECK
                    seq = (uint)i,
                    pos = 0x08  // POS_FACEDOWN_DEFENSE
                };
                OcgNative.OCG_DuelNewCard(_duelPtr, ref info);
            }
        }

        public (OcgDuelStatus status, byte[] messageBytes) StepProcess()
        {
            int status = OcgNative.OCG_DuelProcess(_duelPtr);
            IntPtr ptr = OcgNative.OCG_DuelGetMessage(_duelPtr, out uint length);
            byte[] copy = Array.Empty<byte>();
            if (ptr != IntPtr.Zero && length > 0)
            {
                copy = new byte[length];
                // 必须立刻拷贝到托管数组！下次 OCG_DuelProcess 会覆盖原生缓冲区
                Marshal.Copy(ptr, copy, 0, (int)length);
            }
            return ((OcgDuelStatus)status, copy);
        }

        public void SetResponse(byte[] responseBytes)
        {
            OcgNative.OCG_DuelSetResponse(_duelPtr, responseBytes, (uint)responseBytes.Length);
        }

        [AOT.MonoPInvokeCallback(typeof(OcgDataReaderDelegate))]
        private static void OnCardRead(IntPtr payload, uint code, IntPtr dataPtr)
        {
            var self = (OcgDuelHandle)GCHandle.FromIntPtr(payload).Target!;
            if (!self._repo.TryGetCardData(code, out CardRecord rec))
                return;

            var nativeData = new OcgCardData
            {
                code = rec.Code,
                alias = rec.Alias,
                type = rec.Type,
                level = rec.Level,
                attribute = rec.Attribute,
                race = rec.Race,
                attack = rec.Attack,
                defense = rec.Defense,
                lscale = rec.LScale,
                rscale = rec.RScale,
                link_marker = rec.LinkMarker
            };

            if (rec.SetCodes != null && rec.SetCodes.Length > 0)
            {
                int count = rec.SetCodes.Length;
                IntPtr arrPtr = Marshal.AllocHGlobal((count + 1) * sizeof(ushort));
                for (int i = 0; i < count; i++)
                    Marshal.WriteInt16(arrPtr, i * 2, (short)rec.SetCodes[i]);
                Marshal.WriteInt16(arrPtr, count * 2, 0); // 以 0 结尾标记终止
                nativeData.setcodes = arrPtr;
            }

            Marshal.StructureToPtr(nativeData, dataPtr, false);
        }

        [AOT.MonoPInvokeCallback(typeof(OcgDataReaderDoneDelegate))]
        private static void OnCardReadDone(IntPtr payload, IntPtr dataPtr)
        {
            var nativeData = Marshal.PtrToStructure<OcgCardData>(dataPtr);
            if (nativeData.setcodes != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(nativeData.setcodes);
                nativeData.setcodes = IntPtr.Zero;
                Marshal.StructureToPtr(nativeData, dataPtr, false);
            }
        }

        [AOT.MonoPInvokeCallback(typeof(OcgScriptReaderDelegate))]
        private static int OnScriptRead(IntPtr payload, IntPtr duel, string name)
        {
            var self = (OcgDuelHandle)GCHandle.FromIntPtr(payload).Target!;
            if (!self._repo.TryLoadScriptBytes(name, out byte[] bytes))
                return 0;
            return OcgNative.OCG_LoadScript(duel, bytes, (uint)bytes.Length, name);
        }

        [AOT.MonoPInvokeCallback(typeof(OcgLogHandlerDelegate))]
        private static void OnLog(IntPtr payload, string text, int type)
        {
            var self = (OcgDuelHandle)GCHandle.FromIntPtr(payload).Target!;
            self._logger?.Invoke((OcgLogType)type, text);
        }

        public void Dispose()
        {
            if (_duelPtr != IntPtr.Zero)
            {
                OcgNative.OCG_DestroyDuel(_duelPtr);
                _duelPtr = IntPtr.Zero;
            }
            if (_selfHandle.IsAllocated)
                _selfHandle.Free();
        }
    }
}
```

---

## 4.4 EDOPro v11.0 消息分帧与二进制协议解包规范

### 4.4.1 二进制流结构与安全分帧器 (`OcgMessageFramer.cs`)

根据 `edo9300/ygopro-core` `duel.cpp` 的 `generate_buffer()` 实现，每次 `OCG_DuelGetMessage` 吐出的缓冲区格式如下：

```text
[ uint32 msgSize_1 ][ uint8 msgType_1 ][ payload_1 (msgSize_1 - 1 bytes) ]
[ uint32 msgSize_2 ][ uint8 msgType_2 ][ payload_2 (msgSize_2 - 1 bytes) ]
...
```

> **为什么这个设计极其救命？**
> 因为游戏王有超过 70 种 `MSG_*` 消息！在 MVP 阶段你不需要一次全写完——遇到你还没实现的消息类型，只需根据开头 4 字节读出来的 `msgSize`，把读取游标往后跳完这帧，**后面的所有消息完全不受任何错位影响**！

```csharp
using System;
using System.Collections.Generic;
using System.IO;

namespace Duelverse.Protocol
{
    public readonly struct RawOcgFrame
    {
        public readonly byte MsgType;
        public readonly byte[] Payload;

        public RawOcgFrame(byte msgType, byte[] payload)
        {
            MsgType = msgType;
            Payload = payload;
        }
    }

    public readonly struct LocInfoDto
    {
        public readonly byte Controller;
        public readonly byte Location;
        public readonly uint Sequence;
        public readonly uint Position;

        public LocInfoDto(byte controller, byte location, uint sequence, uint position)
        {
            Controller = controller;
            Location = location;
            Sequence = sequence;
            Position = position;
        }
    }

    public static class OcgMessageFramer
    {
        public static List<RawOcgFrame> ParseFrames(byte[] buffer)
        {
            var result = new List<RawOcgFrame>();
            if (buffer == null || buffer.Length == 0) return result;

            using var ms = new MemoryStream(buffer);
            using var reader = new BinaryReader(ms);

            while (ms.Position + 4 <= ms.Length)
            {
                uint frameSize = reader.ReadUInt32();
                if (frameSize == 0 || ms.Position + frameSize > ms.Length)
                    throw new InvalidDataException($"异常消息帧长度: {frameSize}");

                byte msgType = reader.ReadByte();
                byte[] payload = reader.ReadBytes((int)frameSize - 1);
                result.Add(new RawOcgFrame(msgType, payload));
            }
            return result;
        }

        // edo9300 v11.0 通用 loc_info 固定占 10 字节！
        public static LocInfoDto ReadLocInfo(BinaryReader r)
        {
            byte con = r.ReadByte();
            byte loc = r.ReadByte();
            uint seq = r.ReadUInt32();
            uint pos = r.ReadUInt32();
            return new LocInfoDto(con, loc, seq, pos);
        }
    }
}
```

### 4.4.2 MVP 必备 16 个事件消息 & 7 个交互询问消息对照表

> **⚠️ 重点排雷提示**：对比源码 `playerop.cpp`，在 v11.0 中 `MSG_SELECT_IDLECMD` 列表里的 `sequence` 是 **`uint32`**，但 `MSG_SELECT_BATTLECMD` 里**攻击怪兽列表（Attackable）的 `sequence` 依然是 `uint8`**（紧跟 `uint8 direct_attackable`），而发动效果列表里的 `sequence` 却是 `uint32`！写解析代码时千万注意逐字段对照下表！

#### A. 16 个核心战局演出通知消息（只读）

| `MsgType` 常量 | 数值 | Payload 关键字段（按小端序 BinaryReader 顺序） | 演出/状态用途 |
| :--- | :---: | :--- | :--- |
| `MSG_START` | `4` | `u8 playerType, u32 startLP0, u32 startLP1, u16 deck0, u16 extra0, u16 deck1, u16 extra1` | 初始化双方血量与卡组总数 |
| `MSG_WIN` | `5` | `u8 player (获胜方 0/1/2平局), u8 reason` | 触发决斗结束结算画面 |
| `MSG_NEW_TURN` | `40` | `u8 player` | 回合数 +1，切换主动回合玩家标识 |
| `MSG_NEW_PHASE` | `41` | `u16 phase (0x01 DP ~ 0x200 EP)` | 更新阶段指示条高亮并播转阶段音效 |
| `MSG_DRAW` | `90` | `u8 player, u32 count, [u32 code, u32 pos] * count` | 从卡组飞牌入手机制（脱敏对对手隐藏 `code`） |
| `MSG_MOVE` | `50` | `u32 code, LocInfoDto prev, LocInfoDto next, u32 reason` | 任何移区（下场/送墓/除外/弹回手牌）主事件 |
| `MSG_POS_CHANGE` | `53` | `u32 code, u8 con, u8 loc, u8 seq, u8 prevPos, u8 curPos` | 怪兽转攻/转防动画与护盾开关 |
| `MSG_SET` | `54` | `u32 code, LocInfoDto loc` | 盖放伏卡到 3D 决斗盘背面贴地 |
| `MSG_SUMMONING` / `MSG_SPSUMMONING` | `60/62` | `u32 code, LocInfoDto loc` | 触发召唤登场法阵与特写准备 |
| `MSG_SUMMONED` / `MSG_SPSUMMONED` | `61/63` | *(无 payload)* | 怪兽落地待机完成 |
| `MSG_CHAINING` | `70` | `u32 code, LocInfoDto loc, u8 trigCon, u8 trigLoc, u32 trigSeq, u64 desc, u32 chainCount` | 弹出 Chain Link 徽章与发动特效（并触发攻宣暂停判断） |
| `MSG_CHAIN_SOLVING` / `MSG_CHAIN_END` | `72/74` | `MSG_CHAIN_SOLVING: u8 chainCount` | 连锁逆序解算提示 / 整条连锁链收尾 |
| `MSG_CHAIN_NEGATED` / `MSG_CHAIN_DISABLED` | `75/76` | `u8 chainCount` | 播被反击无效粉碎动画 |
| `MSG_ATTACK` | `110` | `LocInfoDto attacker, LocInfoDto target (空靶全0)` | **核心触发：切入蓄力姿态 `ChargeHold` 等连锁判断** |
| `MSG_ATTACK_DISABLED` | `112` | *(无 payload)* | **核心触发：立即中断 `ChargeHold` 播能量消散** |
| `MSG_DAMAGE` / `MSG_RECOVER` / `MSG_LPUPDATE` | `91/92/94` | `u8 player, u32 val` | 更新权威 LP 并播放红色/绿色立体数字飞字 |

#### B. 7 个玩家交互响应消息（必须调用 `OCG_DuelSetResponse` 回答）

| `MsgType` 常量 | 数值 | Payload 关键字段结构 | C# 如何编码 Response 字节数组 |
| :--- | :---: | :--- | :--- |
| `MSG_RETRY` | `1` | *(无 payload)* | 上次输入非法！打 Error 日志并重新显示上次 Prompt（防止死循环） |
| `MSG_SELECT_IDLECMD` | `11` | `u8 player`; `u32 summonCount` [u32 code, u8 con, u8 loc, u32 seq]; `u32 spCount` [同前]; `u32 reposCount` [u32 code, u8 con, u8 loc, **u8 seq**]; `u32 msetCount` [u32 code, u8 con, u8 loc, u32 seq]; `u32 ssetCount` [同 mset]; `u32 actCount` [同 mset + `u64 desc` + `u8 mode`]; `u8 toBP, u8 toEP, u8 canShuffle` | 发送 4 字节 `int32`: `(idx << 16) | opType`<br/>opType: `0=通召, 1=特召, 2=转表, 3=盖怪, 4=盖魔陷, 5=发动, 6=进战阶, 7=进结束, 8=洗切` |
| `MSG_SELECT_BATTLECMD` | `10` | `u8 player`; `u32 actCount` [u32 code, u8 con, u8 loc, u32 seq, u64 desc, u8 mode]; **`u32 atkCount` [u32 code, u8 con, u8 loc, `u8 seq`, `u8 directAttack`]**; `u8 toMP2, u8 toEP` | 发送 4 字节 `int32`: `(idx << 16) | opType`<br/>opType: `0=发动, 1=攻击宣言, 2=进MP2, 3=进结束` |
| `MSG_SELECT_CHAIN` | `16` | `u8 player, u8 speCount, u8 forced, u32 hintTiming1, u32 hintTiming2, u32 count` [u32 code, LocInfoDto loc, u64 desc, u8 mode] | 发送 4 字节 `int32`: `-1` 代表放弃连锁；`0..(count-1)` 代表发动对应项 |
| `MSG_SELECT_CARD` | `15` | `u8 player, u8 cancelable, u32 min, u32 max, u32 count` [u32 code, LocInfoDto loc] | 放弃发 `int32(-1)`；否则发 `[int32 encodingType = 0][uint32 selectedCount][uint32 idx0][uint32 idx1]...` |
| `MSG_SELECT_PLACE` / `MSG_SELECT_DISFIELD` | `18/24` | `u8 player, u8 count, u32 fieldMask` (bit=0 可选，bit=1 不可选！) | 每选中 1 格发 3 字节：`[u8 con][u8 loc][u8 seq]`（多格连续写入） |
| `MSG_SELECT_POSITION` | `19` | `u8 player, u32 code, u8 positionsMask` | 发送 4 字节 `int32`: 选中的 `POS_*` 常数（如 `0x1` 表侧攻击 / `0x4` 表侧守备） |
| `MSG_SELECT_EFFECTYN` / `MSG_SELECT_YESNO` | `12/13` | `12`: `u8 player, u32 code, LocInfoDto loc, u64 desc`<br/>`13`: `u8 player, u64 desc` | 发送 4 字节 `int32`: `1` = 是，`0` = 否 |

*(补充提示：对于 `MSG_SELECT_TRIBUTE(20)` 与 `MSG_SELECT_UNSELECT_CARD(26)`，其中 `MSG_SELECT_TRIBUTE` 候选项为 `u32 code, u8 con, u8 loc, u32 seq, u8 releaseValue`；`MSG_SELECT_UNSELECT_CARD` 使用不同的候选列表结构。祭品选择采用上述 `[int32 encodingType = 0][uint32 count][uint32 idx...]` 格式回答。)*

---

## 4.5 数据库完整 DDL、原创卡 Lua 脚本范例与回放规范

### 4.5.1 数据模型 ER 关系图

```mermaid
erDiagram
    datas ||--|| texts : "id = id (标准规则兼容库 cards.cdb)"
    datas ||--o{ card_asset : "card_id -> 多皮肤"
    monster_template ||--o{ card_asset : "rig_template"
    presentation_template ||--o{ presentation_config : "template_id"
    card_asset ||--o{ presentation_config : "presentation_id"
    deck ||--o{ deck_card : "deck_id"
    duel_record ||--o{ duel_event : "duel_id"
```

### 4.5.2 SQLite 完整可执行 DDL

#### 1) 标准规则兼容库 `content/packs/astral_genesis/cards.cdb`

```sql
PRAGMA foreign_keys = ON;

CREATE TABLE IF NOT EXISTS datas (
    id        INTEGER PRIMARY KEY,
    ot        INTEGER NOT NULL DEFAULT 3,
    alias     INTEGER NOT NULL DEFAULT 0,
    setcode   INTEGER NOT NULL DEFAULT 0,
    type      INTEGER NOT NULL,
    atk       INTEGER NOT NULL DEFAULT 0,
    def       INTEGER NOT NULL DEFAULT 0,
    level     INTEGER NOT NULL DEFAULT 0,
    race      INTEGER NOT NULL DEFAULT 0,
    attribute INTEGER NOT NULL DEFAULT 0,
    category  INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS texts (
    id    INTEGER PRIMARY KEY,
    name  TEXT NOT NULL,
    desc  TEXT NOT NULL,
    str1  TEXT NOT NULL DEFAULT '',
    str2  TEXT NOT NULL DEFAULT '',
    str3  TEXT NOT NULL DEFAULT '',
    str4  TEXT NOT NULL DEFAULT '',
    str5  TEXT NOT NULL DEFAULT '',
    str6  TEXT NOT NULL DEFAULT '',
    str7  TEXT NOT NULL DEFAULT '',
    str8  TEXT NOT NULL DEFAULT '',
    str9  TEXT NOT NULL DEFAULT '',
    str10 TEXT NOT NULL DEFAULT '',
    str11 TEXT NOT NULL DEFAULT '',
    str12 TEXT NOT NULL DEFAULT '',
    str13 TEXT NOT NULL DEFAULT '',
    str14 TEXT NOT NULL DEFAULT '',
    str15 TEXT NOT NULL DEFAULT '',
    str16 TEXT NOT NULL DEFAULT ''
);

-- 插入王牌怪兽 90000001 示例（注意 str1..str16 绝不能是 NULL）
INSERT OR REPLACE INTO datas (id, ot, alias, setcode, type, atk, def, level, race, attribute, category)
VALUES (90000001, 3, 0, 0, 33, 2500, 2000, 7, 8192, 16, 262145); -- TYPE_MONSTER|TYPE_EFFECT(33), RACE_DRAGON(8192), ATTRIBUTE_LIGHT(16)

INSERT OR REPLACE INTO texts (id, name, desc, str1, str2)
VALUES (
    90000001,
    '星辉剑龙 · 阿斯特拉',
    '①：自己场上有龙族怪兽存在的场合，这张卡可以从手卡特殊召唤。②：1回合1次，以对方场上1张魔法·陷阱卡为对象才能发动。那张卡破坏。',
    '从手卡特殊召唤星辉剑龙',
    '破坏对方1张魔法·陷阱卡'
);
```

#### 2) 客户端扩展业务库 `duelverse.db`

```sql
CREATE TABLE IF NOT EXISTS monster_template (
    template_id   TEXT PRIMARY KEY,          -- 'winged_dragon' | 'humanoid' | 'quadruped' ...
    skeleton_path TEXT NOT NULL,
    max_tris      INTEGER NOT NULL DEFAULT 25000,
    sockets_json  TEXT NOT NULL              -- ["Socket_Root","Socket_Chest","Socket_Mouth","Socket_Hit"]
);

CREATE TABLE IF NOT EXISTS card_asset (
    card_id         INTEGER NOT NULL,
    skin_id         TEXT NOT NULL DEFAULT 'default',
    tier            INTEGER NOT NULL,        -- 1=英雄级3D, 2=模板级3D, 3=全息卡
    rig_template    TEXT REFERENCES monster_template(template_id),
    addressable_key TEXT NOT NULL,
    presentation_id TEXT NOT NULL,
    PRIMARY KEY (card_id, skin_id)
);

CREATE TABLE IF NOT EXISTS presentation_template (
    template_id TEXT PRIMARY KEY,
    json_path   TEXT NOT NULL,
    duration_s  REAL NOT NULL
);

CREATE TABLE IF NOT EXISTS presentation_config (
    presentation_id TEXT PRIMARY KEY,
    card_id         INTEGER NOT NULL,
    template_id     TEXT REFERENCES presentation_template(template_id),
    override_json   TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS deck (
    deck_id    TEXT PRIMARY KEY,
    name       TEXT NOT NULL,
    format     TEXT NOT NULL DEFAULT 'MR5',
    updated_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS deck_card (
    deck_id  TEXT NOT NULL REFERENCES deck(deck_id) ON DELETE CASCADE,
    section  TEXT NOT NULL,                  -- 'MAIN' | 'EXTRA' | 'SIDE'
    card_id  INTEGER NOT NULL,
    quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 3),
    PRIMARY KEY (deck_id, section, card_id)
);

CREATE TABLE IF NOT EXISTS duel_record (
    duel_id      TEXT PRIMARY KEY,
    created_at   TEXT NOT NULL,
    seed_hex     TEXT NOT NULL,              -- 4x64bit RNG 种子
    winner_team  INTEGER NOT NULL,
    total_turns  INTEGER NOT NULL,
    replay_path  TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS duel_event (
    duel_id    TEXT NOT NULL REFERENCES duel_record(duel_id) ON DELETE CASCADE,
    seq        INTEGER NOT NULL,
    msg_type   INTEGER NOT NULL,
    payload_b64 TEXT NOT NULL,
    PRIMARY KEY (duel_id, seq)
);
```

### 4.5.3 原创卡完整 Lua 效果脚本范例（可直接跑通）

> **文件名约定**：卡号 `90000001` 对应 `content/packs/astral_genesis/scripts/c90000001.lua`。
> 如果需要从卡组/场上调用辅助函数，请同时把 `ProjectIgnis/CardScripts` 中的 `constant.lua` 与 `utility.lua` 放入公共脚本目录。

#### 范例 1：`c90000001.lua`（星辉剑龙 · 阿斯特拉 — 手牌特召 + 起动破坏魔陷）

```lua
-- 星辉剑龙 · 阿斯特拉 (ID: 90000001)
local s,id=GetID()
function s.initial_effect(c)
	-- 效果①：自己场上有龙族怪兽存在时，可以从手卡特殊召唤
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	c:RegisterEffect(e1)

	-- 效果②：1回合1次，取对方场上1张魔法/陷阱卡为对象破坏
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
end

-- 条件检查：自己怪兽区存在表侧表示的龙族怪兽
function s.spfilter(c)
	return c:IsFaceup() and c:IsRace(RACE_DRAGON)
end
function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_MZONE,0,1,nil)
end

-- 起动效果目标选择：对方魔陷区至少有1张卡
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and chkc:IsControler(1-tp) and chkc:IsSpellTrap() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end

-- 效果结算：破坏选中的对象卡
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then
		Duel.Destroy(tc,REASON_EFFECT)
	end
end
```

#### 范例 2：`c90000021.lua`（星界雷击陷阱 — 攻宣无效并破坏，验证演出中断核心卡！）

```lua
-- 星界雷击陷阱 (ID: 90000021)
local s,id=GetID()
function s.initial_effect(c)
	-- 对手怪兽攻击宣言时发动：那次攻击无效，并破坏那只攻击怪兽
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_ATTACK_ANNOUNCE)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

-- 仅当对方玩家控制攻击怪兽时允许发动
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local tg=Duel.GetAttacker()
	if chk==0 then return tg:IsOnField() end
	Duel.SetTargetCard(tg)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,tg,1,0,0)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetAttacker()
	if tc and tc:IsRelateToEffect(e) and Duel.NegateAttack() then
		Duel.Destroy(tc,REASON_EFFECT)
	end
end
```

### 4.5.4 确定性回放文件规范 (`.dvr`)

> **为什么回放文件只需要几十 KB，不需要录视频？**
> 因为只要记住开局时的**4 个 64-bit 随机种子（Seed）**、**双方初始卡组**和**玩家每一步按了什么按钮（Response 字节流）**，用完全相同的 `libocgcore.dylib` 重新跑一遍，每一回合抽什么牌、打多少血都会 **100% 毫厘不差地重现**！

```json
{
  "schemaVersion": 1,
  "engineVersion": "ocgcore-11.0",
  "duelFlags": 212992,
  "seeds": [
    "0x9A8B7C6D5E4F3011",
    "0x1122334455667788",
    "0xAABBCCDDEEFF0099",
    "0x5566778899AABBCC"
  ],
  "team0": {
    "startingLP": 8000,
    "mainDeck": [90000001, 90000003, 90000007, 90000015, 90000021],
    "extraDeck": [90000013]
  },
  "team1": {
    "startingLP": 8000,
    "mainDeck": [90000002, 90000005, 90000006, 90000018, 90000022],
    "extraDeck": []
  },
  "responses": [
    { "step": 1, "team": 0, "msgType": 11, "b64": "AAAAQA==" },
    { "step": 2, "team": 1, "msgType": 16, "b64": "/////w==" }
  ]
}
```
