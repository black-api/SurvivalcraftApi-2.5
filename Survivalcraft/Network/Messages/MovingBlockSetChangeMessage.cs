using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 67, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 14)]
public sealed class MovingBlockSetChangeMessage : Message {
    public int NetId;

    public Point3 Offset;

    public int Value;

    public static bool IsValidOffset(Point3 offset) {
        if (offset.X >= -20 && offset.X <= 20 && offset.Z >= -20 && offset.Z <= 20 && offset.Y > -256) {
            return offset.Y < 256;
        }
        return false;
    }

    public static Point3 ReadOffset(Reader reader) {
        return new Point3(NetSerialization.ReadZigZag(reader, -20, 20), NetSerialization.ReadZigZag(reader, -255, 255), NetSerialization.ReadZigZag(reader, -20, 20));
    }

    public override void Write(Writer writer) {
        if (NetId < 1 || NetId > 268435455 || !IsValidOffset(Offset)) {
            throw new InvalidOperationException("Invalid moving block change.");
        }
        writer.WritePackedInt32(NetId);
        NetSerialization.WritePoint3(writer, Offset);
        NetSerialization.WriteCellValue(writer, Value);
    }

    public override void Read(Reader reader) {
        NetId = ActionSerialization.ReadNetId(reader);
        Offset = ReadOffset(reader);
        Value = ActionSerialization.ReadValue(reader);
    }
}
