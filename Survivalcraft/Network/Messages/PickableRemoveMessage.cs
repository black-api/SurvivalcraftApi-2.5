using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 62, Area = NetArea.Entities, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 1024)]
public sealed class PickableRemoveMessage : Message {
    public const int MaxEntrySize = 9;

    public readonly List<PickableRemoveEntry> Entries = new List<PickableRemoveEntry>();

    public override void Write(Writer writer) {
        if ((uint)(Entries.Count - 1) > 63u) {
            throw new ArgumentException($"PickableRemoveMessage with {Entries.Count} entries.");
        }
        writer.WritePackedInt32(Entries.Count);
        List<PickableRemoveEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            PickableRemoveEntry current = enumerator.Current;
            PickableAddMessage.CheckNetId(current.NetId);
            if (!Enum.IsDefined(typeof(PickableRemoveReason), (PickableRemoveReason)current.Reason)) {
                throw new ArgumentException($"Undefined pickable remove reason {(PickableRemoveReason)current.Reason}.");
            }
            if ((uint)current.PickerNetId > 268435455u || (current.PickerNetId != 0 && current.Reason != 1)) {
                throw new ArgumentException($"Collector {current.PickerNetId} with reason {(PickableRemoveReason)current.Reason}.");
            }
            writer.WritePackedInt32(current.NetId);
            writer.WriteEnum((PickableRemoveReason)current.Reason);
            writer.WritePackedInt32(current.PickerNetId);
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            int netId = ActionSerialization.ReadNetId(reader);
            byte b = (byte)reader.ReadEnum<PickableRemoveReason>();
            int num2 = reader.ReadPackedInt32(0, 268435455);
            if (num2 != 0 && b != 1) {
                throw new InvalidOperationException($"Collector {num2} with reason {(PickableRemoveReason)b}.");
            }
            Entries.Add(new PickableRemoveEntry {
                NetId = netId,
                Reason = b,
                PickerNetId = num2
            });
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
