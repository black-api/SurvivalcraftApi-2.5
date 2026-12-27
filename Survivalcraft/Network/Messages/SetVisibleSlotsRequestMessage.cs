using System;
using Comms;

namespace Game;

[NetMessage(Id = 136, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class SetVisibleSlotsRequestMessage : Message {
    public int Count;

    public override void Write(Writer writer) {
        if ((uint)Count > 10u) {
            throw new ArgumentException("Visible slots " + Count + " out of range.");
        }
        writer.WriteByte((byte)Count);
    }

    public override void Read(Reader reader) {
        Count = reader.ReadByte();
        if (Count > 10) {
            throw new InvalidOperationException("Visible slots " + Count + " out of range.");
        }
    }

    public override void Reset() {
        Count = 0;
    }
}
