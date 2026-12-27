using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 147, Area = NetArea.Actions, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 40)]
public sealed class AimRayMessage : Message {
    public int Seq;

    public Ray3 Ray;

    public override void Write(Writer writer) {
        if (Seq < 1) {
            throw new ArgumentException("Aim Seq " + Seq + " below 1.");
        }
        writer.WritePackedInt32(Seq);
        ActionSerialization.WriteRay(writer, Ray);
    }

    public override void Read(Reader reader) {
        Seq = reader.ReadPackedInt32(1, int.MaxValue);
        Ray = ActionSerialization.ReadRay(reader);
    }

    public override void Reset() {
        Seq = 0;
        Ray = default;
    }
}
