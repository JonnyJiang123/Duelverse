# 第四章：微观实现（上）— Android NDK 原生编译、IL2CPP P/Invoke、v11.0 协议与数据库

> **写给小白的话**：  
> 这一章是本项目的**"手机端规则发动机装配说明书"**。你不需要精通 C++ 与 Android NDK，只要在自己的 MacBook M1 Pro 上按顺序复制命令与代码，就能：
> 1. 用轻量命令行工具配好 Mac + Unity Android 构建与 `adb` 调试环境（不装 35GB Xcode）；
> 2. 用 Android NDK 把 C++ `edo9300/ygopro-core` 和 Public Domain SQLite 编译成符合 **Android 15 16KB 页对齐**的 **`arm64-v8a` `.so` 双库**；
> 3. 100% 复用既有生产级 P/Invoke 桥接、EDOPro v11.0 解包器与 APK 首启热解压机制；
> 4. 在手机与本地测试跑通全部 24 张原创卡的 SQLite 数据与 Lua 效果脚本！

---

## 4.1 MacBook Pro M1 Pro (16GB + 512GB) Android 开发工具链搭建

### 4.1.1 软件清单与磁盘空间预算（总占用 ≈ 35 GB）

| 工具 / 软件 | 安装方式与精确版本 | 预计占盘 | 为什么这么选（避坑提示） |
| :--- | :--- | :--- | :--- |
| **Xcode 命令行工具** | `xcode-select --install` | ~2.5 GB | **严禁下载 35GB 完整版 Xcode！** 只装命令行工具满足本地编译器与宿主测试即可 |
| **Homebrew & 编译/ADB 工具** | `brew install premake git git-lfs sqlite python@3.12` + `brew install --cask android-platform-tools` | ~1.7 GB | `android-platform-tools` 提供 **`adb`** 真机装包、日志与性能遥测命令 |
| **.NET 8 SDK (`osx-arm64`)** | `brew install --cask dotnet-sdk` | ~0.8 GB | 在 M1 Pro 终端 2 秒跑完 139+ 项纯 C# 回归测试，无需频繁打包进手机验证逻辑 |
| **Unity Hub + Unity 6 LTS** | **Unity `6000.3.30f1` (Apple Silicon)**，勾选 **`Android Build Support (OpenJDK + Android SDK & NDK Tools)`** + 本机 Mac 支持 | ~18.5 GB | **务必通过 Unity Hub 一键勾选安装自带 NDK**，内置版本完全匹配 IL2CPP 编译器与 API Level，免去手动踩路径坑 |
| **VS Code + C# Dev Kit** | Apple Silicon 版 + C# Dev Kit | ~1.2 GB | 轻量低内存占用，适合编辑 Pure C# 与 Unity 脚本 |
| **Blender LTS** | **Blender 4.5 / 5.2 LTS (Apple Silicon)** | ~0.9 GB | 执行移动端低面数 Decimate、双级 LOD 与骨骼检查 CLI 脚本 |
| **代码仓库与 `Library/`** | 本地克隆 `Duelverse` | ~9.5 GB | 放 `/Users/<名>/dev/projects/Duelverse`，绝不放 iCloud 桌面/文稿文件夹 |
| **全套开发工具合计** | — | **≈ 35.1 GB** | 512GB SSD 轻松胜任，远低于爆盘红线 |

### 4.1.2 环境一键自检脚本规范 `tools/check_env_android_macos.sh`

