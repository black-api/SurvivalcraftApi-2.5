using System;
using Comms;
using Engine;

namespace Game;

public struct HealthNetState : IEquatable<HealthNetState> {
    public const int DeathCauseSteps = 127;

    public byte HealthByte;

    public double DeathTime;

    public sbyte DeathCauseX;

    public sbyte DeathCauseY;

    public sbyte DeathCauseZ;

    public float Health => (float)(int)HealthByte / 255f;

    public Vector3 DeathCauseOffset => new Vector3(DeathCauseX, DeathCauseY, DeathCauseZ) / 127f;

    public double? DeathTimeOrNull {
        get {
            if (!(DeathTime > 0.0)) {
                return null;
            }
            return DeathTime;
        }
    }

    public static HealthNetState FromValues(float health, double? deathTime, Vector3? deathCauseOffset) {
        Vector3 vector = deathCauseOffset ?? Vector3.Zero;
        return FromValues(health, vector.X, vector.Y, vector.Z, deathTime.HasValue, deathTime.GetValueOrDefault());
    }

    public static HealthNetState FromValues(float health, float causeX, float causeY, float causeZ, bool hasDeathTime, double deathTime) {
        int num = QuantizeHealth(health);
        double deathTime2 = ClampDeathTime(hasDeathTime, deathTime);
        sbyte deathCauseX = 0;
        sbyte deathCauseY = 0;
        sbyte deathCauseZ = 0;
        if (num == 0) {
            float num2 = Math.Max(Math.Abs(causeX), Math.Max(Math.Abs(causeY), Math.Abs(causeZ)));
            if (num2 > 0f && !float.IsInfinity(num2)) {
                float num3 = 127f / num2;
                deathCauseX = (sbyte)Math.Clamp(Math.Round(causeX * num3, MidpointRounding.ToEven), -127.0, 127.0);
                deathCauseY = (sbyte)Math.Clamp(Math.Round(causeY * num3, MidpointRounding.ToEven), -127.0, 127.0);
                deathCauseZ = (sbyte)Math.Clamp(Math.Round(causeZ * num3, MidpointRounding.ToEven), -127.0, 127.0);
            }
        }
        return new HealthNetState {
            HealthByte = (byte)num,
            DeathTime = deathTime2,
            DeathCauseX = deathCauseX,
            DeathCauseY = deathCauseY,
            DeathCauseZ = deathCauseZ
        };
    }

    public static byte QuantizeHealth(float health) {
        if (!(health > 0f)) {
            return 0;
        }
        int num = (int)Math.Round(Math.Min(health, 1f) * 255f, MidpointRounding.AwayFromZero);
        if (num >= 255) {
            return byte.MaxValue;
        }
        if (num > 1) {
            return (byte)num;
        }
        return 1;
    }

    public static double ClampDeathTime(double? deathTime) {
        if (deathTime.HasValue && deathTime.GetValueOrDefault() > 0.0) {
            return Math.Min(deathTime.GetValueOrDefault(), 1000000000.0);
        }
        return 0.0;
    }

    public static double ClampDeathTime(bool hasDeathTime, double deathTime) {
        if (hasDeathTime && deathTime > 0.0) {
            return Math.Min(deathTime, 1000000000.0);
        }
        return 0.0;
    }

    public static void Write(Writer writer, HealthNetState state) {
        writer.WriteByte(state.HealthByte);
        writer.WriteDouble(ClampDeathTime(state.DeathTime));
        writer.WriteByte((byte)state.DeathCauseX);
        writer.WriteByte((byte)state.DeathCauseY);
        writer.WriteByte((byte)state.DeathCauseZ);
    }

    public static HealthNetState Read(Reader reader) {
        return new HealthNetState {
            HealthByte = reader.ReadByte(),
            DeathTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0),
            DeathCauseX = ReadDeathCauseStep(reader),
            DeathCauseY = ReadDeathCauseStep(reader),
            DeathCauseZ = ReadDeathCauseStep(reader)
        };
    }

    public static sbyte ReadDeathCauseStep(Reader reader) {
        sbyte b = (sbyte)reader.ReadByte();
        if (b < -127) {
            throw new InvalidOperationException("Death cause step " + b + " out of range.");
        }
        return b;
    }

    public bool Equals(HealthNetState other) {
        if (HealthByte == other.HealthByte && DeathTime == other.DeathTime && DeathCauseX == other.DeathCauseX && DeathCauseY == other.DeathCauseY) {
            return DeathCauseZ == other.DeathCauseZ;
        }
        return false;
    }

    public override bool Equals(object obj) {
        if (obj is HealthNetState other) {
            return Equals(other);
        }
        return false;
    }

    public override int GetHashCode() {
        return HealthByte ^ DeathTime.GetHashCode() ^ (((byte)DeathCauseX << 8) | ((byte)DeathCauseY << 16) | ((byte)DeathCauseZ << 24));
    }

    public static HealthNetState FromValues(float health, double? deathTime) {
        return FromValues(health, deathTime, null);
    }

    public static HealthNetState FromValues(float health, double? deathTime, Vector3 deathCauseOffset) {
        return FromValues(health, deathTime, (Vector3?)deathCauseOffset);
    }
}
