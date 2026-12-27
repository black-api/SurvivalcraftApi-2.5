using Engine;

namespace Game;

public struct PickableUpdateEntry {
    public int NetId;

    public byte Mask;

    public Vector3 Position;

    public Vector3 Velocity;

    public int Count;

    public Vector3 FlyTarget;
}
