using Engine;

namespace Game;

public interface IRemotePlayer {
    int PlayerIndex { get; }

    string Name { get; set; }

    IRemoteBody Body { get; }

    bool HasEntity { get; }

    Vector3 SpawnPosition { get; }

    bool TryGetBody(out Vector3 position, out float yaw);

    bool CaptureHud(ref PlayerHudState state);

    void SetSink(IRemotePlayerSink sink);

    void Update();
}
