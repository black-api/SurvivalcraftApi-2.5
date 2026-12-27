using Engine;

namespace Game;

public interface IRemotePlayerController {
    void SetTerrainCenter(Vector3 position);

    float GetTerrainProgress(Vector3 position, bool detailed);

    void SendSpawnState(PlayerSpawnState state);

    bool TakeRespawnRequest();

    void OnEntityAdded(ComponentPlayer player);
}
