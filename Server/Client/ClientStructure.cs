using Lidgren.Network;
using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Interface;
using Server.Context;
using Server.Plugin;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Client
{
    public class ClientStructure
    {
        public IPEndPoint Endpoint => Connection.RemoteEndPoint;

        public string UniqueIdentifier { get; set; }
        public string KspVersion { get; set; }
        public string LmpVersion { get; set; }

        public bool Authenticated { get; set; }

        public long BytesReceived { get; set; }
        public long BytesSent { get; set; }
        public NetConnection Connection { get; }

        private int _connectionStatus = (int)ConnectionStatus.Connected;
        public ConnectionStatus ConnectionStatus
        {
            get => (ConnectionStatus)Volatile.Read(ref _connectionStatus);
            set
            {
                if (Interlocked.Exchange(ref _connectionStatus, (int)value) == (int)value)
                    return;

                if (value == ConnectionStatus.Disconnected)
                    SignalDisconnect();
            }
        }
        public bool DisconnectClient { get; set; }
        public long LastReceiveTime { get; set; } = ServerContext.ServerClock.ElapsedMilliseconds;
        public long LastSendTime { get; set; } = 0;
        public float[] PlayerColor { get; set; } = new float[3];
        public string PlayerName { get; set; } = "Unknown";
        public PlayerStatus PlayerStatus { get; set; } = new PlayerStatus();
        public ConcurrentQueue<IServerMessageBase> SendMessageQueue { get; } = new ConcurrentQueue<IServerMessageBase>();
        public int Subspace { get; set; } = int.MinValue; //Leave it as min value. When client connect we force them client side to go to latest subspace
        public float SubspaceRate { get; set; } = 1f;

        public DateTime ConnectionTime { get; } = DateTime.UtcNow;

        public Task SendThread { get; }

        public ClientStructure(NetConnection playerConnection)
        {
            Connection = playerConnection;
            SendThread = Task.Run(() => SendMessagesThreadAsync(MainServer.CancellationTokenSrc.Token));
        }

        public void EnqueueMessage(IServerMessageBase message)
        {
            if (message == null) return;

            SendMessageQueue.Enqueue(message);
            if (Interlocked.Exchange(ref _signalPending, 1) == 0)
                TryReleaseSendSignal();
        }

        public override bool Equals(object obj)
        {
            var clientToCompare = obj as ClientStructure;
            return Endpoint.Equals(clientToCompare?.Endpoint);
        }

        public override int GetHashCode()
        {
            return Endpoint?.GetHashCode() ?? 0;
        }

        private const int MaxMessagesPerBatch = 128;
        private readonly SemaphoreSlim _sendSignal = new SemaphoreSlim(0, 1);
        private int _signalPending;
        private readonly CancellationTokenSource _disconnectCts = new CancellationTokenSource();
        private readonly object _sendSignalLock = new object();
        private int _disposed;

        private void SignalDisconnect()
        {
            lock (_sendSignalLock)
            {
                if (Volatile.Read(ref _disposed) != 0)
                    return;

                try
                {
                    _disconnectCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // The send loop has already finished and released its resources.
                }

                try
                {
                    _sendSignal.Release();
                }
                catch (ObjectDisposedException)
                {
                    // The send loop has already finished and released its resources.
                }
                catch (SemaphoreFullException)
                {
                    // A wake-up signal is already pending.
                }
            }
        }

        private void TryReleaseSendSignal()
        {
            lock (_sendSignalLock)
            {
                if (Volatile.Read(ref _disposed) != 0)
                    return;

                try
                {
                    _sendSignal.Release();
                }
                catch (ObjectDisposedException)
                {
                    // The send loop has already finished and released its resources.
                }
                catch (SemaphoreFullException)
                {
                    // A wake-up signal is already pending.
                }
            }
        }

        private async Task SendMessagesThreadAsync(CancellationToken token)
        {
            var pollFallbackMs = Math.Max(1, IntervalSettings.SettingsStore.SendReceiveThreadTickMs);
            var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, _disconnectCts.Token);
            var linkedToken = linkedCts.Token;
            try
            {
                while (ConnectionStatus == ConnectionStatus.Connected && !linkedToken.IsCancellationRequested)
                {
                    if (Connection == null)
                    {
                        // Detached/test clients have no underlying Lidgren connection to send through;
                        // keep queued messages intact until the client is disconnected.
                        try
                        {
                            await _sendSignal.WaitAsync(pollFallbackMs, linkedToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                        continue;
                    }

                    Interlocked.Exchange(ref _signalPending, 0);

                    var sentCount = 0;
                    while (sentCount < MaxMessagesPerBatch && SendMessageQueue.TryDequeue(out var message) && message != null)
                    {
                        try
                        {
                            LidgrenServer.SendMessageToClient(this, message);
                            sentCount++;
                        }
                        catch (Exception e)
                        {
                            ClientException.HandleDisconnectException("Send network message error: ", this, e);
                            return;
                        }

                        LmpPluginHandler.FireOnMessageSent(this, message);
                    }

                    if (sentCount > 0)
                    {
                        LidgrenServer.FlushSendQueue();
                        continue;
                    }

                    if (!SendMessageQueue.IsEmpty)
                        continue;

                    try
                    {
                        await _sendSignal.WaitAsync(pollFallbackMs, linkedToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown or client disconnect path.
            }
            finally
            {
                linkedCts.Dispose();

                lock (_sendSignalLock)
                {
                    Interlocked.Exchange(ref _disposed, 1);

                    try
                    {
                        _disconnectCts.Dispose();
                    }
                    catch (ObjectDisposedException)
                    {
                        // Already disposed.
                    }

                    try
                    {
                        _sendSignal.Dispose();
                    }
                    catch (ObjectDisposedException)
                    {
                        // Already disposed.
                    }
                }
            }
        }
    }
}
