// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirNetwork;

/// <summary>Call from the UI thread. Only Poll raises events, including on connection failure.</summary>
public sealed class CrystalConnection(int heartbeatMs = 5000) : IDisposable
{
    private Session _session;
    private long _nextHeartbeat, _bytesReceived, _bytesSent;

    public long BytesReceived => Interlocked.Read(ref _bytesReceived);
    public long BytesSent => Interlocked.Read(ref _bytesSent);

    public event Action<Packet> Received;
    public event Action<string> Closed;
    public bool IsConnected { get; private set; }

    public void Connect(string host, int port)
    {
        Disconnect();
        _session = new Session(this, host, port);
    }

    public void Disconnect()
    {
        IsConnected = false;
        _session?.Stop();
        _session = null;
    }

    public void Dispose() => Disconnect();
#if PORTABLE
    // End both directions of the test socket. The ordinary Poll/Closed path
    // must detect the transport loss and notify the scene on the UI thread.
    internal void InterruptForVerification() => _session?.Stop("Verification disconnect");
#endif

    public void Send(Packet packet)
    {
        // Never queue credentials across a reconnect or before version approval.
        var session = _session;
        if (!IsConnected || session == null || packet == null) return;
        // Snapshot the payload before the scene can modify an item or list it references.
        var frame = packet.GetPacketBytes().ToArray();
        if (frame.Length is < 4 or > ushort.MaxValue)
        {
            session.Stop("待发送的数据包长度无效。");
            IsConnected = false;
            return;
        }
        if (!session.Outgoing.Writer.TryWrite(frame))
        {
            session.Stop("发送队列已满，请重新连接。");
            IsConnected = false;
        }
#if PORTABLE
        else if (packet is C.Magic magic && Program.VerifySession == "switch")
        {
            // The final byte of the serialized Magic packet is the target-lock flag.
            Console.WriteLine($"VERIFY_MAGIC {magic.Spell} target={magic.TargetID} lock={frame[^1]}");
        }
#endif
    }

    public void Poll()
    {
        var current = _session;
        if (current == null) return;

        // Bound work per frame. A handler may replace the connection while handling a packet.
        for (int i = 0; i < 512 && current.Incoming.Reader.TryRead(out var packet); i++)
        {
            if (packet is S.ClientVersion { Result: 1 })
            {
                IsConnected = true;
                _nextHeartbeat = Environment.TickCount64 + heartbeatMs;
            }
            if (packet is S.Disconnect) IsConnected = false;
            Received?.Invoke(packet);
            if (current != _session) return;
        }

        if (current.Completion.IsCompleted && !current.Incoming.Reader.TryPeek(out _))
        {
            Disconnect();
            Closed?.Invoke(current.Completion.Result);
        }
        else if (IsConnected && Environment.TickCount64 >= _nextHeartbeat)
        {
            // Some commands are fire-and-forget. Request a reply even during
            // continuous input, so a quiet map does not trip the read timeout.
            _nextHeartbeat = Environment.TickCount64 + heartbeatMs;
            // Only GameScene's own ping probe carries a nonzero CMain.Time.
            Send(new C.KeepAlive());
        }
    }

    // Each connection owns its socket, buffers and queues. A cancelled worker cannot
    // enqueue a stale character selection or disconnect the next session.
    private sealed class Session
    {
        public readonly Channel<Packet> Incoming = Channel.CreateBounded<Packet>(1024);
        public readonly Channel<byte[]> Outgoing = Channel.CreateBounded<byte[]>(256);
        public readonly Task<string> Completion;
        private readonly CancellationTokenSource _stop = new();
        private readonly CrystalConnection _owner;
        private string _stopReason;

        public Session(CrystalConnection owner, string host, int port)
        {
            _owner = owner;
            Completion = Task.Run(() => RunAsync(host, port));
        }

        public void Stop(string reason = null)
        {
            if (_stop.IsCancellationRequested) return;
            _stopReason = reason;
            _stop.Cancel();
            _ = Completion.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
        }

