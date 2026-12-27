using Comms;

namespace Game;

public static class ProtocolSettings {
    public const int Version = 6;

    public const byte InfoVersion = 1;

    public const int DefaultPort = 40200;

    public const int PortRange = 10;

    public const int MaxPacketSize = 1024;

    public const int MaxRawPayloadSize = 1022;

    public const int TickRate = 20;

    public const float KeepAlivePeriod = 1f;

    public const float KeepAliveResendPeriod = 0.5f;

    public const float ConnectionLostPeriod = 10f;

    public const float ConnectTimeOut = 15f;

    public const int MaxResends = 30;

    public const float DuplicatePacketsDetectionTime = 20f;

    public const float IdleTime = 120f;

    public static double DrainBudget => 0.008;

    public static bool IsHeadless => false;

    public static float[] GetResendPeriods() {
        return new float[3] { 0.3f, 0.6f, 1f };
    }

    public static void Apply(Peer peer) {
        peer.Settings.KeepAlivePeriod = 1f;
        peer.Settings.KeepAliveResendPeriod = 0.5f;
        peer.Settings.ConnectionLostPeriod = 10f;
        peer.Settings.ConnectTimeOut = 15f;
        peer.Settings.SendPeerConnectDisconnectNotifications = false;
        peer.Comm.Settings.ResendPeriods = GetResendPeriods();
        peer.Comm.Settings.MaxResends = 30;
        peer.Comm.Settings.DuplicatePacketsDetectionTime = 20f;
        peer.Comm.Settings.IdleTime = 120f;
        if (peer.Comm.Transmitter.RootTransmitter() is UdpTransmitter udpTransmitter) {
            udpTransmitter.MaxPacketSize = 1024;
        }
    }
}
