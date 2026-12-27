using System;
using Comms;
using Engine;

namespace Game;

public static class SnapshotCodec {
    public const int MaxRecordSize = 29;

    public const int MaxHeaderSize = 17;

    public const int MaxAnchorCoordinate = 1048576;

    public const float LookXRange = MathF.PI;

    public const float LookYRange = MathF.PI / 2f;

    private const byte VelocityAndLookFlag = 64;

    private const byte AnimationFlag = 8;

    private const byte DefinedFlags = 127;

    public static QuantizedPose Quantize(in EntityPose state) {
        EntityPoseFlags wireFlags = GetWireFlags(in state);
        QuantizedPose result = new QuantizedPose {
            X = QuantizeLong((double)state.Position.X * 4096.0),
            Y = QuantizeLong((double)state.Position.Y * 4096.0),
            Z = QuantizeLong((double)state.Position.Z * 4096.0),
            Yaw = NetSerialization.QuantizeAngle16(state.Yaw),
            Flags = (wireFlags & ~EntityPoseFlags.Teleport)
        };
        if ((wireFlags & EntityPoseFlags.Moving) != 0) {
            result.VelocityX = NetSerialization.QuantizeVelocity(state.Velocity.X);
            result.VelocityY = NetSerialization.QuantizeVelocity(state.Velocity.Y);
            result.VelocityZ = NetSerialization.QuantizeVelocity(state.Velocity.Z);
            result.LookX = NetSerialization.QuantizeAngle8(state.LookAngles.X, 2.443461f);
            result.LookY = NetSerialization.QuantizeAngle8(state.LookAngles.Y, MathF.PI * 41f / 90f);
        }
        if ((wireFlags & EntityPoseFlags.HasWalkOrder) != 0) {
            if ((state.Flags & 8) != 0) {
                result.WalkX = NetSerialization.QuantizeAngle8(state.LastWalkOrder.X, 1f);
                result.WalkY = NetSerialization.QuantizeAngle8(state.LastWalkOrder.Y, 1f);
            }
            result.TurnX = NetSerialization.QuantizeAngle8(state.LastTurnOrderX, 1f);
            result.Crouch = NetSerialization.QuantizeUnit(state.CrouchFactor);
            result.Poking = NetSerialization.QuantizeUnit(state.PokingPhase);
        }
        return result;
    }

    public static Point2 GetAnchor(Vector3 position) {
        double value = Math.Floor(SafeCoordinate(position.X) / 16.0);
        double value2 = Math.Floor(SafeCoordinate(position.Z) / 16.0);
        int num = -65536;
        int num2 = 65536;
        int num3 = (int)Math.Clamp(value, num, num2);
        int num4 = (int)Math.Clamp(value2, num, num2);
        return new Point2(num3 << 4, num4 << 4);
    }

    public static int GetHeaderSize(Point2 anchor, int count) {
        return GetZigZagSize(anchor.X) + 8 + GetZigZagSize(anchor.Y) + NetBundler.GetPackedSize(count);
    }

    public static EntityPoseFlags GetWireFlags(in EntityPose state) {
        EntityPoseFlags entityPoseFlags = (EntityPoseFlags)(state.Flags & 0x7F);
        if (NetSerialization.QuantizeVelocity(state.Velocity.X) != 0 || NetSerialization.QuantizeVelocity(state.Velocity.Y) != 0 || NetSerialization.QuantizeVelocity(state.Velocity.Z) != 0 || NetSerialization.QuantizeAngle8(state.LookAngles.X, MathF.PI) != 0 || NetSerialization.QuantizeAngle8(state.LookAngles.Y, MathF.PI / 2f) != 0) {
            entityPoseFlags |= EntityPoseFlags.Moving;
        }
        if (NetSerialization.QuantizeAngle8(state.LastTurnOrderX, 1f) != 0 || NetSerialization.QuantizeUnit(state.CrouchFactor) != 0 || NetSerialization.QuantizeUnit(state.PokingPhase) != 0) {
            entityPoseFlags |= EntityPoseFlags.HasWalkOrder;
        }
        return entityPoseFlags;
    }

