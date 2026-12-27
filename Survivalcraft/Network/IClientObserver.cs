using Engine;

namespace Game;

public interface IClientObserver {
    Vector3 SpawnPosition { get; }

    bool TryGetBody(out Vector3 position, out float yaw);

    void HoldBody(Vector3 position);

    void ShowMessage(string text);
}
