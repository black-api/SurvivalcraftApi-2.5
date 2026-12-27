namespace Game;

public enum NetEventKind {
    ConnectRequest = 2,
    ConnectAccepted = 5,
    ConnectRefused = 6,
    PeerDisconnected = 3,
    DiscoveryRequest = 4,
    PeerDiscovered = 9,
    Data = 0,
    ProtocolError = 1,
    ConnectTimedOut = 7,
    Disconnected = 8
}
