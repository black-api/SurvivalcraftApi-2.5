using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 61, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 8192)]
public sealed class PickableUpdateMessage : Message {
    public const int MaxEntrySize = 43;

    public const int HeaderSize = 1;

    public readonly List<PickableUpdateEntry> Entries = new List<PickableUpdateEntry>();

    public static int GetEntrySize(in PickableUpdateEntry entry) {
        return NetBundler.GetPackedSize(entry.NetId) + 1 + (((entry.Mask & 1) != 0) ? 12 : 0) + (((entry.Mask & 2) != 0) ? 12 : 0) + (((entry.Mask & 4) != 0) ? NetBundler.GetPackedSize(Math.Clamp(entry.Count, 1, 9999)) : 0) + (((entry.Mask & 8) != 0) ? 12 : 0);
    }

    public static string CheckMask(PickableUpdateMask flags) {
        byte b = (byte)flags;
        if (b == 0) {
            return "empty pickable update mask";
        }
        if ((b & 0xC0) != 0) {
            return $"undefined pickable update mask 0x{b:X2}";
        }
        if ((b & 8) != 0 && (b & 0x10) != 0) {
            return "pickable update sets and clears FlyToPosition";
        }
        return null;
    }

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 63u) {
            throw new ArgumentException($"PickableUpdateMessage with {Entries.Count} entries.");
        }
        writer.WritePackedInt32(Entries.Count);
        List<PickableUpdateEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            PickableUpdateEntry current = enumerator.Current;
            PickableAddMessage.CheckNetId(current.NetId);
            writer.WritePackedInt32(current.NetId);
            string text = CheckMask((PickableUpdateMask)current.Mask);
            if (text != null) {
                throw new ArgumentException(text);
            }
            if ((current.Mask & 4) != 0 && (uint)(current.Count - 1) > 9998u) {
                throw new ArgumentException($"Pickable count {current.Count} out of range.");
            }
            writer.WriteByte(current.Mask);
            if ((current.Mask & 1) != 0) {
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.Position));
            }
            if ((current.Mask & 2) != 0) {
                Vector3 vector = PickableAddMessage.ClampVelocity(current.Velocity);
                writer.WriteSingle(vector.X);
                writer.WriteSingle(vector.Y);
                writer.WriteSingle(vector.Z);
            }
            if ((current.Mask & 4) != 0) {
                writer.WritePackedInt32(current.Count);
            }
            if ((current.Mask & 8) != 0) {
                NetSerialization.WritePosition(writer, NetSerialization.ClampPosition(current.FlyTarget));
            }
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            PickableUpdateEntry item = new PickableUpdateEntry {
                NetId = ActionSerialization.ReadNetId(reader),
                Mask = reader.ReadByte()
            };
            string text = CheckMask((PickableUpdateMask)item.Mask);
            if (text != null) {
                throw new InvalidOperationException(text);
            }
            if ((item.Mask & 1) != 0) {
                item.Position = NetSerialization.ReadPosition(reader);
            }
            if ((item.Mask & 2) != 0) {
                item.Velocity = NetSerialization.ReadVector3(reader, 50f);
            }
            if ((item.Mask & 4) != 0) {
                item.Count = reader.ReadPackedInt32(1, 9999);
            }
            if ((item.Mask & 8) != 0) {
                item.FlyTarget = NetSerialization.ReadPosition(reader);
            }
            Entries.Add(item);
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
