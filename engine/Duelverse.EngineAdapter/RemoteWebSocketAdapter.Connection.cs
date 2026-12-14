#nullable enable
using System;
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
    public sealed partial class RemoteWebSocketAdapter
    {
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
                    while (outbound.TryDequeue(out _)) { }
                    await SendJoinOrReconnectAsync().ConfigureAwait(false);
                    failures = 0;
                    forcedReconnect = false;
                    lock (gate) { failed = false; lastError = null; terminalFailure = false; }
                    await ReceiveLoopAsync(current, lifetime.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    bool report;
                    bool hasSnapshot;
                    lock (gate)
                    {
                        report = !forcedReconnect;
                        hasSnapshot = state != null;
                        if (report)
                        {
                            lastError = exception.Message;
                            reconnecting = true;
                            // A live duel gets the full retry window. A cold
                            // join still allows the first backoff attempts
                            // before surfacing a terminal connection failure.
                            failed = !hasSnapshot && failures >= 2;
                        }
                    }
                    stateChanged.Set();
                    if (report) warning?.Invoke((hasSnapshot ? "Remote duel reconnecting: " : "Remote duel connection failed: ") + exception.Message);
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
                            DeckId = connection.DeckId,
                            Deck = connection.DeckMain.Length == 0 ? null : new DeckWire
                            {
                                Main = connection.DeckMain.ToArray(),
                                Extra = connection.DeckExtra.ToArray()
                            }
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

        private async Task SendLoopAsync()
        {
            while (!lifetime.IsCancellationRequested)
            {
                try { await outboundSignal.WaitAsync(lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                while (outbound.TryDequeue(out var command))
                {
                    try
                    {
                        await SendAsync(command).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        lock (gate)
                        {
                            lastError = exception.Message;
                            if (state != null)
                            {
                                reconnecting = true;
                                failed = false;
                            }
                            else
                            {
                                failed = true;
                                terminalFailure = true;
                            }
                        }
                        stateChanged.Set();
                        warning?.Invoke("Remote duel send failed: " + exception.Message);
                        break;
                    }
                }
            }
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
                else if (item.Type == "protocol_error" && item.ProtocolError != null)
                {
                    bool retryable = item.ProtocolError.Retryable;
                    lock (gate)
                    {
                        lastError = item.ProtocolError.Message;
                        failed = true;
                        terminalFailure = !retryable;
                        reconnecting = retryable;
                    }
                    firstSnapshot.Set();
                    stateChanged.Set();
                    if (retryable)
                    {
                        // Close the half-open socket so the connection loop
                        // backs off and sends a fresh reconnect command.
                        try { socket?.Abort(); } catch (Exception) { }
                    }
                }
                else if (item.Type == "duel_worker_failed" && item.DuelWorkerFailed != null)
                {
                    lock (gate)
                    {
                        lastError = item.DuelWorkerFailed.Message;
                        failed = true;
                        terminalFailure = true;
                        reconnecting = false;
                    }
                    firstSnapshot.Set();
                    stateChanged.Set();
                }
            }
        }
    }
}
