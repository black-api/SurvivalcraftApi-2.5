using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 66, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 5698)]
public sealed class MovingBlockSetAddMessage : Message {
    public int NetId;

    public Vector3 Position;

    public Vector3 StartPosition;

    public Vector3 TargetPosition;

    public float Speed;

    public float Acceleration;

    public float Drag;

    public Vector2 Smoothness;

    public string Id;

    public string Tag;

    public MovingBlock[] Blocks;

    public static bool FitsGeometry(Point3 min, Point3 max) {
        if (max.X - min.X < 20 && max.Z - min.Z < 20) {
            return max.Y - min.Y < 256;
        }
        return false;
    }

    public bool IsValid() {
        int netId = NetId;
        if (netId >= 1 && netId <= 268435455) {
            return IsValidSet();
        }
        return false;
    }

    public bool IsValidSet() {
        if (Blocks == null || Blocks.Length > 512) {
            return false;
        }
        if (!NetSerialization.IsReadablePosition(Position) || !NetSerialization.IsReadablePosition(StartPosition) || !NetSerialization.IsReadablePosition(TargetPosition)) {
            return false;
        }
        if (!(Speed >= 0f) || !(Speed <= float.MaxValue) || !(Acceleration >= 0f) || !(Acceleration <= 50f) || !(Drag >= 0f) || !(Drag <= 1f) || !(Smoothness.X >= 0f) || !(Smoothness.X <= float.MaxValue) || !(Smoothness.Y >= 0f) || !(Smoothness.Y <= float.MaxValue)) {
            return false;
        }
        if (!NetSerialization.IsWireString(Id, 64) || !NetSerialization.IsWireString(Tag, 64)) {
            return false;
        }
        if (Blocks.Length == 0) {
            return true;
        }
        HashSet<Point3> hashSet = new HashSet<Point3>();
        Point3 min = Blocks[0].Offset;
        Point3 max = Blocks[0].Offset;
        for (int i = 0; i < Blocks.Length; i++)
        {
            Point3 offset = Blocks[i].Offset;
            if (!MovingBlockSetChangeMessage.IsValidOffset(offset) || !hashSet.Add(offset)) {
                return false;
            }
            min = new Point3(Math.Min(min.X, offset.X), Math.Min(min.Y, offset.Y), Math.Min(min.Z, offset.Z));
            max = new Point3(Math.Max(max.X, offset.X), Math.Max(max.Y, offset.Y), Math.Max(max.Z, offset.Z));
        }
        return FitsGeometry(min, max);
    }

    public override void Write(Writer writer) {
        if (!IsValid()) {
            throw new ArgumentException("Invalid moving block set.");
        }
        writer.WritePackedInt32(NetId);
        NetSerialization.WritePosition(writer, Position);
        NetSerialization.WritePosition(writer, StartPosition);
        NetSerialization.WritePosition(writer, TargetPosition);
        writer.WriteSingle(Speed);
        writer.WriteSingle(Acceleration);
        writer.WriteSingle(Drag);
        writer.WriteSingle(Smoothness.X);
        writer.WriteSingle(Smoothness.Y);
        NetSerialization.WriteString(writer, Id ?? string.Empty, 64);
        NetSerialization.WriteString(writer, Tag ?? string.Empty, 64);
        writer.WritePackedInt32(Blocks.Length);
        for (int i = 0; i < Blocks.Length; i++)
        {
            NetSerialization.WritePoint3(writer, Blocks[i].Offset);
            NetSerialization.WriteCellValue(writer, Blocks[i].Value);
        }
    }

    public override void Read(Reader reader) {
        NetId = ActionSerialization.ReadNetId(reader);
        Position = NetSerialization.ReadPosition(reader);
        StartPosition = NetSerialization.ReadPosition(reader);
        TargetPosition = NetSerialization.ReadPosition(reader);
        Speed = NetSerialization.ReadFinite(reader, 0f, float.MaxValue);
        Acceleration = NetSerialization.ReadFinite(reader, 0f, 50f);
        Drag = NetSerialization.ReadFinite(reader, 0f, 1f);
        Smoothness = new Vector2(NetSerialization.ReadFinite(reader, 0f, float.MaxValue), NetSerialization.ReadFinite(reader, 0f, float.MaxValue));
        Id = NetSerialization.ReadString(reader, 64);
        Tag = NetSerialization.ReadString(reader, 64);
        int num = reader.ReadPackedInt32(0, 512);
        Blocks = new MovingBlock[num];
        for (int i = 0; i < num; i++)
        {
            Blocks[i] = new MovingBlock {
                Offset = MovingBlockSetChangeMessage.ReadOffset(reader),
                Value = ActionSerialization.ReadValue(reader)
            };
        }
        if (!IsValidSet()) {
            throw new InvalidOperationException("Invalid moving block set.");
        }
    }

    public override void Reset() {
        Id = null;
        Tag = null;
        Blocks = null;
    }
}
