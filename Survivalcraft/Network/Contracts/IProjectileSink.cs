namespace Game;

public interface IProjectileSink {
    void Add(ProjectileAddEntry entry);

    void Update(ProjectileUpdateEntry entry);

    void Remove(int netId, ProjectileRemoveReason reason);
}
