#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Duelverse.Core;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    /// <summary>
    /// Pure C# client for the authoritative Go gateway. One instance owns one
    /// viewer connection and automatically resumes after transport failures.
    /// </summary>
    public sealed partial class RemoteWebSocketAdapter : IDuelEngineAdapter
    {
        private readonly object gate = new object();
        private readonly SemaphoreSlim sendGate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly ManualResetEventSlim firstSnapshot = new ManualResetEventSlim(false);
        private readonly ManualResetEventSlim stateChanged = new ManualResetEventSlim(false);
        private readonly Action<string>? warning;
        private RemoteDuelConnection connection;
        private ClientWebSocket? socket;
        private DuelPrompt? prompt;
        private AuthoritativeDuelState? state;
        private WinEvent? result;
        private string? lastError;
        private ulong commandSequence;
        private ulong roomSequence;
        private ulong submittedAtSequence;
        private int viewerSeat = -1;
        private bool initialized;
        private bool disposed;
        private bool resultRaised;
        private bool forcedReconnect;
        private bool failed;
        private bool reconnecting;
        private bool terminalFailure;
        private ulong lastAppliedSequence;
        private ulong lastPromptSequence;
        private readonly Queue<IReadOnlyList<DuelEvent>> pendingEventBatches = new Queue<IReadOnlyList<DuelEvent>>();
        private readonly Queue<DuelPrompt> pendingPrompts = new Queue<DuelPrompt>();
        private readonly ConcurrentQueue<ClientCommandWire> outbound = new ConcurrentQueue<ClientCommandWire>();
        private readonly SemaphoreSlim outboundSignal = new SemaphoreSlim(0, int.MaxValue);

        public event Action<IReadOnlyList<DuelEvent>>? OnEventsProduced;
        public event Action<DuelPrompt>? OnPromptRequested;
        public DuelPrompt? CurrentPrompt { get { lock (gate) return prompt; } }
        public ulong LastRoomSequence { get { lock (gate) return roomSequence; } }
        public int ViewerSeat { get { lock (gate) return viewerSeat; } }
        public bool Connected
        {
            get
            {
                lock (gate) return socket?.State == WebSocketState.Open;
            }
        }
        public bool HasSnapshot { get { lock (gate) return state != null; } }
        public bool Failed { get { lock (gate) return failed; } }
        public bool Reconnecting { get { lock (gate) return reconnecting; } }
        public bool TerminalFailure { get { lock (gate) return terminalFailure; } }
        public string? LastError { get { lock (gate) return lastError; } }

        public RemoteWebSocketAdapter(RemoteDuelConnection connection, Action<string>? warning = null)
        {
            this.connection = connection ?? throw new ArgumentNullException(nameof(connection));
            lastAppliedSequence = connection.LastRoomSequence;
            this.warning = warning;
        }

        public RemoteDuelConnection Connection
        {
            get
            {
                lock (gate)
                {
                    connection.LastRoomSequence = roomSequence;
                    return connection.ReconnectCopy();
                }
            }
        }

        public void InitializeDuel(DuelStartConfig config)
            => InitializeDuel(config, waitForFirstSnapshot: true);

        /// <summary>Starts the connection. When waitForFirstSnapshot is false the
        /// caller pumps HasSnapshot/Pump from the Unity main thread instead of
        /// blocking it for the network handshake.</summary>
        public void InitializeDuel(DuelStartConfig config, bool waitForFirstSnapshot)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(RemoteWebSocketAdapter));
                if (initialized) throw new InvalidOperationException("Remote duel already initialized.");
                initialized = true;
            }
            _ = Task.Run(RunConnectionLoopAsync);
            _ = Task.Run(SendLoopAsync);
            if (waitForFirstSnapshot) WaitForFirstSnapshot();
        }

        /// <summary>
        /// Blocking convenience for headless integration tests only. Unity uses
        /// <c>waitForFirstSnapshot: false</c> and pumps <see cref="Pump"/> from
        /// the main thread, so no UI callback ever blocks the render loop.
        /// </summary>
        private void WaitForFirstSnapshot()
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            bool terminal;
            lock (gate) terminal = failed && terminalFailure;
            while (!firstSnapshot.IsSet && !terminal && DateTime.UtcNow < deadline)
            {
                System.Threading.Thread.Sleep(10);
                lock (gate) terminal = failed && terminalFailure;
            }
            if (!firstSnapshot.IsSet)
                throw new InvalidOperationException(lastError ?? "Timed out waiting for the remote duel snapshot.");
        }

        public void StepUntilAwaitingOrEnd()
        {
            EnsureReady();
            // Remote state arrives on the socket reader thread. Advancing is
            // asynchronous; the Unity main thread pumps Pump() each frame.
            lock (gate)
            {
                if (failed && lastError != null) throw new InvalidOperationException(lastError);
                submittedAtSequence = 0;
            }
        }

        public void SubmitResponse(DuelResponseDto response)
        {
            EnsureReady();
            if (response == null) throw new ArgumentNullException(nameof(response));
            if (!TrySubmitResponse(response))
                throw new InvalidOperationException("No remote prompt is awaiting a response.");
        }

        /// <summary>
        /// Atomically submits only when the adapter's current snapshot still owns
        /// an active prompt. Background snapshot pumps can replace a queued UI
        /// prompt between frames; returning false lets callers skip the stale
        /// notification without treating it as a protocol failure.
        /// </summary>
        public bool TrySubmitResponse(DuelResponseDto response)
        {
            EnsureReady();
            if (response == null) throw new ArgumentNullException(nameof(response));
            ClientCommandWire command;
            lock (gate)
            {
                if (prompt == null) return false;
                if (disposed) throw new ObjectDisposedException(nameof(RemoteWebSocketAdapter));
                if (string.IsNullOrWhiteSpace(connection.RoomId))
                    throw new InvalidOperationException("Remote duel is not currently attached to a room.");
                submittedAtSequence = roomSequence;
                stateChanged.Reset();
                command = new ClientCommandWire
                {
                    CommandId = NewCommandId(),
                    Type = "submit_response",
                    RoomId = connection.RoomId,
                    Sequence = ++commandSequence,
                    Response = new SubmitResponseWire
                    {
                        PromptSequence = roomSequence,
                        Response = new ResponseBytesWire
                        {
                            BytesBase64 = Convert.ToBase64String(response.ToArray())
                        }
                    }
                };
                prompt = null;
            }
            // Never block the Unity main thread on the network. The background
            // send loop reports transport failures through lastError/Failed,
            // which Pump()/Update surfaces on the next main-thread tick.
            outbound.Enqueue(command);
            outboundSignal.Release();
            return true;
        }

        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int requestedViewer)
        {
            EnsureReady();
            lock (gate)
            {
                if (viewerSeat != requestedViewer)
                    throw new InvalidOperationException(
                        $"Remote adapter is seat {viewerSeat}; snapshot for seat {requestedViewer} is unavailable.");
                return state ?? throw new InvalidOperationException("No authoritative snapshot is available.");
            }
        }

        public void ForceReconnect()
        {
            lock (gate)
            {
                if (disposed) return;
                forcedReconnect = true;
                lastPromptSequence = 0;
                socket?.Abort();
                socket?.Dispose();
                socket = null;
            }
        }


        private void ApplySnapshot(ulong sequence, DuelSnapshotWire snapshot)
        {
            DuelPrompt? decodedPrompt = snapshot.Prompt == null ? null : OcgPromptDecoder.Decode(snapshot.Prompt.ToFrame());
            WinEvent? win = null;
            if (snapshot.Ended && snapshot.Winner.HasValue)
                win = new WinEvent(checked((byte)snapshot.Winner.Value), snapshot.WinReason ?? 0);
            var visualEvents = (snapshot.VisualEvents ?? Array.Empty<VisualEventWire>())
                .Select(RemoteDuelWireConversion.ToEvent).Where(value => value != null)
                .Select(value => value!).ToArray();
            bool deliverEvents;
            bool promptChanged;
            bool raiseResult;
            lock (gate)
            {
                state = RemoteDuelWireConversion.ToState(snapshot.State);
                viewerSeat = snapshot.ViewerSeat;
                connection.LastRoomSequence = sequence;
                if (sequence > roomSequence) roomSequence = sequence;
                deliverEvents = sequence > lastAppliedSequence;
                if (deliverEvents) lastAppliedSequence = sequence;
                promptChanged = decodedPrompt != null && sequence > lastPromptSequence;
                if (promptChanged)
                {
                    lastPromptSequence = sequence;
                    prompt = decodedPrompt;
                }
                else if (decodedPrompt == null)
                {
                    // A snapshot without a prompt advances the room out of the
                    // awaiting-response state. A repeated snapshot at the same
                    // prompt sequence must not resurrect a prompt the caller has
                    // already submitted.
                    prompt = null;
                }
                if (win != null)
                {
                    result = win;
                    raiseResult = !resultRaised;
                    resultRaised = true;
                }
                else raiseResult = false;
                lastError = null; failed = false;
                reconnecting = false;
                terminalFailure = false;
                if (deliverEvents && visualEvents.Length > 0) pendingEventBatches.Enqueue(visualEvents);
                if (raiseResult) pendingEventBatches.Enqueue(new DuelEvent[] { win! });
                if (promptChanged) pendingPrompts.Enqueue(decodedPrompt!);
            }
            firstSnapshot.Set();
            stateChanged.Set();
        }

        /// <summary>Dispatch queued prompts/events on the Unity main thread.</summary>
        public void Pump()
        {
            var batches = new List<IReadOnlyList<DuelEvent>>();
            var prompts = new List<DuelPrompt>();
            lock (gate)
            {
                while (pendingEventBatches.Count > 0) batches.Add(pendingEventBatches.Dequeue());
                while (pendingPrompts.Count > 0) prompts.Add(pendingPrompts.Dequeue());
            }
            foreach (var batch in batches) OnEventsProduced?.Invoke(batch);
            foreach (var prompt in prompts) OnPromptRequested?.Invoke(prompt);
        }

        private static async Task<string> ReceiveTextAsync(ClientWebSocket socket, CancellationToken token)
        {
            var buffer = new byte[16 * 1024];
            using var stream = new MemoryStream();
            while (true)
            {
                WebSocketReceiveResult result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                    throw new WebSocketException("Remote gateway closed the WebSocket.");
                if (result.MessageType != WebSocketMessageType.Text)
                    throw new InvalidDataException("Remote gateway returned a non-text message.");
                stream.Write(buffer, 0, result.Count);
                if (result.EndOfMessage) break;
            }
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static byte[] Serialize<T>(T value)
        {
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
            return stream.ToArray();
        }

        private static T Deserialize<T>(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            return (T)(new DataContractJsonSerializer(typeof(T)).ReadObject(stream)
                ?? throw new InvalidDataException("Empty remote JSON payload."));
        }

        private void EnsureReady()
        {
            if (disposed) throw new ObjectDisposedException(nameof(RemoteWebSocketAdapter));
            if (!initialized) throw new InvalidOperationException("Remote duel is not initialized.");
        }

        private static string NewCommandId() => Guid.NewGuid().ToString("N");

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            socket?.Abort();
            socket?.Dispose();
            socket = null;
            firstSnapshot.Dispose();
            stateChanged.Dispose();
            sendGate.Dispose();
            outboundSignal.Dispose();
            lifetime.Dispose();
        }
    }
}
