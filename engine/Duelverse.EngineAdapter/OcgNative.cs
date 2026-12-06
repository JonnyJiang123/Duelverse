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
