using Engine;

namespace Game;

public interface IRemoteBody {
    bool Exists { get; }

    Vector3 Position { get; }

    bool IsAlive { get; }

    bool IsCreative { get; }

    bool IsAirborne { get; }

    bool IsImmersed { get; }

    float BaseWalkCap { get; }

    float SpeedFactor { get; }

    bool IsOnLadder { get; }

    float CreativeFlySpeed { get; }

    float JumpSpeed { get; }

    float VerticalVelocity { get; }

    Vector3 Velocity { get; }

    float Yaw { get; }

    bool IsInvulnerable { set; }

    int MountNetId { get; }

    float? FloorHeightWithin(float maxDistance);

    void Chase(Vector3 target, float interval, float horizontalCap, float upCap, float downCap);

    void SetReportedVelocity(Vector3 velocity);

    void SetLandingSpeedHint(float speed);

    void SetContactDirection(Vector2 direction);

    void StopChase();

    void Hold();

    void SetLook(float yaw, float angularSpeed, Vector2 lookAngles);

    void SetModelMove(Vector3 direction);

    void SetInput(Vector3 move, bool jump, PlayerBodyFlags flags);

    bool PlayJump(float floorHeight, bool silent);

    void PutAt(Vector3 position, Vector3 velocity);

    bool TakeServerMove();

    Vector3 TakeMovingBlockMotion(out float speed);

    void ShiftChaseTarget(Vector3 delta);

    void Detach();

    void SetMountedInput(Vector3 move, bool jump, float yaw, float pitch);
}
