namespace Game;

public enum DisconnectReason : byte {
    Left,
    Cancelled,
    Kicked,
    Banned,
    HostStopped,
    HostSuspended,
    WorldRestarting,
    ServerRestarting,
    ConnectionLost,
    JoinTimedOut,
    ProtocolError,
    ReplacedByNewConnection,
    SuspendedTooLong,
    ContentTransferFailed
}
