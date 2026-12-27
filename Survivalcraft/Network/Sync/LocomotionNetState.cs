using System;
using Comms;
using Engine;

namespace Game;

public struct LocomotionNetState {
    public struct Order {
        public sbyte X;

        public sbyte Y;

        public sbyte Z;

        public byte Length;

        public static Order FromVector(Vector3 v) {
            float num = v.Length();
            float num2 = Math.Max(Math.Abs(v.X), Math.Max(Math.Abs(v.Y), Math.Abs(v.Z)));
            if (!(num > 0f) || float.IsInfinity(num) || !(num2 > 0f)) {
                return default;
            }
            float num3 = 8f / num2;
            return new Order {
                X = (sbyte)Math.Clamp(Math.Round(v.X * num3, MidpointRounding.AwayFromZero), -8.0, 8.0),
                Y = (sbyte)Math.Clamp(Math.Round(v.Y * num3, MidpointRounding.AwayFromZero), -8.0, 8.0),
                Z = (sbyte)Math.Clamp(Math.Round(v.Z * num3, MidpointRounding.AwayFromZero), -8.0, 8.0),
                Length = (byte)Math.Clamp(Math.Round(num * 8f, MidpointRounding.AwayFromZero), 0.0, 8.0)
            };
        }

        public Vector3 ToVector() {
            if (Length == 0) {
                return Vector3.Zero;
            }
            Vector3 vector = new Vector3(X, Y, Z);
            float num = vector.Length();
            if (num <= 0f) {
                return Vector3.Zero;
            }
            return vector * ((float)(int)Length / 8f / num);
        }

        public void Write(Writer writer) {
            writer.WriteByte((byte)X);
            writer.WriteByte((byte)Y);
            writer.WriteByte((byte)Z);
            writer.WriteByte(Length);
        }

        public static Order Read(Reader reader) {
            sbyte x = ReadStep(reader);
            sbyte y = ReadStep(reader);
            sbyte z = ReadStep(reader);
            byte b = reader.ReadByte();
            if (b > 8) {
                throw new InvalidOperationException("Order length " + b + " out of range.");
            }
            return new Order {
                X = x,
                Y = y,
                Z = z,
                Length = b
            };
        }

        public static sbyte ReadStep(Reader reader) {
            sbyte b = (sbyte)reader.ReadByte();
            if (b < -8 || b > 8) {
                throw new InvalidOperationException("Order step " + b + " out of range.");
            }
            return b;
        }
    }

    public const byte HasFlyOrderFlag = 1;

    public const byte HasSwimOrderFlag = 2;

    public float WalkSpeed;

    public float FlySpeed;

    public float SwimSpeed;

    public bool HasFlyOrder;

    public Order FlyOrder;

    public bool HasSwimOrder;

    public Order SwimOrder;

    public Vector3? FlyOrderVector {
        get {
            if (!HasFlyOrder) {
                return null;
            }
            return FlyOrder.ToVector();
        }
    }

    public Vector3? SwimOrderVector {
        get {
            if (!HasSwimOrder) {
                return null;
            }
            return SwimOrder.ToVector();
        }
    }

    public static LocomotionNetState FromValues(float walkSpeed, float flySpeed, float swimSpeed, Vector3? flyOrder, Vector3? swimOrder) {
        bool hasValue = flyOrder.HasValue;
        bool hasValue2 = swimOrder.HasValue;
        return new LocomotionNetState {
            WalkSpeed = ClampSpeed(walkSpeed),
            FlySpeed = ClampSpeed(flySpeed),
            SwimSpeed = ClampSpeed(swimSpeed),
            HasFlyOrder = hasValue,
            FlyOrder = (hasValue ? Order.FromVector(flyOrder.Value) : default(Order)),
            HasSwimOrder = hasValue2,
            SwimOrder = (hasValue2 ? Order.FromVector(swimOrder.Value) : default(Order))
        };
    }

    public static float ClampSpeed(float speed) {
        if (speed > 0f) {
            if (speed >= 25f) {
                return 25f;
            }
            return speed;
        }
        return 0f;
    }

    public static void Write(Writer writer, LocomotionNetState state) {
        byte value = (byte)((state.HasFlyOrder ? 1u : 0u) | (uint)(state.HasSwimOrder ? 2 : 0));
        writer.WriteByte(value);
        writer.WriteSingle(ClampSpeed(state.WalkSpeed));
        writer.WriteSingle(ClampSpeed(state.FlySpeed));
        writer.WriteSingle(ClampSpeed(state.SwimSpeed));
        if (state.HasFlyOrder) {
            state.FlyOrder.Write(writer);
        }
        if (state.HasSwimOrder) {
            state.SwimOrder.Write(writer);
        }
    }

    public static LocomotionNetState Read(Reader reader) {
        byte b = reader.ReadByte();
        if ((b & -4) != 0) {
            throw new InvalidOperationException("Locomotion flags " + b + " out of range.");
        }
        float walkSpeed = NetSerialization.ReadFinite(reader, 0f, 25f);
        float flySpeed = NetSerialization.ReadFinite(reader, 0f, 25f);
        float swimSpeed = NetSerialization.ReadFinite(reader, 0f, 25f);
        bool flag = (b & 1) != 0;
        Order flyOrder = (flag ? Order.Read(reader) : default(Order));
        bool flag2 = (b & 2) != 0;
        Order swimOrder = (flag2 ? Order.Read(reader) : default(Order));
        return new LocomotionNetState {
            WalkSpeed = walkSpeed,
            FlySpeed = flySpeed,
            SwimSpeed = swimSpeed,
            HasFlyOrder = flag,
            FlyOrder = flyOrder,
            HasSwimOrder = flag2,
            SwimOrder = swimOrder
        };
    }
}
