using System;
using Comms;

namespace Game;

[NetMessage(Id = 14, Area = NetArea.Session, Delivery = DeliveryMode.Unreliable, Direction = NetDirection.ServerToClient, MaxSize = 16)]
public sealed class HostStateMessage : Message {
    public byte Kind;

    public int PauseTick;

    public int GraceSeconds;

    public override void Write(Writer writer) {
        if (PauseTick < 0) {
            throw new ArgumentException("Negative pause tick " + PauseTick + ".");
        }
        int graceSeconds = GraceSeconds;
        if ((uint)graceSeconds > 600u) {
            throw new ArgumentException("Grace of " + graceSeconds + " s is outside 0.." + 600 + ".");
        }
        writer.WriteEnum((HostStateKind)Kind);
        writer.WritePackedInt32(PauseTick);
        writer.WritePackedInt32(GraceSeconds);
    }

    public override void Read(Reader reader) {
        Kind = (byte)reader.ReadEnum<HostStateKind>();
        PauseTick = reader.ReadPackedInt32(0, int.MaxValue);
        GraceSeconds = reader.ReadPackedInt32(0, 600);
    }

    public override void Reset() {
        Kind = 0;
        PauseTick = 0;
        GraceSeconds = 0;
    }
}
