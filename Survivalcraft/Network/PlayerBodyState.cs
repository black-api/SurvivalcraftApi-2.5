using System;
using System.IO;
using Comms;
using Engine;

namespace Game;

public struct PlayerBodyState {
    public const byte AllFlags = 15;

    public const int WireSize = 43;

    public int Epoch;

    public float Interval;

    public Vector3 Position;

    public Vector3 Velocity;

    public float Yaw;

    public Vector2 LookAngles;

    public byte Flags;

    public Vector3 Move;

    public float MountTurn;

    public static Vector3 ClampComponents(Vector3 value, float limit) {
        return new Vector3(ClampFinite(value.X, limit), ClampFinite(value.Y, limit), ClampFinite(value.Z, limit));
    }

    private static float ClampFinite(float value, float limit) {
        if (!float.IsNaN(value)) {
            return MathUtils.Clamp(value, 0f - limit, limit);
        }
        return 0f;
    }

    private static float FiniteOrZero(float value) {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) {
            return value;
        }
        return 0f;
    }

    public static int IntervalToMs(float interval) {
        double num = (float.IsNaN(interval) ? 50.0 : Math.Floor((double)interval * 1000.0 + 0.5));
        if (num < 1.0) {
            return 1;
        }
        if (num > 255.0) {
            return 255;
        }
        return (int)num;
    }

    private static byte UnitToSByte(float value) {
        int num = (int)Math.Floor(ClampFinite(value, 1f) * 127f + 0.5f);
        return (byte)((num < -127) ? 4294967169u : ((num > 127) ? 127u : ((uint)num)));
    }

    public static float SByteToUnit(byte value) {
        return SByteToUnit((sbyte)value);
    }

    public static float SByteToUnit(sbyte value) {
        return (float)Math.Max((int)value, -127) / 127f;
    }

    public void Write(Writer writer) {
        writer.WriteByte((byte)Epoch);
        writer.WriteByte((byte)IntervalToMs(Interval));
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Position));
        NetSerialization.WriteVector3(writer, ClampComponents(Velocity, 256f));
        writer.WriteSingle(FiniteOrZero(Yaw));
        writer.WriteSingle(FiniteOrZero(LookAngles.X));
        writer.WriteSingle(FiniteOrZero(LookAngles.Y));
        writer.WriteByte((byte)(Flags & 0xF));
        writer.WriteByte(UnitToSByte(Move.X));
        writer.WriteByte(UnitToSByte(Move.Y));
        writer.WriteByte(UnitToSByte(Move.Z));
        writer.WriteByte(UnitToSByte(MountTurn));
    }

    public void Read(Reader reader) {
        this = default;
        Epoch = reader.ReadByte();
        int num = reader.ReadByte();
        if (num < 1) {
            throw new InvalidDataException($"Invalid PlayerBodyState interval ms {num}.");
        }
        Interval = (float)num / 1000f;
        Position = NetSerialization.ReadPosition(reader);
        Velocity = NetSerialization.ReadVector3(reader, 256f);
        Yaw = NetSerialization.ReadFinite(reader, -1000000f, 1000000f);
        float x = NetSerialization.ReadFinite(reader, -1000000f, 1000000f);
        float y = NetSerialization.ReadFinite(reader, -1000000f, 1000000f);
        LookAngles = new Vector2(x, y);
        byte b = reader.ReadByte();
        if ((b & -16) != 0) {
            throw new InvalidDataException($"Invalid PlayerBodyState flags 0x{b}.");
        }
        Flags = b;
        Move = new Vector3(SByteToUnit((sbyte)reader.ReadByte()), SByteToUnit((sbyte)reader.ReadByte()), SByteToUnit((sbyte)reader.ReadByte()));
        MountTurn = SByteToUnit((sbyte)reader.ReadByte());
    }
}
