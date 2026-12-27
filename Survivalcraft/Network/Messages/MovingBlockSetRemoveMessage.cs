using System;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 68, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 16)]
public sealed class MovingBlockSetRemoveMessage : Message {
    public int NetId;

    public Vector3 Position;

    public override void Write(Writer writer) {
        if (NetId < 1 || NetId > 268435455 || !NetSerialization.IsReadablePosition(Position)) {
            throw new InvalidOperationException("Invalid moving block removal.");
        }
        writer.WritePackedInt32(NetId);
        NetSerialization.WritePosition(writer, Position);
    }

    public override void Read(Reader reader) {
        NetId = ActionSerialization.ReadNetId(reader);
        Position = NetSerialization.ReadPosition(reader);
    }
}
