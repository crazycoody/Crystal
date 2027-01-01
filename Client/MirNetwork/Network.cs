using Client.MirControls;
using S = ServerPackets;

namespace Client.MirNetwork;

// Scene adapter for both desktop targets. All callbacks run on the game thread.
internal static class Network
{
    private static readonly CrystalConnection Transport = new(Settings.TimeOut);
    private const int MaxAttempts = 20;
    private static long _retryAt = long.MaxValue;
    private static bool _versionAccepted;

    public static int ConnectAttempt { get; private set; }
    public static bool Connected;

    internal static event Action<Packet> Received
    {
        add => Transport.Received += value;
        remove => Transport.Received -= value;
    }

    static Network()
    {
        Transport.Received += packet =>
        {
            if (packet is S.ClientVersion { Result: 1 }) _versionAccepted = true;
            // Resolve this per packet. A login reply can replace the scene before
            // the next packet from the same TCP read is processed.
            MirScene.ActiveScene?.ProcessPacket(packet);
        };
        Transport.Closed += OnClosed;
    }

    public static void Connect()
    {
        Disconnect();
        ConnectAttempt = 0;
        TryConnect();
    }

    private static void TryConnect()
    {
        _retryAt = long.MaxValue;
        if (ConnectAttempt >= MaxAttempts)
        {
#if PORTABLE
            if (!Program.QuickPlay)
            {
                ReconnectScene.ShowPrompt(attemptsExhausted: true);
                return;
            }
#endif
            MirMessageBox error = new(GameLanguage.ClientTextMap.GetLocalization(
                ClientTextKeys.MaximumConnectionAttemptsReached, MaxAttempts), MirMessageBoxButtons.Cancel);
            error.CancelButton.Click += (_, _) => Program.Form.Close();
            error.Show();
            return;
        }
        ConnectAttempt++;
        Transport.Connect(Settings.IPAddress, Settings.Port);
    }

    private static void OnClosed(string reason)
    {
        Connected = false;
        if (!_versionAccepted)
        {
            // Reconnect only during initial connection. A rejection or an explicit
            // cancellation calls Disconnect in the scene and never reaches here.
            _retryAt = CMain.Time + Settings.TimeOut;
            return;
        }

        _versionAccepted = false;
#if PORTABLE
        if (!Program.QuickPlay)
        {
            // Server Disconnect packets and explicit cancellation stop the
            // transport in ProcessPacket, before a Closed event can be raised.
            ReconnectScene.ShowPrompt(attemptsExhausted: false);
            return;
        }
#endif
        MirMessageBox.Show(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.LostConnectionWithServer), true);
    }

#if PORTABLE
    internal static void InterruptForVerification()
    {
        if (Program.VerifySession != "account" || Settings.IPAddress != "127.0.0.1")
            throw new InvalidOperationException();
        Transport.InterruptForVerification();
    }
#endif

    public static void Disconnect()
    {
        _retryAt = long.MaxValue;
        Connected = _versionAccepted = false;
        Transport.Disconnect();
    }

    public static void Process()
    {
        if (CMain.Time >= _retryAt) TryConnect();
        Transport.Poll();
        CMain.BytesReceived = Transport.BytesReceived;
        CMain.BytesSent = Transport.BytesSent;
    }

    public static void Enqueue(Packet packet) => Transport.Send(packet);
}