    public static int GetRecordSize(int id, in EntityPose state) {
        return GetRecordSize(id, GetWireFlags(in state));
    }

    public static int GetRecordSize(int id, EntityPoseFlags flags) {
        int num = NetBundler.GetPackedSize(id) + 1 + 9 + 2;
        if ((flags & EntityPoseFlags.Moving) != 0) {
            num += 8;
        }
        if ((flags & EntityPoseFlags.HasWalkOrder) != 0) {
            num += 5;
        }
        return num;
    }

    public static void WriteRecord(Writer w, int id, in EntityPose state, Point2 anchor) {
        if (id < 1 || id > 268435455) {
            throw new ArgumentException($"NetId {id} out of range.");
        }
        byte wireFlags = (byte)GetWireFlags(in state);
        w.WritePackedInt32(id);
        w.WriteByte(wireFlags);
        NetSerialization.WriteSnapshotPosition(w, state.Position, anchor);
        w.WriteInt16((short)NetSerialization.QuantizeAngle16(state.Yaw));
        if ((wireFlags & 0x40) != 0) {
            NetSerialization.WriteVelocity16(w, state.Velocity);
            NetSerialization.WriteAngle8(w, state.LookAngles.X, 2.443461f);
            NetSerialization.WriteAngle8(w, state.LookAngles.Y, MathF.PI * 41f / 90f);
        }
        if ((wireFlags & 8) != 0) {
            bool flag = (state.Flags & 8) != 0;
            NetSerialization.WriteAngle8(w, flag ? state.LastWalkOrder.X : 0f, 1f);
            NetSerialization.WriteAngle8(w, flag ? state.LastWalkOrder.Y : 0f, 1f);
            NetSerialization.WriteAngle8(w, state.LastTurnOrderX, 1f);
            NetSerialization.WriteUnitByte(w, state.CrouchFactor);
            NetSerialization.WriteUnitByte(w, state.PokingPhase);
        }
    }

    public static void ReadRecord(Reader r, Point2 anchor, out int id, out EntityPose state) {
        id = r.ReadPackedInt32(1, 268435455);
        byte b = r.ReadByte();
        if ((b & -128) != 0) {
            throw new InvalidOperationException($"Undefined pose flags 0x{b:X2}.");
        }
        state = default;
        state.Flags = b;
        state.Position = NetSerialization.ReadSnapshotPosition(r, anchor);
        state.Yaw = (float)((double)(int)(ushort)r.ReadInt16() * 9.587379924285257E-05);
        if ((b & 0x40) != 0) {
            state.Velocity = NetSerialization.ReadVelocity16(r);
            state.LookAngles.X = NetSerialization.ReadAngle8(r, 2.443461f);
            state.LookAngles.Y = NetSerialization.ReadAngle8(r, MathF.PI * 41f / 90f);
        }
        if ((b & 8) != 0) {
            state.LastWalkOrder.X = NetSerialization.ReadAngle8(r, 1f);
            state.LastWalkOrder.Y = NetSerialization.ReadAngle8(r, 1f);
            state.LastTurnOrderX = NetSerialization.ReadAngle8(r, 1f);
            state.CrouchFactor = (float)(int)r.ReadByte() / 255f;
            state.PokingPhase = (float)(int)r.ReadByte() / 255f;
        }
    }

    public static double SafeCoordinate(float value) {
        return float.IsNaN(value) ? 0f : Math.Clamp(value, -1E+09f, 1E+09f);
    }

    public static long QuantizeLong(double value) {
        if (double.IsNaN(value)) {
            return 0L;
        }
        return (long)Math.Floor(Math.Clamp(value, -1000000000000000.0, 1000000000000000.0) + 0.5);
    }

    public static int GetZigZagSize(int value) {
        return NetBundler.GetPackedSize((value << 1) ^ (value >> 31));
    }
}
