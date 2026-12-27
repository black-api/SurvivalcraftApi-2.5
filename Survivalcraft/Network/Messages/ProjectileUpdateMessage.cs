using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 64, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 2689)]
public sealed class ProjectileUpdateMessage : Message {
    public const int MaxEntrySize = 42;

    public const int MaxBodySize = 2689;

    public readonly List<ProjectileUpdateEntry> Entries = new List<ProjectileUpdateEntry>();

    public static bool IsValidMask(ProjectileUpdateMask mask) {
        if (mask != 0) {
            return (mask & ~ProjectileUpdateMask.All) == 0;
        }
        return false;
    }

    public override void Write(Writer writer) {
        ProjectileWire.WriteCount(writer, Entries.Count);
        List<ProjectileUpdateEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            ProjectileUpdateEntry current = enumerator.Current;
            if (!IsValidMask((ProjectileUpdateMask)current.Mask)) {
                throw new ArgumentException("Invalid projectile update mask.");
            }
            ProjectileWire.WriteId(writer, current.NetId);
            writer.WriteByte(current.Mask);
            if ((current.Mask & 1) != 0) {
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.Position));
            }
            if ((current.Mask & 2) != 0) {
                ProjectileWire.WriteVelocity(writer, current.Velocity);
            }
            if ((current.Mask & 4) != 0) {
                ProjectileWire.WriteVector(writer, current.AngularVelocity, 100f);
            }
            if ((current.Mask & 8) != 0) {
                writer.WriteByte(current.InWater ? ((byte)1) : ((byte)0));
            }
        }
    }

    public override void Read(Reader reader) {
        int num = ProjectileWire.ReadCount(reader);
        for (int i = 0; i < num; i++)
        {
            ProjectileUpdateEntry item = new ProjectileUpdateEntry {
                NetId = ProjectileWire.ReadId(reader),
                Mask = reader.ReadByte()
            };
            if (!IsValidMask((ProjectileUpdateMask)item.Mask)) {
                throw new InvalidOperationException("Invalid projectile update mask.");
            }
            if ((item.Mask & 1) != 0) {
                item.Position = NetSerialization.ReadPosition(reader);
            }
            if ((item.Mask & 2) != 0) {
                item.Velocity = NetSerialization.ReadVector3(reader, 160f);
            }
            if ((item.Mask & 4) != 0) {
                item.AngularVelocity = NetSerialization.ReadVector3(reader, 100f);
            }
            if ((item.Mask & 8) != 0) {
                byte b = reader.ReadByte();
                if (b > 1) {
                    throw new InvalidOperationException("Invalid projectile water state.");
                }
                item.InWater = b != 0;
            }
            Entries.Add(item);
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
