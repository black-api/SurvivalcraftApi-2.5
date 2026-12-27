namespace Game;

public enum ClientStateKind : byte {
    ContentReady,
    SnapshotLoaded,
    Ready,
    Suspended,
    Resumed
}
