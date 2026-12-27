using Engine;

namespace Game;

public struct ProjectileAddEntry {
    public int NetId;

    public int Value;

    public Vector3 Position;

    public Vector3 Velocity;

    public Quaternion Rotation;

    public Vector3 AngularVelocity;

    public double CreationTime;

    public int OwnerNetId;

    public bool Incendiary;

    public bool InWater;

    public byte TrailMode;

    public Vector3 TrailOffset;

    public int TrailCount;

    public float TrailSize;

    public float TrailDuration;

    public Color TrailColor;
}
