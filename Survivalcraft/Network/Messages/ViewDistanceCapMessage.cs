using System;
using Comms;

namespace Game;

[NetMessage(Id = 256, Area = NetArea.Admin, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 3)]
public sealed class ViewDistanceCapMessage : Message {
    public int MaxTerrainRadius;

    public override void Write(Writer writer) {
        if (MaxTerrainRadius < 64 || MaxTerrainRadius > 256) {
            throw new ArgumentException("Invalid MaxTerrainRadius " + MaxTerrainRadius + ".");
        }
        writer.WritePackedInt32(MaxTerrainRadius);
    }

    public override void Read(Reader reader) {
        MaxTerrainRadius = reader.ReadPackedInt32(64, 256);
    }

    public override void Reset() {
        MaxTerrainRadius = 0;
    }
}
