using Engine;

namespace Game;

public interface ILocalBody {
    bool Exists { get; }

    bool IsAlive { get; }

    void GetState(out PlayerBodyState state);

    void Snap(Vector3 position, Vector3 velocity, float yaw);

    void SetVelocity(Vector3 velocity);

    void DirectMove(Vector3 delta);

    void ApplyImpulse(Vector3 impulse, float shaking, float stunTime);

    bool Mount(int mountNetId);

    bool IsRiding(int mountNetId);

    void Dismount();
}
