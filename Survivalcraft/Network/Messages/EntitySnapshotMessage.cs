using System;
using System.Collections.Generic;
using Comms;
using Engine;

namespace Game;

[NetMessage(Id = 59, Area = NetArea.Entities, Delivery = DeliveryMode.Unreliable, Direction = NetDirection.ServerToClient, MaxSize = 959)]
public sealed class EntitySnapshotMessage : Message {
    public double ServerGameTime;

    public Point2 Anchor;

    public readonly List<(int NetId, EntityPose Record)> Records = new List<(int, EntityPose)>();

    public override void Write(Writer writer) {
        if ((uint)(Records.Count - 1) <= 31u) {
            if (Math.Abs((long)Anchor.X) > 1048576 || Math.Abs((long)Anchor.Y) > 1048576) {
                throw new ArgumentException($"Snapshot anchor {Anchor} out of range.");
            }
            writer.WriteDouble(NetSerialization.ClampTime(ServerGameTime));
            NetSerialization.WritePoint2(writer, Anchor);
            writer.WritePackedInt32(Records.Count);
            for (int i = 0; i < Records.Count; i++)
            {
                var (id, state) = Records[i];
                SnapshotCodec.WriteRecord(writer, id, in state, Anchor);
            }
            return;
        }
        throw new ArgumentException($"EntitySnapshotMessage with {Records.Count} records.");
    }

    public override void Read(Reader reader) {
        ServerGameTime = NetSerialization.ReadFiniteDouble(reader, 0.0, 1000000000.0);
        Anchor = NetSerialization.ReadPoint2(reader, 1048576);
        int num = reader.ReadPackedInt32(1, 32);
        for (int i = 0; i < num; i++)
        {
            SnapshotCodec.ReadRecord(reader, Anchor, out var id, out var state);
            Records.Add((id, state));
        }
    }

    public override void Reset() {
        ServerGameTime = 0.0;
        Anchor = Point2.Zero;
        Records.Clear();
    }
}
