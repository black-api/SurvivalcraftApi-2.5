using Engine;

namespace Game;

public struct ContactBox {
    public ComponentBody Body;

    public IMovingBlockSet MovingBlockSet;

    public int BlockValue;

    public bool NoSmoothRise;

    public BoundingBox Box;

    public Vector3 BodyVelocity;

    public Vector3 BlockVelocity;
}
