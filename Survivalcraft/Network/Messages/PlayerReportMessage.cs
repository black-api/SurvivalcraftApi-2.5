using Comms;

namespace Game;

[NetMessage(Id = 194, Area = NetArea.UI, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 16)]
public sealed class PlayerReportMessage : Message {
    public int PlayerIndex;
    public ReportCategory Category;

    public override void Write(Writer writer) {
        writer.WritePackedInt32(PlayerIndex);
        writer.WriteByte((byte)Category);
    }

    public override void Read(Reader reader) {
        PlayerIndex = reader.ReadPackedInt32(0, int.MaxValue);
        Category = (ReportCategory)reader.ReadByte();
    }

    public override void Reset() {
        PlayerIndex = 0;
        Category = default;
    }
}
