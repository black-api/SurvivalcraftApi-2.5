using System;
using System.Runtime.CompilerServices;
using Comms;
using Engine;

namespace Game;

public static class ActionSerialization {
    public const int MaxContents = 1023;

    public static void WriteRay(Writer writer, Ray3 ray) {
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(ray.Position));
        WriteDirection(writer, ray.Direction);
    }

    public static Ray3 ReadRay(Reader reader) {
        Vector3 position = NetSerialization.ReadPosition(reader);
        Vector3 direction = ReadDirection(reader);
        return new Ray3(position, direction);
    }

    public static void WriteDirection(Writer writer, Vector3 dir) {
        float num = dir.Length();
        if (!(num > 0f) || float.IsInfinity(num)) {
            Vector3 vector = dir;
            throw new ArgumentException("Direction " + vector.ToString() + " cannot be normalized.");
        }
        NetSerialization.WriteVector3(writer, dir / num);
    }

    public static Vector3 ReadDirection(Reader reader) {
        Vector3 vector = NetSerialization.ReadVector3(reader, 2f);
        float num = vector.Length();
        if (!(num >= 0.5f) || !(num <= 2f)) {
            throw new InvalidOperationException("Direction length " + num + " outside " + 0.5f + ".." + 2f + ".");
        }
        return vector / num;
    }

    public static void WriteRotation(Writer writer, Quaternion q) {
        float num = q.Length();
        if (!(num > 0f) || float.IsInfinity(num)) {
            Quaternion quaternion = q;
            throw new ArgumentException("Rotation " + quaternion.ToString() + " cannot be normalized.");
        }
        writer.WriteSingle(q.X / num);
        writer.WriteSingle(q.Y / num);
        writer.WriteSingle(q.Z / num);
        writer.WriteSingle(q.W / num);
    }

    public static Quaternion ReadRotation(Reader reader) {
        Quaternion quaternion = new Quaternion(NetSerialization.ReadFinite(reader, -2f, 2f), NetSerialization.ReadFinite(reader, -2f, 2f), NetSerialization.ReadFinite(reader, -2f, 2f), NetSerialization.ReadFinite(reader, -2f, 2f));
        float num = quaternion.Length();
        if (!(num >= 0.5f) || !(num <= 2f)) {
            throw new InvalidOperationException("Rotation length " + num + " outside " + 0.5f + ".." + 2f + ".");
        }
        return new Quaternion(quaternion.X / num, quaternion.Y / num, quaternion.Z / num, quaternion.W / num);
    }

    public static void WriteCellPoint(Writer writer, Point3 p) {
        if (Math.Abs((long)p.X) > 1000000 || Math.Abs((long)p.Z) > 1000000 || (uint)p.Y > 255u) {
            Point3 point = p;
            throw new ArgumentException("Cell " + point.ToString() + " out of range.");
        }
        NetSerialization.WritePoint3(writer, p);
    }

    public static Point3 ReadCellPoint(Reader reader) {
        return NetSerialization.ReadPoint3(reader);
    }

    public static void WriteCellFace(Writer writer, CellFace face) {
        if ((uint)face.Face > 5u) {
            throw new ArgumentException("Face " + face.Face + " out of range.");
        }
        WriteCellPoint(writer, new Point3(face.X, face.Y, face.Z));
        writer.WriteByte((byte)face.Face);
    }

    public static CellFace ReadCellFace(Reader reader) {
        Point3 point = ReadCellPoint(reader);
        int num = reader.ReadByte();
        if (num > 5) {
            throw new InvalidOperationException("Face " + num + " out of range.");
        }
        return new CellFace(point.X, point.Y, point.Z, num);
    }

    public static void WriteNetId(Writer writer, int netId) {
        if (netId < 1 || netId > 268435455) {
            throw new ArgumentException("NetId " + netId + " out of range.");
        }
        writer.WritePackedInt32(netId);
    }

    public static int ReadNetId(Reader reader) {
        return reader.ReadPackedInt32(1, 268435455);
    }

    public static void WriteSlot(Writer writer, int slot) {
        if (slot < 0) {
            throw new ArgumentException("Negative slot " + slot + ".");
        }
        writer.WritePackedInt32(slot);
    }

    public static int ReadSlot(Reader reader) {
        return reader.ReadPackedInt32(0, int.MaxValue);
    }

    public static void WriteItemCount(Writer writer, int count, int min = 0) {
        if (count < min || count > 9999) {
            throw new ArgumentException("Item count " + count + " outside " + min + ".." + 9999 + ".");
        }
        writer.WritePackedInt32(count);
    }

    public static int ReadItemCount(Reader reader, int min = 0, int max = 9999) {
        return reader.ReadPackedInt32(min, max);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ReadValue(Reader reader) {
        int num = reader.ReadPackedInt32(0, 268435455);
        return Terrain.MakeBlockValue(num & 0x3FF, 0, num >> 10);
    }

    public static bool ReadBool(Reader reader) {
        byte b = reader.ReadByte();
        if (b > 1) {
            throw new InvalidOperationException("Invalid bool " + b + ".");
        }
        return b != 0;
    }
}
