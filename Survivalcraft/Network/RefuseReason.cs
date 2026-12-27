namespace Game;

public enum RefuseReason : byte {
    InvalidRequest,
    ProtocolMismatch,
    SerializationMismatch,
    ContentMismatch,
    ServerRestarted,
    PasswordRequired,
    WrongPassword,
    Banned,
    IdentityMismatch,
    DuplicatePlayer,
    InvalidName,
    ServerFull,
    ServerBusy,
    ServerStopping,
    NotWhitelisted,
    HostAway
}
