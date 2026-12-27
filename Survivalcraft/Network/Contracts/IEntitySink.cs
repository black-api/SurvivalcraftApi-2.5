namespace Game;

public interface IEntitySink {
    bool CanSpawn(ref EntitySpawnEntry entry, out string violation);

    void Spawn(ref EntitySpawnEntry entry);

    void Despawn(int netId);

    void ApplyState(int netId, ref ComponentStateEntry entry);

    void SetPose(int netId, ref EntityPose pose);

    void SetParent(int netId, int parentNetId);
}
