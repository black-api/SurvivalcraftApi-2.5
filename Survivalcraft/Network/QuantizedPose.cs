using System;

namespace Game;

public struct QuantizedPose : IEquatable<QuantizedPose> {
    public long X;

    public long Y;

    public long Z;

    public ushort Yaw;

    public EntityPoseFlags Flags;

    public short VelocityX;

    public short VelocityY;

    public short VelocityZ;

    public sbyte LookX;

    public sbyte LookY;

    public sbyte WalkX;

    public sbyte WalkY;

    public sbyte TurnX;

    public byte Crouch;

    public byte Poking;

    public bool Equals(QuantizedPose other) {
        if (X == other.X && Y == other.Y && Z == other.Z && Yaw == other.Yaw && Flags == other.Flags && VelocityX == other.VelocityX && VelocityY == other.VelocityY && VelocityZ == other.VelocityZ && LookX == other.LookX && LookY == other.LookY && WalkX == other.WalkX && WalkY == other.WalkY && TurnX == other.TurnX && Crouch == other.Crouch) {
            return Poking == other.Poking;
        }
        return false;
    }

    public override bool Equals(object obj) {
        if (obj is QuantizedPose other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return HashCode.Combine(X, Y, Z, Yaw, Flags);
    }
}