```bash
#!/usr/bin/env bash
set -euo pipefail

export PATH="/opt/homebrew/opt/python@3.12/bin:$HOME/.dotnet:$PATH"
echo "=== Duelverse Android 移动端开发主机自检 (M1 Pro) ==="

failures=0
check() {
  local label="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '✅ %s\n' "$label"; else printf '❌ %s\n' "$label"; failures=$((failures+1)); fi
}

check "macOS Apple Silicon (arm64)" bash -c '[[ "$(uname -s)" == Darwin && "$(uname -m)" == arm64 ]]'
check "Apple Command Line Tools" xcode-select -p
check "Premake5 & Git" bash -c 'premake5 --version && git --version'
check ".NET 8 SDK" bash -c 'dotnet --list-sdks | grep -Eq "^8\\.0\\."'
check "Go" go version
check "Python 3.12 & SQLite3" bash -c 'python3.12 --version && sqlite3 --version'
check "Android ADB (platform-tools)" adb version

# 自动定位 Unity 自带 Android NDK (macOS arm64 host)
UNITY_EDITOR_ROOT="/Applications/Unity/Hub/Editor/6000.3.30f1"
NDK_DIR="${ANDROID_NDK_ROOT:-$UNITY_EDITOR_ROOT/PlaybackEngines/AndroidPlayer/NDK}"
if [[ -d "$NDK_DIR/toolchains/llvm/prebuilt" ]]; then
  printf '✅ Unity Android NDK 就绪: %s\n' "$NDK_DIR"
else
  printf '❌ 未找到 Unity Android NDK，请在 Unity Hub 中为 6000.3.30f1 勾选 Android Build Support (NDK)\n'
  failures=$((failures+1))
fi

free_kib=$(df -Pk . | awk 'NR==2 {print $4}')
printf '可用磁盘: %.1f GiB\n' "$(awk "BEGIN {print $free_kib / 1048576}")"
(( failures == 0 )) || exit 1
echo "✅ Android 移动端开发与交叉编译环境检查全绿！"
```

---

## 4.2 Android `arm64-v8a` 交叉编译 `libocgcore.so` 与 `libsqlite3.so`（含 16KB 页对齐）

> **为什么手机端必须同时编译 `libocgcore.so` 和 `libsqlite3.so`？**
> 1. Android 无法加载桌面 `.dylib` / `.dll`，C# 中的 `[DllImport("ocgcore")]` 在 Android APK 中自动映射为 `lib/arm64-v8a/libocgcore.so`；
> 2. Android 7.0+ 安全机制禁止 NDK/C# 应用直接加载系统私有的 `/system/lib64/libsqlite3.so`！我们的 `SqliteRepository.cs:79` 与 `DeckRepository.cs:238` 通过 `[DllImport("sqlite3")]` 访问卡牌库和玩家卡组，因此必须随包附带公共领域（Public Domain）源码交叉编译的 **`libsqlite3.so`**；
> 3. **Android 15 兼容红线**：两个 `.so` 在链接时都必须加入 **`-Wl,-z,max-page-size=16384`**，并做 `llvm-strip` 瘦身！

### 4.2.1 编译 Android `libocgcore.so` 脚本规范（`tools/build_ocgcore_android.sh`）

```bash
#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OCGCORE_DIR="$ROOT_DIR/engine/ocgcore"
OUT_DIR="$ROOT_DIR/client/UnityProject/Assets/Plugins/Android/arm64-v8a"
UNITY_NDK="${ANDROID_NDK_ROOT:-/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/NDK}"
TOOLCHAIN="$UNITY_NDK/toolchains/llvm/prebuilt/darwin-x86_64/bin"
[[ -d "$TOOLCHAIN" ]] || TOOLCHAIN="$(find "$UNITY_NDK/toolchains/llvm/prebuilt" -maxdepth 1 -mindepth 1 -type d | head -n 1)/bin"

API=26
CC="$TOOLCHAIN/aarch64-linux-android${API}-clang"
CXX="$TOOLCHAIN/aarch64-linux-android${API}-clang++"
STRIP="$TOOLCHAIN/llvm-strip"
READELF="$TOOLCHAIN/llvm-readelf"

git -C "$ROOT_DIR" submodule update --init --recursive -- engine/ocgcore
grep -Eq '^#define OCG_VERSION_MAJOR 11$' "$OCGCORE_DIR/ocgapi_types.h"

BUILD_TMP="$ROOT_DIR/tools/.build-ocgcore-android-arm64"
rm -rf "$BUILD_TMP" && mkdir -p "$BUILD_TMP" "$OUT_DIR"

# 1. 编译内置 Lua (C99/POSIX, 隐藏多余符号)
LUA_OBJS=()
for src in "$OCGCORE_DIR"/lua/src/*.c; do
  base="$(basename "$src" .c)"
  [[ "$base" == "lua" || "$base" == "luac" ]] && continue
  obj="$BUILD_TMP/lua_${base}.o"
  "$CC" -O2 -fPIC -fvisibility=hidden -DLUA_USE_POSIX -c "$src" -o "$obj"
  LUA_OBJS+=("$obj")
done

# 2. 编译 OCGCore C++17 核心与 RNG
CORE_OBJS=()
for src in "$OCGCORE_DIR"/*.cpp "$OCGCORE_DIR"/RNG/*.cpp; do
  base="$(basename "$src" .cpp)"
  obj="$BUILD_TMP/core_${base}.o"
  EXTRA_FLAG=""
  [[ "$base" == "processor_visit" ]] && EXTRA_FLAG="-fno-exceptions"
  "$CXX" -std=c++17 -O2 -fPIC -fvisibility=hidden -frtti=0 -fno-rtti \
    -DOCGCORE_EXPORT_FUNCTIONS -DNDEBUG $EXTRA_FLAG \
    -I"$OCGCORE_DIR/lua/src" -I"$OCGCORE_DIR" -c "$src" -o "$obj"
  CORE_OBJS+=("$obj")
done

# 3. 静态链接 C++ 运行时并按 Android 15 16KB 页对齐导出 libocgcore.so
OUT_SO="$OUT_DIR/libocgcore.so"
"$CXX" -shared -static-libstdc++ -Wl,-z,max-page-size=16384 -Wl,--gc-sections \
  "${CORE_OBJS[@]}" "${LUA_OBJS[@]}" -lm -o "$OUT_SO"
"$STRIP" --strip-unneeded "$OUT_SO"

echo "=== 验证 arm64 ELF 与 16KB 对齐 ==="
"$READELF" -h "$OUT_SO" | grep -E "Machine:|ELF64"
"$READELF" -l "$OUT_SO" | grep -E "LOAD|0x4000"
ls -lh "$OUT_SO"
```

