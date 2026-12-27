using System;
using Comms;

namespace Game;

[NetMessage(Id = 32, Area = NetArea.Terrain, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class TerrainSettingsMessage : Message {
    public int RequestedRadius = 64;

    public override void Write(Writer writer) {
        if (RequestedRadius < 64 || RequestedRadius > 256) {
            throw new ArgumentException($"Requested radius {RequestedRadius} outside {64}..{256}.");
        }
        writer.WritePackedInt32(RequestedRadius);
    }

    public override void Read(Reader reader) {
        RequestedRadius = reader.ReadPackedInt32(64, 256);
    }

    public override void Reset() {
        RequestedRadius = 64;
    }
}
