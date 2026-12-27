using System;
using System.IO;
using Comms;

namespace Game;

[NetMessage(Id = 12, Area = NetArea.Session, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 16400)]
public sealed class WorldSnapshotPartMessage : Message {
    public int Index;

    public byte[] Bytes;

    public override void Write(Writer writer) {
        if (Bytes == null || Bytes.Length == 0) {
            throw new InvalidDataException("Empty snapshot part.");
        }
        writer.WritePackedInt32(Index);
        NetSerialization.WriteBytes(writer, Bytes, 16384);
    }

    public override void Read(Reader reader) {
        Index = reader.ReadPackedInt32(0, 1311);
        Bytes = NetSerialization.ReadBytes(reader, 16384);
        if (Bytes.Length == 0) {
            throw new InvalidOperationException("Empty snapshot part.");
        }
    }

    public override void Reset() {
        Index = 0;
        Bytes = null;
    }
}
