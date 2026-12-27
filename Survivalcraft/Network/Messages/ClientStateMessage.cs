using Comms;

namespace Game;

[NetMessage(Id = 10, Area = NetArea.Session, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 16)]
public sealed class ClientStateMessage : Message {
    public byte State;

    public override void Write(Writer writer) {
        writer.WriteEnum((ClientStateKind)State);
    }

    public override void Read(Reader reader) {
        State = (byte)reader.ReadEnum<ClientStateKind>();
    }

    public override void Reset() {
        State = 0;
    }
}
