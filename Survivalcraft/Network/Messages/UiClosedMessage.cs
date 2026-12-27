using Comms;

namespace Game;

[NetMessage(Id = 143, Area = NetArea.Actions, Delivery = DeliveryMode.ReliableSequenced, Direction = NetDirection.ClientToServer, MaxSize = 8)]
public sealed class UiClosedMessage : Message {
    public int NetId;

    public override void Write(Writer writer) {
        ActionSerialization.WriteNetId(writer, NetId);
    }

    public override void Read(Reader reader) {
        NetId = ActionSerialization.ReadNetId(reader);
    }

    public override void Reset() {
        NetId = 0;
    }
}
