using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 288, Area = NetArea.Diagnostics, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 2048)]
public sealed class TerrainCheckMessage : Message {
    public struct Entry {
        public Point2 Coords;

        public int AppliedStamp;

        public ulong Hash;
    }

    public const ulong HashOffsetBasis = 14695981039346656037uL;

    public const ulong HashPrime = 1099511628211uL;

    public int AppliedSeq;

    public readonly List<Entry> Entries = new List<Entry>();

    public static ulong CalculateChunkHash(int[] cells) {
        if (cells == null || cells.Length < 65536) {
            throw new ArgumentException("cells");
        }
        ulong num = 14695981039346656037uL;
        for (int i = 0; i < 65536; i++)
        {
            uint num2 = (uint)(cells[i] & -15361);
            num = (num ^ (byte)num2) * 1099511628211L;
            num = (num ^ (byte)(num2 >> 8)) * 1099511628211L;
            num = (num ^ (byte)(num2 >> 16)) * 1099511628211L;
            num = (num ^ (byte)(num2 >> 24)) * 1099511628211L;
        }
        return num;
    }

    public override void Write(Writer writer) {
        int count;
        if ((uint)((count = Entries.Count) - 1) > 63u) {
            throw new ArgumentException($"{count} check entries outside 1..{64}.");
        }
        int appliedSeq;
        if ((appliedSeq = AppliedSeq) < 0) {
            throw new ArgumentException("Negative AppliedSeq.");
        }
        writer.WritePackedInt32(appliedSeq);
        writer.WritePackedInt32(Entries.Count);
        List<Entry>.Enumerator enumerator = Entries.GetEnumerator();
        while (enumerator.MoveNext()) {
            Entry current = enumerator.Current;
            if (Math.Abs((long)current.Coords.X) > 65536 || Math.Abs((long)current.Coords.Y) > 65536 || current.AppliedStamp < 0) {
                throw new ArgumentException("Check entry out of range.");
            }
            NetSerialization.WritePoint2(writer, current.Coords);
            writer.WritePackedInt32(current.AppliedStamp);
            writer.WriteUInt64(current.Hash);
        }
    }

    public override void Read(Reader reader) {
        AppliedSeq = reader.ReadPackedInt32(0, int.MaxValue);
        int num = reader.ReadPackedInt32(1, 64);
        for (int i = 0; i < num; i++)
        {
            Point2 coords = NetSerialization.ReadPoint2(reader, 65536);
            int appliedStamp = reader.ReadPackedInt32(0, int.MaxValue);
            ulong hash = reader.ReadUInt64();
            Entries.Add(new Entry {
                Coords = coords,
                AppliedStamp = appliedStamp,
                Hash = hash
            });
        }
    }

    public override void Reset() {
        AppliedSeq = 0;
        Entries.Clear();
    }
}
