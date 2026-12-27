using System;
using Comms;
using Engine;

namespace Game;

public static class ProjectileWire {
    public const float RotationScale = 46339.535f;

    public static int ReadCount(Reader reader) {
        return reader.ReadPackedInt32(1, 64);
    }

    public static void WriteCount(Writer writer, int count) {
        if ((uint)(count - 1) > 63u) {
            throw new ArgumentException("Projectile entry count out of range.");
        }
        writer.WritePackedInt32(count);
    }

    public static int ReadId(Reader reader) {
        return reader.ReadPackedInt32(1, 268435455);
    }

    public static void WriteId(Writer writer, int id, bool allowZero = false) {
        int num = ((!allowZero) ? 1 : 0);
        if (id < num || id > 268435455) {
            throw new ArgumentException("Projectile NetId out of range.");
        }
        writer.WritePackedInt32(id);
    }

    private static float Clamp(float value, float min, float max) {
        if (float.IsNaN(value)) {
            value = 0f;
        }
        if (value < min) {
            return min;
        }
        if (value > max) {
            return max;
        }
        return value;
    }

    public static void WriteVector(Writer writer, Vector3 value, float limit = 1000000f) {
        NetSerialization.WriteVector3(writer, new Vector3(Clamp(value.X, 0f - limit, limit), Clamp(value.Y, 0f - limit, limit), Clamp(value.Z, 0f - limit, limit)));
    }

    public static void WriteVelocity(Writer writer, Vector3 velocity, float limit = 160f) {
        velocity = new Vector3(float.IsNaN(velocity.X) ? 0f : velocity.X, float.IsNaN(velocity.Y) ? 0f : velocity.Y, float.IsNaN(velocity.Z) ? 0f : velocity.Z);
        float num = velocity.Length();
        if (num > limit && float.IsFinite(num)) {
            velocity *= limit / num;
        }
        WriteVector(writer, velocity, limit);
    }

    public static void WriteRotation(Writer writer, Quaternion rotation) {
        float num = rotation.Length();
        rotation = ((num > 0f && !float.IsInfinity(num)) ? Quaternion.Normalize(rotation) : Quaternion.Identity);
        Span<float> span = stackalloc float[4] { rotation.X, rotation.Y, rotation.Z, rotation.W };
        int num2 = 0;
        for (int i = 1; i < span.Length; i++) {
            if (MathF.Abs(span[i]) > MathF.Abs(span[num2])) {
                num2 = i;
            }
        }
        writer.WriteByte((byte)num2);
        float num3 = ((span[num2] < 0f) ? (-46339.535f) : 46339.535f);
        for (int j = 0; j < span.Length; j++) {
            if (j != num2) {
                writer.WriteInt16((short)Math.Round(span[j] * num3));
            }
        }
    }

    public static Quaternion ReadRotation(Reader reader) {
        int num = reader.ReadByte();
        if (num > 3) {
            throw new InvalidOperationException("Invalid projectile rotation index.");
        }
        Span<float> span = stackalloc float[4];
        float num2 = 0f;
        float num3 = 0f;
        for (int i = 0; i < span.Length; i++) {
            if (i != num) {
                short num4 = reader.ReadInt16();
                if (num4 == short.MinValue) {
                    throw new InvalidOperationException("Invalid projectile rotation component.");
                }
                span[i] = (float)num4 / 46339.535f;
                num2 += span[i] * span[i];
                num3 = MathF.Max(num3, MathF.Abs(span[i]));
            }
        }
        span[num] = (float)Math.Sqrt(1f - num2);
        if (!(num3 <= span[num] + 0.0001f)) {
            throw new InvalidOperationException("Invalid projectile rotation triple.");
        }
        return new Quaternion(span[0], span[1], span[2], span[3]);
    }
}
