using Comms;

namespace Game;

[NetMessage(Id = 1, Area = NetArea.Framework, Delivery = DeliveryMode.UnreliableSequenced, Direction = NetDirection.ClientToServer)]
public sealed class ClientAckMessage : Message {
    public int AppliedSeq;

    public int LastServerTick;

    public int DrainBacklog;

    public override void Write(Writer writer) {
        writer.WritePackedInt32(AppliedSeq);
        writer.WritePackedInt32(LastServerTick);
        writer.WritePackedInt32(DrainBacklog);
    }

    public override void Read(Reader reader) {
        AppliedSeq = reader.ReadPackedInt32(0, int.MaxValue);
        LastServerTick = reader.ReadPackedInt32(0, int.MaxValue);
        DrainBacklog = reader.ReadPackedInt32(0, int.MaxValue);
    }

    public override void Reset() {
        AppliedSeq = 0;
        LastServerTick = 0;
        DrainBacklog = 0;
    }
}
