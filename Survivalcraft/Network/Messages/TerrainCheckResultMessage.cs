using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 289, Area = NetArea.Diagnostics, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ServerToClient, MaxSize = 1024)]
public sealed class TerrainCheckResultMessage : Message {
    public int Checked;

    public int Equal;

    public int Skipped;

    public readonly List<Point2> Differing = new List<Point2>();

    public override void Write(Writer writer) {
        int num;
        int equal;
        int skipped;
        if ((uint)(num = Checked) > 64u || (equal = Equal) < 0 || equal > num || (skipped = Skipped) < 0 || num + skipped > 64 || Differing.Count != num - equal) {
            throw new ArgumentException("Inconsistent terrain check result.");
        }
        writer.WritePackedInt32(num);
        writer.WritePackedInt32(Equal);
        writer.WritePackedInt32(Skipped);
        writer.WritePackedInt32(Differing.Count);
        List<Point2>.Enumerator enumerator = Differing.GetEnumerator();
        while (enumerator.MoveNext()) {
            NetSerialization.WritePoint2(writer, enumerator.Current);
        }
    }

    public override void Read(Reader reader) {
        Checked = NetSerialization.ReadCount(reader, 64);
        Equal = NetSerialization.ReadCount(reader, Checked);
        Skipped = NetSerialization.ReadCount(reader, 64 - Checked);
        int num = NetSerialization.ReadCount(reader, 64);
        if (num != Checked - Equal) {
            throw new InvalidOperationException($"{num} differing coordinates for {Checked} checked and {Equal} equal.");
        }
        for (int i = 0; i < num; i++)
        {
            Differing.Add(NetSerialization.ReadPoint2(reader, 65536));
        }
    }

    public override void Reset() {
        Checked = 0;
        Equal = 0;
        Skipped = 0;
        Differing.Clear();
    }
}
