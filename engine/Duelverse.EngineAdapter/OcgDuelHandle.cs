#nullable enable
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Duelverse.EngineAdapter.Native
{
    // Single-threaded: callers must serialize access to a duel and dispose it explicitly.
    public sealed class OcgDuelHandle : IDisposable
    {
        private readonly ICardRepository repository;
        private readonly Action<OcgLogType, string>? logger;
        private readonly OcgDataReaderDelegate cardReader = ReadCard;
        private readonly OcgDataReaderDoneDelegate cardReaderDone = ReadCardDone;
        private readonly OcgScriptReaderDelegate scriptReader = ReadScript;
        private readonly OcgLogHandlerDelegate logHandler = Log;
        private readonly List<(OcgLogType Type, string Text)> pendingLogs = new List<(OcgLogType, string)>();
        private GCHandle selfHandle;
        private IntPtr duel;
        private Exception? callbackError;
        private bool disposed;

        public OcgDuelHandle(ICardRepository repository, Action<OcgLogType, string>? logger = null)
        {
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            this.logger = logger;
            selfHandle = GCHandle.Alloc(this);
        }

        public unsafe void CreateAndStart(ulong[] seeds, uint[] team0, uint[] team1, ulong flags = OcgNative.DUEL_MODE_MR5, uint[]? extra0 = null, uint[]? extra1 = null)
        {
            if (disposed) throw new ObjectDisposedException(nameof(OcgDuelHandle));
            if (duel != IntPtr.Zero) throw new InvalidOperationException("Duel already created.");
            if (seeds == null || seeds.Length != 4 || (seeds[0] | seeds[1] | seeds[2] | seeds[3]) == 0)
                throw new ArgumentException("Exactly four seeds, not all zero, are required.", nameof(seeds));
            if (team0 == null || team1 == null) throw new ArgumentNullException("Decks cannot be null.");
            IntPtr payload = GCHandle.ToIntPtr(selfHandle);
            var options = new OcgDuelOptions
            {
                flags = flags,
                team1 = new OcgPlayer { startingLP = 8000, startingDrawCount = 5, drawCountPerTurn = 1 },
                team2 = new OcgPlayer { startingLP = 8000, startingDrawCount = 5, drawCountPerTurn = 1 },
                cardReader = Marshal.GetFunctionPointerForDelegate(cardReader), payload1 = payload,
                scriptReader = Marshal.GetFunctionPointerForDelegate(scriptReader), payload2 = payload,
                logHandler = Marshal.GetFunctionPointerForDelegate(logHandler), payload3 = payload,
                cardReaderDone = Marshal.GetFunctionPointerForDelegate(cardReaderDone), payload4 = payload
            };
            for (int i = 0; i < 4; i++) options.seed[i] = seeds[i];
            try
            {
                int status = OcgNative.OCG_CreateDuel(out duel, ref options);
                ThrowCallbackError();
                if (status != 0 || duel == IntPtr.Zero)
                    throw new InvalidOperationException($"OCG_CreateDuel failed: {(OcgDuelCreationStatus)status}");
                LoadRequiredScript("constant.lua");
                LoadRequiredScript("utility.lua");
                AddCards(0, team0);
                AddCards(1, team1);
                AddCards(0, extra0 ?? Array.Empty<uint>(), 0x40);
                AddCards(1, extra1 ?? Array.Empty<uint>(), 0x40);
                OcgNative.OCG_StartDuel(duel);
                ThrowCallbackError();
            }
            catch
            {
                if (duel != IntPtr.Zero) { OcgNative.OCG_DestroyDuel(duel); duel = IntPtr.Zero; }
                throw;
            }
        }

        private void LoadRequiredScript(string name)
        {
            if (!repository.TryLoadScriptBytes(name, out var bytes))
                throw new InvalidOperationException($"Missing required script: {name}");
            int result = OcgNative.OCG_LoadScript(duel, bytes, (uint)bytes.Length, name);
            ThrowCallbackError();
            if (result == 0) throw new InvalidOperationException($"Failed to load script: {name}");
        }

        private void AddCards(byte team, uint[] codes, uint location = 1)
        {
            foreach (uint code in codes)
            {
                var info = new OcgNewCardInfo { team = team, duelist = 0, code = code, con = team, loc = location, seq = 0, pos = 8 };
                OcgNative.OCG_DuelNewCard(duel, ref info);
                ThrowCallbackError();
            }
        }

        public (OcgDuelStatus Status, byte[] Messages) StepProcess()
        {
            RequireDuel();
            int status = OcgNative.OCG_DuelProcess(duel);
            ThrowCallbackError();
            IntPtr data = OcgNative.OCG_DuelGetMessage(duel, out uint length);
            if (length > int.MaxValue || (length != 0 && data == IntPtr.Zero)) throw new InvalidOperationException("Invalid native message buffer.");
            var bytes = new byte[(int)length];
            if (length != 0) Marshal.Copy(data, bytes, 0, bytes.Length);
            return ((OcgDuelStatus)status, bytes);
        }

        internal IntPtr QueryPointer() { RequireDuel(); return duel; }

        public void SetResponse(byte[] bytes)
        {
            RequireDuel();
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            OcgNative.OCG_DuelSetResponse(duel, bytes, (uint)bytes.Length);
            ThrowCallbackError();
        }

        private void RequireDuel()
        {
            if (disposed) throw new ObjectDisposedException(nameof(OcgDuelHandle));
            if (duel == IntPtr.Zero) throw new InvalidOperationException("Duel has not been created.");
        }

        private void ThrowCallbackError()
        {
            foreach (var message in pendingLogs) logger?.Invoke(message.Type, message.Text);
            pendingLogs.Clear();
            if (callbackError == null) return;
            var error = callbackError; callbackError = null;
            throw new InvalidOperationException("A native callback failed.", error);
        }

        private static OcgDuelHandle GetSelf(IntPtr payload) => (OcgDuelHandle)GCHandle.FromIntPtr(payload).Target!;

        [AOT.MonoPInvokeCallback(typeof(OcgDataReaderDelegate))]
        private static void ReadCard(IntPtr payload, uint code, IntPtr target)
        {
            var self = GetSelf(payload);
            IntPtr setcodes = IntPtr.Zero;
            try
            {
                if (!self.repository.TryGetCardData(code, out var record))
                    throw new InvalidOperationException($"Card {code} not found.");
                var data = new OcgCardData { code = record.Code, alias = record.Alias, type = record.Type,
                    level = record.Level, attribute = record.Attribute, race = record.Race, attack = record.Attack,
                    defense = record.Defense, lscale = record.LScale, rscale = record.RScale, link_marker = record.LinkMarker };
                if (record.SetCodes != null && record.SetCodes.Length != 0)
                {
                    setcodes = Marshal.AllocHGlobal(checked((record.SetCodes.Length + 1) * 2));
                    for (int i = 0; i < record.SetCodes.Length; i++) Marshal.WriteInt16(setcodes, i * 2, unchecked((short)record.SetCodes[i]));
                    Marshal.WriteInt16(setcodes, record.SetCodes.Length * 2, 0);
                    data.setcodes = setcodes;
                }
                Marshal.StructureToPtr(data, target, false);
                setcodes = IntPtr.Zero; // Native code calls ReadCardDone after copying.
            }
            catch (Exception error) { if (setcodes != IntPtr.Zero) Marshal.FreeHGlobal(setcodes); self.callbackError ??= error; }
        }

        [AOT.MonoPInvokeCallback(typeof(OcgDataReaderDoneDelegate))]
        private static void ReadCardDone(IntPtr payload, IntPtr target)
        {
            var self = GetSelf(payload);
            try
            {
                var data = Marshal.PtrToStructure<OcgCardData>(target);
                if (data.setcodes != IntPtr.Zero) Marshal.FreeHGlobal(data.setcodes);
            }
            catch (Exception error) { self.callbackError ??= error; }
        }

        [AOT.MonoPInvokeCallback(typeof(OcgScriptReaderDelegate))]
        private static int ReadScript(IntPtr payload, IntPtr nativeDuel, string name)
        {
            var self = GetSelf(payload);
            try
            {
                if (!self.repository.TryLoadScriptBytes(name, out var bytes)) return 0;
                return OcgNative.OCG_LoadScript(nativeDuel, bytes, (uint)bytes.Length, name);
            }
            catch (Exception error) { self.callbackError ??= error; return 0; }
        }

        [AOT.MonoPInvokeCallback(typeof(OcgLogHandlerDelegate))]
        private static void Log(IntPtr payload, string text, int type)
        {
            var self = GetSelf(payload);
            try { self.pendingLogs.Add(((OcgLogType)type, text)); }
            catch (Exception error) { self.callbackError ??= error; }
        }

        public void Dispose()
        {
            if (disposed) return;
            try { if (duel != IntPtr.Zero) OcgNative.OCG_DestroyDuel(duel); }
            finally { duel = IntPtr.Zero; if (selfHandle.IsAllocated) selfHandle.Free(); disposed = true; }
        }
    }
}
