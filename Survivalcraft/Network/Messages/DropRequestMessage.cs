using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 133, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 160)]
public sealed class DropRequestMessage : Message {
    public ActionContext Context;

    public byte Kind;

    public InventoryRef Inventory;

    public int Slot;

    public int ExpectedValue;

    public int ExpectedCount;

    public int Count;

    public Vector3 Direction;

    public override void Write(Writer writer) {
        if (Count < 1 || Count > ExpectedCount) {
            throw new ArgumentException("Drop count " + Count + " outside 1.." + ExpectedCount + ".");
        }
        Context.Write(writer);
        writer.WriteEnum((DropKind)Kind);
        Inventory.Write(writer);
        ActionSerialization.WriteSlot(writer, Slot);
        NetSerialization.WriteCellValue(writer, ExpectedValue);
        ActionSerialization.WriteItemCount(writer, ExpectedCount, 1);
        writer.WritePackedInt32(Count);
        ActionSerialization.WriteDirection(writer, Direction);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Kind = (byte)reader.ReadEnum<DropKind>();
        Inventory = InventoryRef.Read(reader);
        Slot = ActionSerialization.ReadSlot(reader);
        ExpectedValue = ActionSerialization.ReadValue(reader);
        ExpectedCount = ActionSerialization.ReadItemCount(reader, 1);
        Count = reader.ReadPackedInt32(1, ExpectedCount);
        Direction = ActionSerialization.ReadDirection(reader);
    }

    public override void Reset() {
        Context = default;
        Kind = 0;
        Inventory = default;
        Slot = 0;
        ExpectedValue = 0;
        ExpectedCount = 0;
        Count = 0;
        Direction = Vector3.Zero;
    }
}
