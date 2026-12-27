using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 63, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 5761)]
public sealed class ProjectileAddMessage : Message {
    public const int MaxEntrySize = 90;

    public const int MaxBodySize = 5761;

    public const byte FlagIncendiary = 1;

    public const byte FlagInWater = 2;

    public const byte KnownFlags = 3;

    public readonly List<ProjectileAddEntry> Entries = new List<ProjectileAddEntry>();

    public override void Write(Writer writer) {
        ProjectileWire.WriteCount(writer, Entries.Count);
        List<ProjectileAddEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            ProjectileAddEntry current = enumerator.Current;
            if ((uint)(current.NetId - 1) > 268435454u) {
                throw new ArgumentException("Projectile NetId out of range.");
            }
            writer.WritePackedInt32(current.NetId);
            writer.WritePackedInt32(PickableAddMessage.GetPackedValue(current.Value));
            NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.Position));
            ProjectileWire.WriteVelocity(writer, current.Velocity);
            ProjectileWire.WriteRotation(writer, current.Rotation);
            ProjectileWire.WriteVector(writer, current.AngularVelocity, 100f);
            writer.WriteDouble(NetSerialization.ClampTime(current.CreationTime));
            if ((uint)current.OwnerNetId > 268435455u) {
                throw new ArgumentException("Projectile NetId out of range.");
            }
            writer.WritePackedInt32(current.OwnerNetId);
            byte b = 0;
            if (current.Incendiary) {
                b |= 1;
            }
            if (current.InWater) {
                b |= 2;
            }
            writer.WriteByte(b);
            if (current.TrailMode > 2) {
                throw new ArgumentException("Unknown projectile trail.");
            }
            writer.WriteByte(current.TrailMode);
            if (current.TrailMode != 0) {
                ProjectileWire.WriteVector(writer, current.TrailOffset, 2f);
                writer.WriteByte((byte)Math.Clamp(current.TrailCount, 1, 64));
                writer.WriteSingle(NetSerialization.ClampFinite(current.TrailSize, 0.01f, 4f));
                writer.WriteSingle(NetSerialization.ClampFinite(current.TrailDuration, 0f, 40f));
                uint packedValue;
                writer.WriteByte((byte)(packedValue = current.TrailColor.PackedValue));
                writer.WriteByte((byte)(packedValue >> 8));
                writer.WriteByte((byte)(packedValue >> 16));
                writer.WriteByte((byte)(packedValue >> 24));
            }
        }
    }

    public override void Read(Reader reader) {
        int num = ProjectileWire.ReadCount(reader);
        for (int i = 0; i < num; i++)
        {
            ProjectileAddEntry item = new ProjectileAddEntry {
                NetId = ProjectileWire.ReadId(reader)
            };
            int num2 = reader.ReadPackedInt32(0, 268435455);
            item.Value = (num2 & 0x3FF) | (num2 >> 10 << 14);
            item.Position = NetSerialization.ReadPosition(reader);
            item.Velocity = NetSerialization.ReadVector3(reader, 160f);
            item.Rotation = ProjectileWire.ReadRotation(reader);
            item.AngularVelocity = NetSerialization.ReadVector3(reader, 100f);
            item.CreationTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
            item.OwnerNetId = reader.ReadPackedInt32(0, 268435455);
            byte b = reader.ReadByte();
            if ((b & -4) != 0) {
                throw new InvalidOperationException("Unknown projectile flags.");
            }
            item.Incendiary = (b & 1) != 0;
            item.InWater = (b & 2) != 0;
            item.TrailMode = reader.ReadByte();
            if (item.TrailMode > 2) {
                throw new InvalidOperationException("Unknown projectile trail.");
            }
            if (item.TrailMode != 0) {
                item.TrailOffset = NetSerialization.ReadVector3(reader, 2f);
                int num3 = reader.ReadByte();
                if ((uint)(num3 - 1) > 63u) {
                    throw new InvalidOperationException("Projectile trail count out of range.");
                }
                item.TrailCount = num3;
                item.TrailSize = NetSerialization.ReadFinite(reader, 0.01f, 4f);
                item.TrailDuration = NetSerialization.ReadFinite(reader, 0f, 40f);
                item.TrailColor = new Color((uint)(reader.ReadByte() | (reader.ReadByte() << 8) | (reader.ReadByte() << 16) | (reader.ReadByte() << 24)));
            }
            Entries.Add(item);
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
