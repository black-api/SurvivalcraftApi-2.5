using System;
using Comms;

namespace Game;

[NetMessage(Id = 163, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 8)]
public sealed class AimStoppedMessage : Message {
    public int Seq;

    public byte Reason;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Aim Seq " + Seq + " below 1.");
        }
        writer.WritePackedInt32(Seq);
        writer.WriteByte(Reason);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Reason = reader.ReadByte();
    }

    public override void Reset() {
        Seq = 0;
        Reason = 0;
    }
}
