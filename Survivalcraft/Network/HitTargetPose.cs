using Engine;

namespace Game;

public struct HitTargetPose {
    public BoundingBox BoundingBox;

    public Vector3 Position;

    public Vector3 Velocity;

    public PoseHistory History;
}