### 4.2.2 编译 Android `libsqlite3.so` 脚本规范（`tools/build_sqlite_android.sh`）

将 SQLite 3.54.1 amalgamation（`sqlite3.c` / `sqlite3.h`）按相同 NDK 工具链编成线程安全精简共享库：

```bash
"$CC" -shared -O2 -fPIC -fvisibility=hidden \
  -DSQLITE_THREADSAFE=1 -DSQLITE_ENABLE_FTS5=0 -DSQLITE_OMIT_DEPRECATED=1 \
  -Wl,-z,max-page-size=16384 -Wl,--gc-sections \
  third_party/sqlite/amalgamation/sqlite3.c \
  -ldl -lm -o "$OUT_DIR/libsqlite3.so"
"$STRIP" --strip-unneeded "$OUT_DIR/libsqlite3.so"
```

> **开发宿主兼容补充**：在 MacBook M1 Pro 上跑 `dotnet test engine/Duelverse.sln`（2 秒回归 139+ 单元测试）或启动 Unity PlayMode 时，仍同步保留 `tools/build_ocgcore_macos.sh` 生成 `Assets/Plugins/macOS/libocgcore.dylib`（配 `PluginImporter` Inspector 分别锁定 `Android ARM64` 与 `macOS ARM64`），两端共享完全一致的 C# 代码！

---

## 4.3 C# P/Invoke 原生桥接、IL2CPP AOT 与 APK 首启热解压

### 4.3.1 原生结构体与导出函数声明 (`OcgNative.cs` — 100% 跨平台复用)

以下结构体字段类型与内存布局 **100% 逐字节核对自 `edo9300/ygopro-core` `ocgapi.h` v11.0**。由于统一写作 `LibName = "ocgcore"` 且 `CallingConvention = CallingConvention.Cdecl`，Unity 在 Android IL2CPP ARM64 下会自动解析到 `libocgcore.so`，**业务代码零改动**：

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
        public IntPtr setcodes; // uint16_t* (以 0 结尾数组，在 cardReaderDone 释放)
        public uint type;
        public uint level;
        public uint attribute;
        public ulong race;      // v11.0 固定 uint64_t，切勿误写为 uint！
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
        public byte duelist;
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
        // Android 加载 libocgcore.so，macOS 加载 libocgcore.dylib，DllImport 统一填 "ocgcore"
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

### 4.3.2 内存安全会话封装与 Android IL2CPP ARM64 AOT 规范 (`OcgDuelHandle.cs`)

在 Unity Android IL2CPP 下，C++ 回调不支持普通实例方法或动态 JIT 桩代码，因此必须严格保留以下 **IL2CPP AOT 安全范式**：
1. 全部原生回调函数必须是 `static` 并标记 `[AOT.MonoPInvokeCallback(typeof(...))]`（纯 C# 跑 `dotnet test` 时用 `!UNITY_5_3_OR_NEWER` shim 兼容）；
2. 用 `GCHandle.Alloc(this)` 作为 `payload`，在 `Dispose()` 中严格 `GCHandle.Free()`；
3. 静态只读字段持托管 Delegate 引用防 GC 回收引发原生段错误；
4. 在 `OnCardReadDone` 中回收 `setcodes` 临时非托管堆内存，防止长局及 10 局连续压测泄漏，守住 **Total PSS ≤ 512 MB**。

