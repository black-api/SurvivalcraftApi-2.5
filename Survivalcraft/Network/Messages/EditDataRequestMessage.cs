using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 140, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 160)]
public sealed class EditDataRequestMessage : Message {
    public int Seq;

    public byte Target;

    public Point3 Point;

    public Vector3 Eye;

    public InventoryRef Inventory;

    public int Slot;

    public int ExpectedValue;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Action Seq " + Seq + " below 1.");
        }
        writer.WritePackedInt32(Seq);
        writer.WriteByte(Target);
        if (Target == 0) {
            ActionSerialization.WriteCellPoint(writer, Point);
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(Eye));
        }
        else {
            Inventory.Write(writer);
            ActionSerialization.WriteSlot(writer, Slot);
        }
        NetSerialization.WriteCellValue(writer, ExpectedValue);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Target = reader.ReadByte();
        if (Target == 0) {
            Point = ActionSerialization.ReadCellPoint(reader);
            Eye = NetSerialization.ReadPosition(reader);
        }
        else {
            Inventory = InventoryRef.Read(reader);
            Slot = ActionSerialization.ReadSlot(reader);
        }
        ExpectedValue = ActionSerialization.ReadValue(reader);
    }

    public override void Reset() {
        Seq = 0;
        Target = 0;
        Point = Point3.Zero;
        Eye = Vector3.Zero;
        Inventory = default;
        Slot = 0;
        ExpectedValue = 0;
    }
}
