using Engine;

namespace Game;

public struct MountTargetState {
    public bool IsSelfOrChild;

    public bool IsAlive;

    public bool IsOccupiedByOther;

    public Vector3 MountPosition;

    public Vector3 BodyPosition;

    public Vector3 BodyVelocity;

    public PoseHistory History;
}