```csharp
using System;
using System.Runtime.InteropServices;

#if !UNITY_5_3_OR_NEWER
namespace AOT
{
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
                    duelist = 0,
                    code = cardCodes[i],
                    con = team,
                    loc = 0x01,
                    seq = (uint)i,
                    pos = 0x08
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
                Marshal.WriteInt16(arrPtr, count * 2, 0);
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

### 4.3.3 Android `jar://` 首启解压与 IL2CPP `link.xml` 保活策略

1. **Android `StreamingAssets` 热解压 (`AndroidContentUnpacker`)**：
   - Android APK 中 `Application.streamingAssetsPath` 不能使用 `File.OpenRead` 或 `sqlite3_open_v2`；
   - 打包脚本 `DuelversePlayerBuilder.Android.cs` 将内置《星界起源》`cards.cdb`、`duelverse.db`、`scripts/`、`presentations/`、`decks/` 与 `shared/ignis/`、`notices/` 打包为 `StreamingAssets/Duelverse/content-bundle.zip`（约 300 KB）并写入版本清单 `content-manifest.json`；
   - Android 启动进入 Lobby 前，`AndroidContentUnpacker` 先核对 `Application.persistentDataPath/builtin_content/content-manifest.json`，仅在首次安装或版本/哈希变化时使用 `UnityWebRequest.Get(...)` 读取 `content-bundle.zip` 到内存并解压入 `builtin_content/`；完成后 `ContentCatalogService.FindContentRoot()` 直接返回 `builtin_content`，后续全部仓储和 Lua 脚本加载 100% 原样复用！
2. **IL2CPP 代码裁剪保护 (`link.xml`)**：
   - 将 Managed Stripping Level 设为 `High` 以压小 APK 与运行内存时，必须在 `link.xml` 中额外保活 `[DataContract]` DTO（如 `CardPackManifest`、`ReplayData`、`OnlineSessionRecord`、演出 JSON 映射类）以及 `Duelverse.WindBotCore` / `OcgNative` 的 P/Invoke 相关类型，避免运行期反序列化 `MissingMethodException`。

---

## 4.4 EDOPro v11.0 消息分帧与二进制协议解包规范（100% 跨平台复用）

### 4.4.1 二进制流结构与安全分帧器 (`OcgMessageFramer.cs`)

```text
[ uint32 msgSize_1 ][ uint8 msgType_1 ][ payload_1 (msgSize_1 - 1 bytes) ]
[ uint32 msgSize_2 ][ uint8 msgType_2 ][ payload_2 (msgSize_2 - 1 bytes) ]
...
```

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

> **⚠️ 重点提示**：在 `edo9300` v11.0 中 `MSG_SELECT_IDLECMD` 列表里的 `sequence` 是 **`uint32`**，但 `MSG_SELECT_BATTLECMD` 里**攻击怪兽列表（Attackable）的 `sequence` 为 `uint8`**（紧跟 `uint8 direct_attackable`），发动效果列表的 `sequence` 才是 `uint32`。

#### A. 16 个核心战局演出通知消息（只读）

