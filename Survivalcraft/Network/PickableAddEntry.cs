using Engine;

namespace Game;

public struct PickableAddEntry {
    public int NetId;

    public int Value;

    public int Count;

    public Vector3 Position;

    public Vector3 Velocity;

    public double CreationTime;

    public Matrix? StuckMatrix;

    public Vector3? FlyToPosition;

    public bool FadeIn;
}
