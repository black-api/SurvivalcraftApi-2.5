using Comms;

namespace Game;

[NetMessage(Id = 142, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 128)]
public sealed class CreativeWorldRequestMessage : Message {
    public ActionContext Context;

    public byte Kind;

    public override void Write(Writer writer) {
        Context.Write(writer);
        writer.WriteEnum((CreativeWorldKind)Kind);
    }

    public override void Read(Reader reader) {
        Context = ActionContext.Read(reader);
        Kind = (byte)reader.ReadEnum<CreativeWorldKind>();
    }

    public override void Reset() {
        Context = default;
        Kind = 1;
    }
}