| `MsgType` 常量 | 数值 | Payload 关键字段（按小端序 BinaryReader 顺序） | 演出/状态用途 |
| :--- | :---: | :--- | :--- |
| `MSG_START` | `4` | `u8 playerType, u32 startLP0, u32 startLP1, u16 deck0, u16 extra0, u16 deck1, u16 extra1` | 初始化双方血量与卡组总数 |
| `MSG_WIN` | `5` | `u8 player (获胜方 0/1/2平局), u8 reason` | 触发决斗结束结算画面 |
| `MSG_NEW_TURN` | `40` | `u8 player` | 回合数 +1，切换主动回合玩家 |
| `MSG_NEW_PHASE` | `41` | `u16 phase (0x01 DP ~ 0x200 EP)` | 更新阶段指示条高亮并播音效 |
| `MSG_DRAW` | `90` | `u8 player, u32 count, [u32 code, u32 pos] * count` | 从卡组飞牌入手（脱敏对手 `code`） |
| `MSG_MOVE` | `50` | `u32 code, LocInfoDto prev, LocInfoDto next, u32 reason` | 移区/下场/送墓/除外/弹手牌主事件 |
| `MSG_POS_CHANGE` | `53` | `u32 code, u8 con, u8 loc, u8 seq, u8 prevPos, u8 curPos` | 怪兽转攻/转防动画与护盾开关 |
| `MSG_SET` | `54` | `u32 code, LocInfoDto loc` | 盖放伏卡到 3D 决斗盘背面贴地 |
| `MSG_SUMMONING` / `MSG_SPSUMMONING` | `60/62` | `u32 code, LocInfoDto loc` | 触发召唤登场法阵与特写准备 |
| `MSG_SUMMONED` / `MSG_SPSUMMONED` | `61/63` | *(无 payload)* | 怪兽落地待机完成 |
| `MSG_CHAINING` | `70` | `u32 code, LocInfoDto loc, u8 trigCon, u8 trigLoc, u32 trigSeq, u64 desc, u32 chainCount` | 弹出 Chain Link 徽章与发动特效 |
| `MSG_CHAIN_SOLVING` / `MSG_CHAIN_END` | `72/74` | `MSG_CHAIN_SOLVING: u8 chainCount` | 连锁逆序解算 / 收尾 |
| `MSG_CHAIN_NEGATED` / `MSG_CHAIN_DISABLED` | `75/76` | `u8 chainCount` | 播被反击无效粉碎动画 |
| `MSG_ATTACK` | `110` | `LocInfoDto attacker, LocInfoDto target (空靶全0)` | **切入蓄力姿态 `ChargeHold` 等连锁判断** |
| `MSG_ATTACK_DISABLED` | `112` | *(无 payload)* | **立即中断 `ChargeHold` 播能量消散** |
| `MSG_DAMAGE` / `MSG_RECOVER` / `MSG_LPUPDATE` | `91/92/94` | `u8 player, u32 val` | 更新权威 LP 并播放立体数字飞字 |

#### B. 7 个玩家交互响应消息（调用 `OCG_DuelSetResponse` 回答）

| `MsgType` 常量 | 数值 | Payload 关键字段结构 | C# 如何编码 Response 字节数组 |
| :--- | :---: | :--- | :--- |
| `MSG_RETRY` | `1` | *(无 payload)* | 非法输入报警并重发上次合法 Prompt |
| `MSG_SELECT_IDLECMD` | `11` | `u8 player`; `u32 summonCount` / `spCount` (`u32 code, u8 con, u8 loc, u32 seq`); `u32 reposCount` (**`u8 seq`**); `mset`/`sset`; `actCount` (+`u64 desc, u8 mode`); `u8 toBP, u8 toEP, u8 canShuffle` | `int32`: `(idx << 16) | opType`<br/>`0=通召, 1=特召, 2=转表, 3=盖怪, 4=盖魔陷, 5=发动, 6=战阶, 7=结束, 8=洗切` |
| `MSG_SELECT_BATTLECMD` | `10` | `u8 player`; `u32 actCount`; **`u32 atkCount` [`u32 code, u8 con, u8 loc, u8 seq, u8 directAttack`]**; `u8 toMP2, u8 toEP` | `int32`: `(idx << 16) | opType`<br/>`0=发动, 1=攻击宣言, 2=MP2, 3=结束` |
| `MSG_SELECT_CHAIN` | `16` | `u8 player, u8 speCount, u8 forced, u32 hintTiming1, u32 hintTiming2, u32 count` [`u32 code, LocInfoDto loc, u64 desc, u8 mode`] | `int32`: `-1` 放弃连锁；`0..(count-1)` 发动对应项 |
| `MSG_SELECT_CARD` | `15` | `u8 player, u8 cancelable, u32 min, u32 max, u32 count` [`u32 code, LocInfoDto loc`] | 放弃发 `int32(-1)`；否则 `[int32 encodingType=0][uint32 count][uint32 idx...]` |
| `MSG_SELECT_PLACE` / `MSG_SELECT_DISFIELD` | `18/24` | `u8 player, u8 count, u32 fieldMask` (bit=0 可选) | 每格 3 字节 `[u8 con][u8 loc][u8 seq]` |
| `MSG_SELECT_POSITION` | `19` | `u8 player, u32 code, u8 positionsMask` | `int32`: 选中的 `POS_*` 常数 (`0x1` / `0x4`) |
| `MSG_SELECT_EFFECTYN` / `MSG_SELECT_YESNO` | `12/13` | `12`: `u8 player, u32 code, LocInfoDto loc, u64 desc`<br/>`13`: `u8 player, u64 desc` | `int32`: `1` = 是，`0` = 否 |

