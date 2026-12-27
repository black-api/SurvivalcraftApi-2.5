using System;
using System.Collections.Generic;
using Comms;

namespace Game;

[NetMessage(Id = 192, Area = NetArea.UI, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 1024)]
public sealed class PlayerListMessage : Message {
    public readonly List<PlayerListEntry> Entries = new List<PlayerListEntry>();

    public override void Write(Writer writer) {
        if (Entries.Count > 64) {
            throw new ArgumentException($"{Entries.Count} player list entries, at most {64}.");
        }
        writer.WritePackedInt32(Entries.Count);
        List<PlayerListEntry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            PlayerListEntry current = enumerator.Current;
            if (current.PlayerIndex < 0) {
                throw new ArgumentException("Negative player index " + current.PlayerIndex + ".");
            }
            writer.WritePackedInt32(current.PlayerIndex);
            writer.WriteUInt16((ushort)Math.Clamp(current.Level, 0, 65535));
            writer.WriteUInt16((ushort)Math.Clamp(current.PingMs, 0, 65535));
        }
    }

    public override void Read(Reader reader) {
        int num = reader.ReadPackedInt32(0, 64);
        Entries.Clear();
        for (int i = 0; i < num; i++)
        {
            int playerIndex = reader.ReadPackedInt32(0, int.MaxValue);
            int level = reader.ReadUInt16();
            int pingMs = reader.ReadUInt16();
            Entries.Add(new PlayerListEntry(playerIndex, level, pingMs));
        }
    }

    public override void Reset() {
        Entries.Clear();
    }
}
