using Engine;

namespace Game;

public struct ProjectileUpdateEntry {
    public int NetId;

    public byte Mask;

    public Vector3 Position;

    public Vector3 Velocity;

    public Vector3 AngularVelocity;

    public bool InWater;
}
