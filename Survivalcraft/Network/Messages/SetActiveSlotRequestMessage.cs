using System;
using Comms;

namespace Game;

[NetMessage(Id = 135, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class SetActiveSlotRequestMessage : Message {
    public int Index;

    public override void Write(Writer writer) {
        if ((uint)Index > 9u) {
            throw new ArgumentException("Active slot " + Index + " out of range.");
        }
        writer.WriteByte((byte)Index);
    }

    public override void Read(Reader reader) {
        Index = reader.ReadByte();
        if (Index >= 10) {
            throw new InvalidOperationException("Active slot " + Index + " out of range.");
        }
    }

    public override void Reset() {
        Index = 0;
    }
}
