namespace Game;

public enum ServerJoinState {
    Pending,
    Accepted,
    Queued,
    SendingContent,
    SendingSnapshot,
    Spawning,
    Playing,
    Leaving
}
