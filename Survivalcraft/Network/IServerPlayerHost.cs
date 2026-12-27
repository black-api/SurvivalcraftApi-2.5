namespace Game;

public interface IServerPlayerHost {
    GameEntityHost EntityHost { get; }

    GameRemotePlayer RestorePlayer(NetworkClient client, ServerWorldLink link);

    GameRemotePlayer CreatePlayer(NetworkClient client, PlayerClass playerClass, string skinName, ServerWorldLink link);

    bool StorePlayer(GameRemotePlayer player);
}
