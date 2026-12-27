using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 65, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 321)]
public sealed class ProjectileRemoveMessage : Message {
    public const int MaxBodySize = 321;

    public readonly List<ProjectileRemoveEntry> Entries = new List<ProjectileRemoveEntry>();

    public override void Write(Writer writer) {
        ProjectileWire.WriteCount(writer, Entries.Count);
        List<ProjectileRemoveEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            ProjectileRemoveEntry current = enumerator.Current;
            if (current.Reason > 2) {
                throw new ArgumentException("Invalid projectile removal reason.");
            }
            ProjectileWire.WriteId(writer, current.NetId);
            writer.WriteByte(current.Reason);
        }
    }

    public override void Read(Reader reader) {
        int num = ProjectileWire.ReadCount(reader);
        for (int i = 0; i < num; i++)
        {
            int netId = ProjectileWire.ReadId(reader);
            byte b = reader.ReadByte();
            if (b > 2) {
                throw new InvalidOperationException("Invalid projectile removal reason.");
            }
            Entries.Add(new ProjectileRemoveEntry {
                NetId = netId,
                Reason = b
            });
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
