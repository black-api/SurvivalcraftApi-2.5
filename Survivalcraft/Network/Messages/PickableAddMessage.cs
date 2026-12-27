using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 60, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 8192)]
public sealed class PickableAddMessage : Message {
    public const int MaxEntrySize = 83;

    public const int HeaderSize = 1;

    public const byte FlagStuck = 1;

    public const byte FlagFlying = 2;

    public const byte FlagFadeIn = 4;

    public readonly List<PickableAddEntry> Entries = new List<PickableAddEntry>();

    internal static void CheckNetId(int netId) {
        if (netId < 1 || netId > 268435455) {
            throw new ArgumentException($"NetId {netId} out of range.");
        }
    }

    public static int ClampCount(int count) {
        if (count > 0) {
            return Math.Min(count, 9999);
        }
        return 1;
    }

    public static int GetEntrySize(in PickableAddEntry entry) {
        return NetBundler.GetPackedSize(entry.NetId) + NetBundler.GetPackedSize(GetPackedValue(entry.Value)) + NetBundler.GetPackedSize(ClampCount(entry.Count)) + 33 + (entry.StuckMatrix.HasValue ? 28 : 0) + (entry.FlyToPosition.HasValue ? 12 : 0);
    }

    public static int GetPackedValue(int value) {
        return (value & 0x3FF) | (value >>> 14 << 10);
    }

    public static float ClampSpeed(float v) {
        if (float.IsNaN(v)) {
            return 0f;
        }
        if (v < -50f) {
            return -50f;
        }
        if (v > 50f) {
            return 50f;
        }
        return v;
    }

    public static Vector3 ClampVelocity(Vector3 v) {
        return new Vector3(ClampSpeed(v.X), ClampSpeed(v.Y), ClampSpeed(v.Z));
    }

    public static void WriteStuckMatrix(Writer writer, Matrix matrix) {
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(matrix.Translation));
        Quaternion quaternion = Quaternion.CreateFromRotationMatrix(matrix);
        float num = MathF.Sqrt(quaternion.X * quaternion.X + quaternion.Y * quaternion.Y + quaternion.Z * quaternion.Z + quaternion.W * quaternion.W);
        if (float.IsNaN(num) || float.IsInfinity(num) || num < 1E-06f) {
            quaternion = Quaternion.Identity;
        }
        else {
            float num2 = 1f / num;
            quaternion = new Quaternion(quaternion.X * num2, quaternion.Y * num2, quaternion.Z * num2, quaternion.W * num2);
        }
        writer.WriteSingle(quaternion.X);
        writer.WriteSingle(quaternion.Y);
        writer.WriteSingle(quaternion.Z);
        writer.WriteSingle(quaternion.W);
    }

    public static Matrix ReadStuckMatrix(Reader reader) {
        Vector3 translation = NetSerialization.ReadPosition(reader);
        float num = NetSerialization.ReadFinite(reader, -2f, 2f);
        float num2 = NetSerialization.ReadFinite(reader, -2f, 2f);
        float num3 = NetSerialization.ReadFinite(reader, -2f, 2f);
        float num4 = NetSerialization.ReadFinite(reader, -2f, 2f);
        float num5 = MathF.Sqrt(num * num + num2 * num2 + num3 * num3 + num4 * num4);
        if (!(num5 >= 0.5f) || !(num5 <= 2f)) {
            throw new InvalidOperationException($"Stuck rotation of length {num5}.");
        }
        num5 = 1f / num5;
        Matrix result = Matrix.CreateFromQuaternion(new Quaternion(num * num5, num2 * num5, num3 * num5, num4 * num5));
        result.Translation = translation;
        return result;
    }

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 63u) {
            throw new ArgumentException($"PickableAddMessage with {Entries.Count} entries.");
        }
        writer.WritePackedInt32(Entries.Count);
        List<PickableAddEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            PickableAddEntry current = enumerator.Current;
            CheckNetId(current.NetId);
            writer.WritePackedInt32(current.NetId);
            if ((uint)(current.Count - 1) > 9998u) {
                throw new ArgumentException($"Pickable count {current.Count} out of range.");
            }
            writer.WritePackedInt32(GetPackedValue(current.Value));
            writer.WritePackedInt32(current.Count);
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.Position));
            Vector3 vector = ClampVelocity(current.Velocity);
            writer.WriteSingle(vector.X);
            writer.WriteSingle(vector.Y);
            writer.WriteSingle(vector.Z);
            writer.WriteDouble(NetSerialization.ClampTime(current.CreationTime));
            byte b = 0;
            if (current.StuckMatrix.HasValue) {
                b |= 1;
            }
            if (current.FlyToPosition.HasValue) {
                b |= 2;
            }
            if (current.FadeIn) {
                b |= 4;
            }
            writer.WriteByte(b);
            if (current.StuckMatrix.HasValue) {
                WriteStuckMatrix(writer, current.StuckMatrix.Value);
            }
            if (current.FlyToPosition.HasValue) {
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.FlyToPosition.Value));
            }
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            PickableAddEntry item = new PickableAddEntry {
                NetId = ActionSerialization.ReadNetId(reader)
            };
            int num2 = reader.ReadPackedInt32(0, 268435455);
            item.Value = (num2 & 0x3FF) | (num2 >> 10 << 14);
            item.Count = reader.ReadPackedInt32(1, 9999);
            item.Position = NetSerialization.ReadPosition(reader);
            item.Velocity = NetSerialization.ReadVector3(reader, 50f);
            item.CreationTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
            byte b = reader.ReadByte();
            if ((b & -8) != 0) {
                throw new InvalidOperationException($"Undefined pickable flags 0x{b:X2}.");
            }
            item.FadeIn = (b & 4) != 0;
            if ((b & 1) != 0) {
                item.StuckMatrix = ReadStuckMatrix(reader);
            }
            if ((b & 2) != 0) {
                item.FlyToPosition = NetSerialization.ReadPosition(reader);
            }
            Entries.Add(item);
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