*(补充：`MSG_SELECT_TRIBUTE(20)` 与 `MSG_SELECT_UNSELECT_CARD(26)` 与上相同，遵循原生协议编码格式。)*

---

## 4.5 数据库完整 DDL、原创卡 Lua 脚本范例与回放规范（100% 跨端复用）

### 4.5.1 数据模型 ER 关系图

```mermaid
erDiagram
    datas ||--|| texts : "id = id (cards.cdb)"
    datas ||--o{ card_asset : "card_id -> 多皮肤"
    monster_template ||--o{ card_asset : "rig_template"
    presentation_template ||--o{ presentation_config : "template_id"
    card_asset ||--o{ presentation_config : "presentation_id"
    deck ||--o{ deck_card : "deck_id"
    duel_record ||--o{ duel_event : "duel_id"
```

### 4.5.2 SQLite 完整 DDL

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
```

#### 2) 客户端扩展业务库 `duelverse.db`（手机沙盒中拷为 `duelverse_user.db`）

```sql
CREATE TABLE IF NOT EXISTS monster_template (
    template_id   TEXT PRIMARY KEY,
    skeleton_path TEXT NOT NULL,
    max_tris      INTEGER NOT NULL DEFAULT 12000, -- 移动端红线上限
    sockets_json  TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS card_asset (
    card_id         INTEGER NOT NULL,
    skin_id         TEXT NOT NULL DEFAULT 'default',
    tier            INTEGER NOT NULL,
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
    section  TEXT NOT NULL,
    card_id  INTEGER NOT NULL,
    quantity INTEGER NOT NULL CHECK(quantity BETWEEN 1 AND 3),
    PRIMARY KEY (deck_id, section, card_id)
);

CREATE TABLE IF NOT EXISTS duel_record (
    duel_id      TEXT PRIMARY KEY,
    created_at   TEXT NOT NULL,
    seed_hex     TEXT NOT NULL,
    winner_team  INTEGER NOT NULL,
    total_turns  INTEGER NOT NULL,
    replay_path  TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS duel_event (
    duel_id     TEXT NOT NULL REFERENCES duel_record(duel_id) ON DELETE CASCADE,
    seq         INTEGER NOT NULL,
    msg_type    INTEGER NOT NULL,
    payload_b64 TEXT NOT NULL,
    PRIMARY KEY (duel_id, seq)
);
```

### 4.5.3 原创卡核心 Lua 效果脚本范例

#### 范例 1：`c90000001.lua`（星辉剑龙 · 阿斯特拉）

```lua
-- 星辉剑龙 · 阿斯特拉 (ID: 90000001)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_SPSUMMON_PROC)
	e1:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e1:SetRange(LOCATION_HAND)
	e1:SetCondition(s.spcon)
	c:RegisterEffect(e1)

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
function s.spfilter(c) return c:IsFaceup() and c:IsRace(RACE_DRAGON) end
function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and chkc:IsControler(1-tp) and chkc:IsSpellTrap() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,Card.IsSpellTrap,tp,0,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then Duel.Destroy(tc,REASON_EFFECT) end
end
```

#### 范例 2：`c90000021.lua`（星界雷击陷阱 — 攻宣打断测试用例）

```lua
-- 星界雷击陷阱 (ID: 90000021)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_ATTACK_ANNOUNCE)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp) return Duel.GetAttacker():IsControler(1-tp) end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local tg=Duel.GetAttacker()
	if chk==0 then return tg:IsOnField() end
	Duel.SetTargetCard(tg)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,tg,1,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetAttacker()
	if tc and tc:IsRelateToEffect(e) and Duel.NegateAttack() then Duel.Destroy(tc,REASON_EFFECT) end
end
```

### 4.5.4 确定性回放文件规范 (`.dvr`)

每局仅占 ~10–30 KB（100 局共 ~3 MB，极省手机存储），记录初始 4×64bit 种子、双方卡组与玩家决策字节流，在 Android `libocgcore.so` 与桌面之间可 100% 交叉确定性复现：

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
