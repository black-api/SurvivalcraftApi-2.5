using Comms;

namespace Game;

[NetMessage(Id = 8, Area = NetArea.Session, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.Both)]
public sealed class DisconnectReasonMessage : Message {
    public const int MaxTextLength = 200;

    public byte Reason;

    public string Text = string.Empty;

    public override void Write(Writer writer) {
        writer.WriteEnum((DisconnectReason)Reason);
        string value = PayloadMagic.Sanitize(Text, 200);
        NetSerialization.WriteString(writer, value, 200);
    }

    public override void Read(Reader reader) {
        Reason = (byte)reader.ReadEnum<DisconnectReason>();
        Text = NetSerialization.ReadString(reader, 200);
    }

    public override void Reset() {
        Reason = 0;
        Text = string.Empty;
    }
}
