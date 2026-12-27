namespace Game;

public enum ClientJoinState {
    Querying,
    Connecting,
    Accepted,
    Queued,
    ReceivingContent,
    ReceivingSnapshot,
    BuildingProject,
    ReceivingWorld,
    Playing,
    Disconnected
}
