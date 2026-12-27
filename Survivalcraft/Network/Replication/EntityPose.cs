using Engine;

namespace Game;

public struct EntityPose {
    public Vector3 Position;

    public float Yaw;

    public Vector3 Velocity;

    public Vector2 LookAngles;

    public Vector2 LastWalkOrder;

    public float LastTurnOrderX;

    public float CrouchFactor;

    public float PokingPhase;

    public byte Flags;
}