        private async Task<string> RunAsync(string host, int port)
        {
            try
            {
                using var client = new TcpClient { NoDelay = true };
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await client.ConnectAsync(host, port, timeout.Token);
                using var stream = client.GetStream();
                var hello = await ReadFrameAsync(stream, timeout.Token);
                if (hello is not S.Connected)
                    throw new InvalidDataException("服务器未发送 Crystal 连接确认。");
                await Incoming.Writer.WriteAsync(hello, timeout.Token);

                // Match Client/MirScenes/LoginScene.SendVersion using this platform's
                // actual executable. The server decides which builds it accepts.
#if WINDOWS
                using (var exe = File.OpenRead(System.Windows.Forms.Application.ExecutablePath))
#else
                using (var exe = File.OpenRead(Environment.ProcessPath))
#endif
                {
                    var hash = await MD5.HashDataAsync(exe, timeout.Token);
                    var request = new C.ClientVersion { VersionHash = hash };
                    await WriteFrameAsync(stream, request.GetPacketBytes().ToArray(), timeout.Token);
                }

                var version = await ReadFrameAsync(stream, timeout.Token);
                if (version is not S.ClientVersion reply)
                    throw new InvalidDataException("服务器未返回版本校验结果。");
                await Incoming.Writer.WriteAsync(reply, timeout.Token);
                if (reply.Result != 1) return "服务器未接受此客户端版本，请联系管理员核对版本。";

                // Shut down both directions on either read or write failure.
                await Task.WhenAll(ReceiveAsync(stream, timeout), SendAsync(stream, timeout));
                return "服务器已断开连接。";
            }
            catch (OperationCanceledException)
            {
                return _stopReason ?? "连接超时，请重试。";
            }
            catch (EndOfStreamException)
            {
                return "服务器已断开连接。";
            }
            catch (IOException ex)
            {
                return ex.Message;
            }
            catch (Exception ex)
            {
                return $"连接失败：{ex.Message}";
            }
        }

        private async Task ReceiveAsync(NetworkStream stream, CancellationTokenSource timeout)
        {
            try
            {
                while (true)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    var packet = await ReadFrameAsync(stream, timeout.Token);
                    if (packet is S.Connected or S.ClientVersion)
                        throw new InvalidDataException("服务器重复发送握手消息。");
                    await Incoming.Writer.WriteAsync(packet, timeout.Token);
                }
            }
            finally
            {
                timeout.Cancel();
            }
        }

        private async Task SendAsync(NetworkStream stream, CancellationTokenSource timeout)
        {
            try
            {
                await foreach (var frame in Outgoing.Reader.ReadAllAsync(timeout.Token))
                    await WriteFrameAsync(stream, frame, timeout.Token);
            }
            finally
            {
                timeout.Cancel();
            }
        }

        private async Task<Packet> ReadFrameAsync(NetworkStream stream, CancellationToken token)
        {
            // A TCP read may split a header, split a body, or contain several packets.
            var header = new byte[4];
            await stream.ReadExactlyAsync(header, token);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(header);
            if (size < header.Length) throw new InvalidDataException("Crystal 数据包长度无效。");
            var frame = new byte[size];
            header.CopyTo(frame, 0);
            await stream.ReadExactlyAsync(frame.AsMemory(header.Length), token);
            Interlocked.Add(ref _owner._bytesReceived, size);
            var packet = Packet.ReceivePacket(frame, out _) ??
                throw new InvalidDataException($"未知的 Crystal 消息编号 {BinaryPrimitives.ReadInt16LittleEndian(header.AsSpan(2))}。");
            // A server may reject the connection even before sending Connected.
            if (packet is S.Disconnect bye)
            {
                await Incoming.Writer.WriteAsync(bye, token);
                throw new IOException(bye.Reason switch
                {
                    0 => "服务器正在关闭。",
                    1 => "此账号已在另一处登录。",
                    2 => "服务器报告数据包错误。",
                    3 => "服务器发生异常。",
                    4 => "管理员已断开连接。",
                    5 => "服务器连接数已满。",
                    _ => $"服务器已断开连接（{bye.Reason}）。"
                });
            }
            return packet;
        }

        private async ValueTask WriteFrameAsync(NetworkStream stream, byte[] frame, CancellationToken token)
        {
            await stream.WriteAsync(frame, token);
            Interlocked.Add(ref _owner._bytesSent, frame.Length);
        }
    }
}
