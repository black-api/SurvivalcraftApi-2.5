using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 56, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 4096)]
public sealed class EntitySpawnMessage : Message {
    public const byte FlagIsYours = 1;

    public const byte FlagPlayIntro = 2;

    public const byte FlagBlockEntity = 4;

    public const byte FlagSpawnValues = 16;

    public const byte FlagParent = 32;

    public const byte AllFlags = 55;

    public double ServerGameTime;

    public readonly List<EntitySpawnEntry> Entries = new List<EntitySpawnEntry>();

    public static bool IsValidCoordinates(Point3 point) {
        int x = point.X;
        int y = point.Y;
        int z = point.Z;
        if (Math.Abs((long)x) <= 1000000 && Math.Abs((long)z) <= 1000000) {
            return (uint)y <= 255u;
        }
        return false;
    }

    public static int GetEntrySize(in EntitySpawnEntry entry) {
        if (entry.IsBlockEntity) {
            return NetBundler.GetPackedSize(entry.NetId) + NetBundler.GetPackedSize(entry.TemplateIndex) + 1 + GetZigZagSize(entry.Coordinates.X) + GetZigZagSize(entry.Coordinates.Y) + GetZigZagSize(entry.Coordinates.Z) + EntityStateMessage.GetStatesSize(entry.States);
        }
        int num = NetBundler.GetPackedSize(entry.NetId) + NetBundler.GetPackedSize(entry.TemplateIndex) + 1 + NetBundler.GetPackedSize(entry.PlayerIndex) + 16 + EntityStateMessage.GetStatesSize(entry.States);
        if (entry.ParentNetId != 0) {
            num += NetBundler.GetPackedSize(entry.ParentNetId);
        }
        if (entry.SpawnValues != null) {
            num += EntitySpawnValues.GetSize(entry.SpawnValues);
        }
        return num;
    }

    private static int GetZigZagSize(int value) {
        return NetBundler.GetPackedSize((value << 1) ^ (value >> 31));
    }

    internal static string CheckExtensions(in EntitySpawnEntry entry) {
        if (entry.IsBlockEntity && (entry.ParentNetId != 0 || entry.SpawnValues != null)) {
            return "Block entity with a parent or spawn values";
        }
        if (entry.SpawnValues != null && (entry.PlayerIndex != 0 || entry.IsYours || entry.PlayIntro)) {
            return "Non-player values with a player index or flags";
        }
        if ((uint)entry.ParentNetId > 268435455u || entry.ParentNetId == entry.NetId) {
            return "Invalid spawn parent NetId " + entry.ParentNetId;
        }
        return EntitySpawnValues.Check(entry.SpawnValues);
    }

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 15u) {
            throw new ArgumentException($"EntitySpawnMessage with {Entries.Count} entries.");
        }
        writer.WriteDouble(NetSerialization.ClampTime(ServerGameTime));
        writer.WritePackedInt32(Entries.Count);
        foreach (EntitySpawnEntry entry2 in Entries) {
            EntitySpawnEntry entry = entry2;
            if ((uint)(entry.NetId - 1) >= 268435455u) {
                throw new ArgumentException($"NetId {entry.NetId} out of range.");
            }
            if (!NetNameTable.IsAllowedOnWire(entry.TemplateIndex)) {
                throw new ArgumentException($"Template index {entry.TemplateIndex} out of range.");
            }
            string text = CheckExtensions(in entry);
            if (text != null) {
                throw new ArgumentException(text);
            }
            if (entry.IsBlockEntity) {
                if (entry.IsYours | entry.PlayIntro) {
                    throw new ArgumentException($"Block entity {entry.NetId} with IsYours or PlayIntro.");
                }
                if (!IsValidCoordinates(entry.Coordinates)) {
                    throw new ArgumentException($"Block entity {entry.NetId} at {entry.Coordinates}, out of range.");
                }
            }
            else if (entry.PlayerIndex < 0) {
                throw new ArgumentException($"Player index {entry.PlayerIndex} out of range.");
            }
            ActionSerialization.WriteNetId(writer, entry.NetId);
            writer.WritePackedInt32(entry.TemplateIndex);
            byte b = 0;
            if (entry.IsYours) {
                b |= 1;
            }
            if (entry.PlayIntro) {
                b |= 2;
            }
            if (entry.IsBlockEntity) {
                b |= 4;
            }
            if (entry.SpawnValues != null) {
                b |= 0x10;
            }
            if (entry.ParentNetId > 0) {
                b |= 0x20;
            }
            if (entry.PlayIntro && !entry.IsYours) {
                throw new ArgumentException($"NetId {entry.NetId} plays the intro but is not the own entity.");
            }
            writer.WriteByte(b);
            if (entry.IsBlockEntity) {
                NetSerialization.WritePoint3(writer, entry.Coordinates);
            }
            else {
                writer.WritePackedInt32(entry.PlayerIndex);
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(entry.Position));
                writer.WriteSingle(NetSerialization.NormalizeYaw(entry.Yaw));
                if ((b & 0x20) != 0) {
                    ActionSerialization.WriteNetId(writer, entry.ParentNetId);
                }
                if ((b & 0x10) != 0) {
                    EntitySpawnValues.Write(writer, entry.SpawnValues);
                }
            }
            EntityStateMessage.WriteStates(writer, entry.States, 0);
        }
    }

    public override void Read(Reader reader) {
        Entries.Clear();
        ServerGameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        int num = reader.ReadPackedInt32(1, 16);
        for (int i = 0; i < num; i++)
        {
            EntitySpawnEntry item = new EntitySpawnEntry {
                NetId = ActionSerialization.ReadNetId(reader),
                TemplateIndex = reader.ReadPackedInt32(0, int.MaxValue)
            };
            byte b = reader.ReadByte();
            if (b != 4 && ((b & -52) != 0 || ((b & 2) != 0 && (b & 1) == 0) || ((b & 0x10) != 0 && (b & 3) != 0))) {
                throw new InvalidOperationException($"Undefined spawn flags 0x{b:X2}.");
            }
            item.IsBlockEntity = b == 4;
            if (item.IsBlockEntity) {
                item.PlayerIndex = -1;
                item.Coordinates = NetSerialization.ReadPoint3(reader);
            }
            else {
                item.IsYours = (b & 1) != 0;
                item.PlayIntro = (b & 2) != 0;
                item.PlayerIndex = reader.ReadPackedInt32(0, int.MaxValue);
                item.Position = NetSerialization.ReadPosition(reader);
                item.Yaw = NetSerialization.ReadFinite(reader, float.MinValue, float.MaxValue);
                if ((b & 0x20) != 0) {
                    item.ParentNetId = ActionSerialization.ReadNetId(reader);
                    if (item.ParentNetId == item.NetId) {
                        throw new InvalidOperationException("Spawn is its own parent.");
                    }
                }
                if ((b & 0x10) != 0) {
                    if (item.PlayerIndex != 0) {
                        throw new InvalidOperationException("Non-player values with nonzero PlayerIndex.");
                    }
                    item.SpawnValues = EntitySpawnValues.Read(reader);
                }
            }
            item.States = EntityStateMessage.ReadStates(reader, 0);
            Entries.Add(item);
        }
    }

    public override void Reset() {
        ServerGameTime = 0.0;
        Entries.Clear();
    }
}
