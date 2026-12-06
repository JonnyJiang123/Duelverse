#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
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
    public sealed class RemoteWebSocketAdapter : IDuelEngineAdapter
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

        public RemoteWebSocketAdapter(RemoteDuelConnection connection, Action<string>? warning = null)
        {
            this.connection = connection ?? throw new ArgumentNullException(nameof(connection));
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
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(RemoteWebSocketAdapter));
                if (initialized) throw new InvalidOperationException("Remote duel already initialized.");
                initialized = true;
            }
            _ = Task.Run(RunConnectionLoopAsync);
            if (!firstSnapshot.Wait(TimeSpan.FromSeconds(20)))
                throw new InvalidOperationException(lastError ?? "Timed out waiting for the remote duel snapshot.");
            if (lastError != null && state == null)
                throw new InvalidOperationException(lastError);
        }

        public void StepUntilAwaitingOrEnd()
        {
            EnsureReady();
            ulong waitAfter;
            lock (gate) waitAfter = submittedAtSequence;
            if (waitAfter == 0) return;
            if (!stateChanged.Wait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException(lastError ?? "Timed out waiting for the remote duel to advance.");
            lock (gate)
            {
                if (lastError != null && result == null) throw new InvalidOperationException(lastError);
                submittedAtSequence = 0;
                stateChanged.Reset();
            }
        }

        public void SubmitResponse(DuelResponseDto response)
        {
            EnsureReady();
            if (response == null) throw new ArgumentNullException(nameof(response));
            ClientCommandWire command;
            lock (gate)
            {
                if (prompt == null) throw new InvalidOperationException("No remote prompt is awaiting a response.");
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
            try { SendAsync(command).GetAwaiter().GetResult(); }
            catch (Exception exception)
            {
                lock (gate) lastError = exception.Message;
                throw;
            }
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
                socket?.Abort();
                socket?.Dispose();
                socket = null;
            }
        }

        private async Task RunConnectionLoopAsync()
        {
            int failures = 0;
            while (!lifetime.IsCancellationRequested)
            {
                ClientWebSocket? current = null;
                try
                {
                    current = new ClientWebSocket();
                    current.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                    await current.ConnectAsync(new Uri(connection.Url), lifetime.Token).ConfigureAwait(false);
                    lock (gate) socket = current;
                    await SendJoinOrReconnectAsync().ConfigureAwait(false);
                    failures = 0;
                    forcedReconnect = false;
                    await ReceiveLoopAsync(current, lifetime.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    bool report;
                    lock (gate)
                    {
                        report = !forcedReconnect;
                        if (string.IsNullOrWhiteSpace(connection.ReconnectToken)) lastError = exception.Message;
                    }
                    if (report) warning?.Invoke("Remote duel connection interrupted: " + exception.Message);
                }
                finally
                {
                    current?.Dispose();
                    lock (gate)
                    {
                        if (ReferenceEquals(socket, current)) socket = null;
                    }
                }
                if (lifetime.IsCancellationRequested) return;
                failures++;
                int delay = Math.Min(2000, 250 * (1 << Math.Min(failures, 3)));
                try { await Task.Delay(delay, lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        private async Task SendJoinOrReconnectAsync()
        {
            ClientCommandWire command;
            lock (gate)
            {
                string? roomId = connection.RoomId;
                string? reconnectToken = connection.ReconnectToken;
                bool resume = !string.IsNullOrWhiteSpace(roomId) &&
                    !string.IsNullOrWhiteSpace(reconnectToken);
                command = resume
                    ? new ClientCommandWire
                    {
                        CommandId = NewCommandId(),
                        Type = "reconnect",
                        RoomId = roomId!,
                        Sequence = ++commandSequence,
                        Reconnect = new ReconnectWire
                        {
                            PlayerId = connection.PlayerId,
                            RoomId = roomId!,
                            ReconnectToken = reconnectToken!,
                            LastRoomSequence = roomSequence
                        }
                    }
                    : new ClientCommandWire
                    {
                        CommandId = NewCommandId(),
                        Type = "join_room",
                        Sequence = ++commandSequence,
                        Join = new JoinRoomWire
                        {
                            PlayerId = connection.PlayerId,
                            DisplayName = connection.DisplayName,
                            DeckId = connection.DeckId
                        }
                    };
            }
            await SendAsync(command).ConfigureAwait(false);
        }

        private async Task SendAsync(ClientCommandWire command)
        {
            ClientWebSocket? current;
            lock (gate) current = socket;
            if (current == null || current.State != WebSocketState.Open)
                throw new InvalidOperationException("Remote WebSocket is not connected.");
            byte[] bytes = Serialize(command);
            await sendGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
            try
            {
                await current.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true,
                    lifetime.Token).ConfigureAwait(false);
            }
            finally { sendGate.Release(); }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket current, CancellationToken token)
        {
            while (!token.IsCancellationRequested && current.State == WebSocketState.Open)
            {
                string json = await ReceiveTextAsync(current, token).ConfigureAwait(false);
                var batch = Deserialize<ServerEventBatchWire>(Encoding.UTF8.GetBytes(json));
                ProcessBatch(batch);
            }
        }

        private void ProcessBatch(ServerEventBatchWire batch)
        {
            if (batch.SchemaVersion != 1 || batch.Events == null) return;
            foreach (var item in batch.Events)
            {
                if (item.Type == "room_matched" && item.Room != null)
                {
                    lock (gate)
                    {
                        connection.RoomId = item.Room.RoomId;
                        connection.ReconnectToken = item.Room.ReconnectToken;
                        viewerSeat = item.Room.Seat;
                    }
                }
                else if (item.Type == "duel_snapshot" && item.DuelSnapshot != null)
                {
                    ApplySnapshot(batch.Sequence, item.DuelSnapshot);
                }
                else if ((item.Type == "protocol_error" && item.ProtocolError != null) ||
                         (item.Type == "duel_worker_failed" && item.DuelWorkerFailed != null))
                {
                    string message = item.ProtocolError?.Message ?? item.DuelWorkerFailed?.Message ?? "Remote duel failed.";
                    lock (gate) lastError = message;
                    firstSnapshot.Set();
                    stateChanged.Set();
                }
            }
        }

        private void ApplySnapshot(ulong sequence, DuelSnapshotWire snapshot)
        {
            DuelPrompt? decodedPrompt = snapshot.Prompt == null ? null : OcgPromptDecoder.Decode(snapshot.Prompt.ToFrame());
            WinEvent? win = null;
            if (snapshot.Ended && snapshot.Winner.HasValue)
                win = new WinEvent(checked((byte)snapshot.Winner.Value), snapshot.WinReason ?? 0);
            bool promptChanged;
            bool raiseResult;
            lock (gate)
            {
                state = RemoteDuelWireConversion.ToState(snapshot.State);
                viewerSeat = snapshot.ViewerSeat;
                connection.LastRoomSequence = sequence;
                if (sequence > roomSequence) roomSequence = sequence;
                promptChanged = decodedPrompt != null;
                prompt = decodedPrompt;
                if (win != null)
                {
                    result = win;
                    raiseResult = !resultRaised;
                    resultRaised = true;
                }
                else raiseResult = false;
                lastError = null;
            }
            firstSnapshot.Set();
            stateChanged.Set();
            if (promptChanged) OnPromptRequested?.Invoke(decodedPrompt!);
            if (raiseResult) OnEventsProduced?.Invoke(new[] { win! });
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
            lifetime.Dispose();
        }
    }
}
