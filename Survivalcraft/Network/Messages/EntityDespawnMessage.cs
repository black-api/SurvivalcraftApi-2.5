using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 57, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 512)]
public sealed class EntityDespawnMessage : Message {
    public readonly List<(int NetId, byte Reason)> Entries = new List<(int, byte)>();

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 63u) {
            throw new ArgumentException($"EntityDespawnMessage with {Entries.Count} entries.");
        }
        writer.WritePackedInt32(Entries.Count);
        List<(int, byte)>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            var (num, value) = enumerator.Current;
            if ((uint)(num - 1) >= 268435455u) {
                throw new ArgumentException($"NetId {num} out of range.");
            }
            writer.WritePackedInt32(num);
            writer.WriteByte(value);
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            int item = ActionSerialization.ReadNetId(reader);
            byte item2 = reader.ReadByte();
            Entries.Add((item, item2));
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
