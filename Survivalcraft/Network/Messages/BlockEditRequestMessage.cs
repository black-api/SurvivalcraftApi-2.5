using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 138, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 2208)]
public sealed class BlockEditRequestMessage : Message {
    public int Seq;

    public Point3 Point;

    public int ExpectedValue;

    public Vector3 Eye;

    public BlockEdit Edit;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Action Seq " + Seq + " below 1.");
        }
        writer.WritePackedInt32(Seq);
        ActionSerialization.WriteCellPoint(writer, Point);
        NetSerialization.WriteCellValue(writer, ExpectedValue);
        NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Eye));
        Edit.Write(writer);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Point = ActionSerialization.ReadCellPoint(reader);
        ExpectedValue = ActionSerialization.ReadValue(reader);
        Eye = NetSerialization.ReadPosition(reader);
        Edit = BlockEdit.Read(reader);
    }

    public override void Reset() {
        Seq = 0;
        Point = Point3.Zero;
        ExpectedValue = 0;
        Eye = Vector3.Zero;
        Edit = default;
    }
}
