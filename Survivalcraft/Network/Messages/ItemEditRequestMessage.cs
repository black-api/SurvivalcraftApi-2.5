using System;
using Comms;

namespace Game;

[NetMessage(Id = 139, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 2208)]
public sealed class ItemEditRequestMessage : Message {
    public int Seq;

    public InventoryRef Inventory;

    public int Slot;

    public int ExpectedValue;

    public BlockEdit Edit;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Action Seq " + Seq + " below 1.");
        }
        writer.WritePackedInt32(Seq);
        Inventory.Write(writer);
        ActionSerialization.WriteSlot(writer, Slot);
        NetSerialization.WriteCellValue(writer, ExpectedValue);
        Edit.Write(writer);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Inventory = InventoryRef.Read(reader);
        Slot = ActionSerialization.ReadSlot(reader);
        ExpectedValue = ActionSerialization.ReadValue(reader);
        Edit = BlockEdit.Read(reader);
    }

    public override void Reset() {
        Seq = 0;
        Inventory = default;
        Slot = 0;
        ExpectedValue = 0;
        Edit = default;
    }
}
