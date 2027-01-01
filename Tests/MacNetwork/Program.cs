// SPDX-License-Identifier: GPL-3.0-only
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Client.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

// A loopback peer exercises real TCP framing and Shared packet serialization.
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
int port = ((IPEndPoint)listener.LocalEndpoint).Port;
int uiThread = Environment.CurrentManagedThreadId;
using var client = new CrystalConnection(1500);
var packets = new List<Packet>();
var errors = new List<string>();
int checks = 0;
client.Received += p =>
{
    Check(Environment.CurrentManagedThreadId == uiThread, "Received escaped the UI thread");
    packets.Add(p);
};
client.Closed += reason =>
{
    Check(Environment.CurrentManagedThreadId == uiThread, "Closed escaped the UI thread");
    errors.Add(reason);
};

void Check(bool result, string description)
{
    if (!result) throw new InvalidOperationException(description);
    checks++;
}

void Pump(Func<bool> until)
{
    var deadline = Environment.TickCount64 + 8000;
    do
    {
        client.Poll();
        if (until()) return;
        Thread.Sleep(3);
    } while (Environment.TickCount64 < deadline);
    throw new TimeoutException($"Polling timed out after {packets.Count} packets. {string.Join(", ", errors)}");
}

TcpClient Connect()
{
    packets.Clear();
    errors.Clear();
    client.Connect("127.0.0.1", port);
    var peer = listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    peer.ReceiveTimeout = 5000;
    peer.NoDelay = true;
    return peer;
}

byte[] ReadFrame(NetworkStream stream)
{
    var header = new byte[4];
    stream.ReadExactly(header);
    var frame = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header)];
    header.CopyTo(frame, 0);
    stream.ReadExactly(frame.AsSpan(header.Length));
    return frame;
}

void Hello(NetworkStream stream)
{
    var hello = new S.Connected().GetPacketBytes().ToArray();
    client.Send(new C.Login { AccountID = "must-not-send" });
    stream.Write(hello.AsSpan(0, 1));
    Thread.Sleep(20);
    client.Poll();
    Check(!client.IsConnected && packets.Count == 0, "Partial header was parsed");
    stream.Write(hello.AsSpan(1));
    using var exe = File.OpenRead(Environment.ProcessPath);
    var version = new C.ClientVersion { VersionHash = MD5.HashData(exe) };
    Check(ReadFrame(stream).SequenceEqual(version.GetPacketBytes()), "Incorrect executable hash");
    Pump(() => packets.Count == 1);
    Check(packets[0] is S.Connected && !client.IsConnected, "Login enabled before version approval");
    Check(!stream.DataAvailable, "Queued credentials before handshake");
}

using (var peer = Connect())
{
    var stream = peer.GetStream();
    Hello(stream);
    stream.Write(new S.ClientVersion { Result = 1 }.GetPacketBytes().ToArray());
    Pump(() => client.IsConnected);
    var login = new C.Login { AccountID = "local", Password = "local-test" };
    client.Send(login);
    Check(ReadFrame(stream).SequenceEqual(login.GetPacketBytes()), "Login bytes differ from Crystal");
    var chars = new S.LoginSuccess { Characters = { new SelectInfo { Index = 9, Name = "霜华" } } };
    var frame = chars.GetPacketBytes().ToArray();
    stream.Write(frame.AsSpan(0, frame.Length - 1));
    Thread.Sleep(25);
    client.Poll();
    Check(packets.Count == 2, "Partial body was parsed");
    stream.Write(frame.TakeLast(1)
        .Concat(new S.DamageIndicator { ObjectID = 7, Type = DamageType.Hit, Damage = -11 }.GetPacketBytes())
        .Concat(new S.NPCGoods { Rate = 3.5f }.GetPacketBytes()).ToArray());
    Pump(() => packets.Count >= 5);
    Check(packets[2] is S.LoginSuccess list && list.Characters.Single().Name == "霜华", "Lost split body");
    Check(packets[3] is S.DamageIndicator { ObjectID: 7, Type: DamageType.Hit, Damage: -11 }, "Lost coalesced packet");
    Check(packets[4] is S.NPCGoods { Rate: 3.5f }, "Compressed payload failed");
    var start = new C.StartGame { CharacterIndex = 9 };
    var walk = new C.Walk { Direction = MirDirection.Up };
    client.Send(start);
    client.Send(walk);
    Check(ReadFrame(stream).SequenceEqual(start.GetPacketBytes()), "StartGame out of order");
    Check(ReadFrame(stream).SequenceEqual(walk.GetPacketBytes()), "Walk out of order");
    Pump(() => stream.DataAvailable);
    var beat = ReadFrame(stream);
    Check(beat.Length == 12 && BitConverter.ToInt16(beat, 2) == (short)ClientPacketIds.KeepAlive, "Missing heartbeat");
    Check(BitConverter.ToInt64(beat, 4) == 0, "Idle heartbeat overwrote game ping");
    var ping = new C.KeepAlive { Time = 1234 };
    client.Send(ping);
    Check(ReadFrame(stream).SequenceEqual(ping.GetPacketBytes()), "Game ping timestamp changed");
    stream.Write(new S.KeepAlive { Time = ping.Time }.GetPacketBytes()
        .Concat(new S.Disconnect { Reason = 1 }.GetPacketBytes()).ToArray());
}
Pump(() => errors.Count > 0);
Check(!client.IsConnected && packets[^2] is S.KeepAlive { Time: 1234 } && packets[^1] is S.Disconnect { Reason: 1 },
    "Socket close dropped final messages");
Check(client.BytesReceived == packets.Sum(p => p.GetPacketBytes().Count()), "Received byte total includes re-encoding");
Check(client.BytesSent == 24 + new C.Login { AccountID = "local", Password = "local-test" }.GetPacketBytes().Count()
    + 8 + 5 + 12 + 12, "Sent byte total skipped a packet");

using (var peer = Connect())
{
    Hello(peer.GetStream());
    peer.GetStream().Write(new S.ClientVersion { Result = 0 }.GetPacketBytes().ToArray());
    Pump(() => errors.Count > 0);
    Check(!client.IsConnected && packets[^1] is S.ClientVersion { Result: 0 }, "Wrong version accepted");
}

using (var peer = Connect())
{
    peer.GetStream().Write(new S.Disconnect { Reason = 5 }.GetPacketBytes().ToArray());
    Pump(() => errors.Count > 0);
    Check(packets.Single() is S.Disconnect { Reason: 5 } && !client.IsConnected, "Lost early server rejection");
}

foreach (byte[] malformed in new byte[][]
{
    [0, 0, 1, 0], [3, 0, 1, 0], [4, 0, 255, 255], [4, 0, (byte)ServerPacketIds.ClientVersion, 0]
})
{
    using var peer = Connect();
    peer.GetStream().Write(malformed);
    Pump(() => errors.Count > 0);
    Check(packets.Count == 0 && !client.IsConnected, "Malformed input did not close cleanly");
}

using (var stale = Connect())
{
    stale.GetStream().Write(new S.Connected().GetPacketBytes().ToArray());
    ReadFrame(stale.GetStream());
    using var replacement = Connect();
    Hello(replacement.GetStream());
    replacement.GetStream().Write(new S.ClientVersion { Result = 1 }.GetPacketBytes().ToArray());
    Pump(() => client.IsConnected);
    Check(errors.Count == 0 && packets.Count == 2, "Stale session leaked after reconnect");
    client.Disconnect();
    client.Poll();
    Check(!client.IsConnected && errors.Count == 0, "Manual disconnect raised an error");
}
Console.WriteLine($"Crystal Mac loopback passed ({checks} checks).");
